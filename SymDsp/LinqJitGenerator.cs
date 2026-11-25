using System.Reflection;
using System.Text;
using ComputerAlgebra;

namespace SymDsp
{
    using LinqExpr = System.Linq.Expressions.Expression;
    using LinqParam = System.Linq.Expressions.ParameterExpression;

    public sealed class JitDspInstance
    {
        private readonly Action<float[], float[], int, double[]> _processDelegate;
        private readonly Dictionary<string, int> _paramSlots;
        private readonly double[] _stateAndParams;

        internal JitDspInstance(
            Action<float[], float[], int, double[]> processDelegate,
            Dictionary<string, int> paramSlots,
            double[] initialStorage)
        {
            _processDelegate = processDelegate;
            _paramSlots = paramSlots;
            _stateAndParams = initialStorage;
        }

        public void Prepare(double sampleRate) => _stateAndParams[0] = sampleRate;

        public void SetParameter(string name, double value)
        {
            if (_paramSlots.TryGetValue(name, out int slot))
                _stateAndParams[slot] = value;
        }

        public void Process(float[] input, float[] output, int numSamples) =>
            _processDelegate(input, output, numSamples, _stateAndParams);

        public void Process(float[] input, float[] output) =>
            _processDelegate(input, output, input.Length, _stateAndParams);
    }

    public class LinqExpressionVisitor : ExpressionVisitor<LinqExpr>
    {
        private readonly Dictionary<Expression, LinqParam> _varMap;

        public LinqExpressionVisitor(Dictionary<Expression, LinqParam> varMap) => _varMap = varMap;

        protected override LinqExpr VisitConstant(Constant c) =>
            LinqExpr.Constant((double)c);

        protected override LinqExpr VisitVariable(Variable v) =>
            _varMap.TryGetValue(v, out var param)
                ? param
                : throw new InvalidOperationException($"Unmapped variable '{v.Name}' in LINQ JIT.");

        protected override LinqExpr VisitSum(Sum s) =>
            s.Terms.Select(Visit).Aggregate(LinqExpr.Add);

        protected override LinqExpr VisitProduct(Product p) =>
            p.Terms.Select(Visit).Aggregate(LinqExpr.Multiply);

        protected override LinqExpr VisitPower(Power pow)
        {
            var left = Visit(pow.Left);
            if (pow.Right is Constant c && (double)c == -1.0)
                return LinqExpr.Divide(LinqExpr.Constant(1.0), left);

            var powMethod = typeof(Math).GetMethod(nameof(Math.Pow), new[] { typeof(double), typeof(double) })!;
            return LinqExpr.Call(powMethod, left, Visit(pow.Right));
        }

        protected override LinqExpr VisitCall(Call c)
        {
            var args = c.Arguments.Select(Visit).ToArray();

            switch (c.Target.Name)
            {
                case "Select":
                    return LinqExpr.Condition(
                        LinqExpr.GreaterThan(args[0], LinqExpr.Constant(0.5)),
                        args[1],
                        args[2]);
                case "Gt":
                    return LinqExpr.Condition(LinqExpr.GreaterThan(args[0], args[1]), LinqExpr.Constant(1.0), LinqExpr.Constant(0.0));
                case "Lt":
                    return LinqExpr.Condition(LinqExpr.LessThan(args[0], args[1]), LinqExpr.Constant(1.0), LinqExpr.Constant(0.0));
                case "Ge":
                    return LinqExpr.Condition(LinqExpr.GreaterThanOrEqual(args[0], args[1]), LinqExpr.Constant(1.0), LinqExpr.Constant(0.0));
                case "Le":
                    return LinqExpr.Condition(LinqExpr.LessThanOrEqual(args[0], args[1]), LinqExpr.Constant(1.0), LinqExpr.Constant(0.0));
            }

            var argTypes = Enumerable.Repeat(typeof(double), args.Length).ToArray();
            var method = typeof(Math).GetMethod(c.Target.Name, argTypes)
                ?? throw new NotSupportedException($"Math.{c.Target.Name} not found for LINQ JIT.");

            return LinqExpr.Call(method, args);
        }

        protected override LinqExpr VisitUnknown(Expression expr) =>
            throw new NotSupportedException($"Unsupported ComputerAlgebra node in LINQ JIT: {expr.GetType().Name} ({expr})");
    }

    public static class LinqJitRunner
    {
        public static JitDspInstance Compile(DspGraph graph, LoweredDspProgram program)
        {
            var varMap = new Dictionary<Expression, LinqParam>();

            LinqParam GetOrCreateVar(Variable v)
            {
                if (!varMap.TryGetValue(v, out var p))
                {
                    p = LinqExpr.Variable(typeof(double), v.Name);
                    varMap[v] = p;
                }
                return p;
            }

            // 1. Allocate persistent slots: [0] = sampleRate, [1..P] = params, [P+1..P+S] = states
            var initialValues = new List<double> { 48000.0 };
            var paramSlots = new Dictionary<string, int>();
            var stateSlots = new List<(LinqParam LocalVar, int Slot)>();

            var sampleRateVar = GetOrCreateVar(graph.SampleRateVar);
            var inSampleVar = GetOrCreateVar(graph.InputVar);

            foreach (var p in graph.Parameters)
            {
                int slot = initialValues.Count;
                initialValues.Add(p.DefaultValue);
                paramSlots[p.Name] = slot;
                GetOrCreateVar(p.Var);
            }

            foreach (var s in graph.States)
            {
                int slot = initialValues.Count;
                initialValues.Add(s.InitialValue);
                stateSlots.Add((GetOrCreateVar(s.Var), slot));
            }

            // Register all CSE temporary variables
            foreach (var arrow in program.BlockRateAssignments.Concat(program.AudioRateAssignments))
                GetOrCreateVar((Variable)arrow.Left);

            var visitor = new LinqExpressionVisitor(varMap);

            // 2. Lambda parameters: (float[] in, float[] out, double[] storage)
            var inArrayParam = LinqExpr.Parameter(typeof(float[]), "in");
            var outArrayParam = LinqExpr.Parameter(typeof(float[]), "out");
            var storageArrayParam = LinqExpr.Parameter(typeof(double[]), "storage");

            var iVar = LinqExpr.Variable(typeof(int), "i");
            var numSamplesParam = LinqExpr.Parameter(typeof(int), "numSamples");
            var breakLabel = LinqExpr.Label("LoopBreak");

            var blockBody = new List<LinqExpr>
            {
                LinqExpr.Assign(sampleRateVar, LinqExpr.ArrayIndex(storageArrayParam, LinqExpr.Constant(0)))
            };

            // Load parameters from persistent storage
            foreach (var p in graph.Parameters)
            {
                int slot = paramSlots[p.Name];
                blockBody.Add(LinqExpr.Assign(
                    GetOrCreateVar(p.Var),
                    LinqExpr.ArrayIndex(storageArrayParam, LinqExpr.Constant(slot))));
            }

            // Load z^-1 states from persistent storage
            foreach (var (localVar, slot) in stateSlots)
            {
                blockBody.Add(LinqExpr.Assign(
                    localVar,
                    LinqExpr.ArrayIndex(storageArrayParam, LinqExpr.Constant(slot))));
            }

            // Execute hoisted control-rate assignments
            foreach (var arrow in program.BlockRateAssignments)
            {
                blockBody.Add(LinqExpr.Assign(
                    GetOrCreateVar((Variable)arrow.Left),
                    visitor.Visit(arrow.Right)));
            }

            // 3. Build sample loop
            var loopBody = new List<LinqExpr>
            {
                LinqExpr.Assign(inSampleVar, LinqExpr.Convert(LinqExpr.ArrayIndex(inArrayParam, iVar), typeof(double)))
            };

            foreach (var arrow in program.AudioRateAssignments)
            {
                loopBody.Add(LinqExpr.Assign(
                    GetOrCreateVar((Variable)arrow.Left),
                    visitor.Visit(arrow.Right)));
            }

            var outExpr = visitor.Visit(program.OutputExpression);
            loopBody.Add(LinqExpr.Assign(
                LinqExpr.ArrayAccess(outArrayParam, iVar),
                LinqExpr.Convert(outExpr, typeof(float))));

            foreach (var arrow in program.StateUpdates)
            {
                loopBody.Add(LinqExpr.Assign(
                    GetOrCreateVar((Variable)arrow.Left),
                    visitor.Visit(arrow.Right)));
            }

            loopBody.Add(LinqExpr.PostIncrementAssign(iVar));

            blockBody.Add(LinqExpr.Assign(iVar, LinqExpr.Constant(0)));
            blockBody.Add(LinqExpr.Loop(
                LinqExpr.IfThenElse(
                    LinqExpr.LessThan(iVar, numSamplesParam),
                    LinqExpr.Block(loopBody),
                    LinqExpr.Break(breakLabel)),
                breakLabel));

            // 4. Write updated z^-1 states back to persistent storage
            foreach (var (localVar, slot) in stateSlots)
            {
                blockBody.Add(LinqExpr.Assign(
                    LinqExpr.ArrayAccess(storageArrayParam, LinqExpr.Constant(slot)),
                    localVar));
            }

            var allLocals = varMap.Values.Append(iVar);
            var lambda = LinqExpr.Lambda<Action<float[], float[], int, double[]>>(
                LinqExpr.Block(allLocals, blockBody),
                inArrayParam, outArrayParam, numSamplesParam, storageArrayParam);

            return new JitDspInstance(lambda.Compile(), paramSlots, initialValues.ToArray());
        }
    }
}
