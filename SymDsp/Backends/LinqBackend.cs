using System.Reflection;

namespace SymDsp
{
    using LinqExpr = System.Linq.Expressions.Expression;
    using LinqParam = System.Linq.Expressions.ParameterExpression;

    public class JitDspInstance
    {
        private readonly Action<float[], float[], int, double[]> _processDelegate;
        private readonly Dictionary<string, int> _paramSlots;
        private readonly double[] _storage;

        internal JitDspInstance(
            Action<float[], float[], int, double[]> processDelegate,
            Dictionary<string, int> paramSlots,
            double[] initialStorage)
        {
            _processDelegate = processDelegate;
            _paramSlots = paramSlots;
            _storage = initialStorage;
        }

        public void Prepare(double sampleRate) => _storage[LinqBackend.SampleRateSlot] = sampleRate;

        public void SetParameter(string name, double value)
        {
            if (_paramSlots.TryGetValue(name, out int slot))
                _storage[slot] = value;
        }

        public void Process(float[] input, float[] output, int numSamples) =>
            _processDelegate(input, output, numSamples, _storage);

        public void Process(float[] input, float[] output) =>
            _processDelegate(input, output, input.Length, _storage);
    }

    /// <summary>
    /// Compiles a lowered program to a delegate with System.Linq.Expressions. Everything that persists
    /// between calls (sample rate, parameters, state) lives in one double[]: slot 0 is the sample rate, then
    /// the parameters, then the states. It's loaded into typed locals at the start of Process and the state
    /// is stored back at the end. Float values round-trip through double exactly.
    /// </summary>
    internal class LinqBackend : ProgramWalker
    {
        public const int SampleRateSlot = 0;

        private readonly Dictionary<Symbol, LinqParam> _locals = new();
        private readonly Dictionary<Symbol, int> _slots = new();
        private readonly LinqTranslator _translator;

        private readonly LinqParam _in = LinqExpr.Parameter(typeof(float[]), "in");
        private readonly LinqParam _out = LinqExpr.Parameter(typeof(float[]), "out");
        private readonly LinqParam _numSamples = LinqExpr.Parameter(typeof(int), "numSamples");
        private readonly LinqParam _storage = LinqExpr.Parameter(typeof(double[]), "storage");
        private readonly LinqParam _i = LinqExpr.Variable(typeof(int), "i");

        private readonly List<LinqExpr> _body = new();
        private readonly List<LinqExpr> _loopBody = new();
        private List<LinqExpr> _current;

        private LinqBackend()
        {
            _translator = new LinqTranslator(this);
            _current = _body;
        }

        public static JitDspInstance Compile(LoweredProgram program)
        {
            var backend = new LinqBackend();

            return backend.CompileProgram(program);
        }

        private JitDspInstance CompileProgram(LoweredProgram program)
        {
            var initialStorage = new List<double> { 48000.0 };
            _slots[program.SampleRate] = SampleRateSlot;

            var paramSlots = new Dictionary<string, int>();

            foreach (var p in program.Parameters)
            {
                _slots[p] = initialStorage.Count;
                paramSlots[p.Decl.Name] = initialStorage.Count;
                initialStorage.Add(p.Decl.DefaultValue);
            }

            foreach (var s in program.States)
            {
                _slots[s] = initialStorage.Count;
                initialStorage.Add(s.Decl.InitialValue);
            }

            WalkProcess(program);

            var lambda = LinqExpr.Lambda<Action<float[], float[], int, double[]>>(
                LinqExpr.Block(_locals.Values.Append(_i), _body),
                _in, _out, _numSamples, _storage);

            return new JitDspInstance(lambda.Compile(), paramSlots, initialStorage.ToArray());
        }

        protected override void BeginProcess(LoweredProgram program)
        {
            foreach (var symbol in new Symbol[] { program.SampleRate }.Concat(program.Parameters).Concat(program.States))
                _current.Add(LinqExpr.Assign(Local(symbol), FromStorage(symbol)));
        }

        protected override void EmitAssign(Assign assign) =>
            _current.Add(LinqExpr.Assign(Local(assign.Target), _translator.Translate(assign.Value)));

        protected override void BeginSampleLoop(LoweredProgram program)
        {
            _current = _loopBody;

            LinqExpr read = LinqExpr.ArrayIndex(_in, _i);
            _current.Add(LinqExpr.Assign(Local(program.Input), ConvertNumber(read, NumType.F32, program.Input.Type)));
        }

        protected override void EmitOutput(LExpr output) =>
            _current.Add(LinqExpr.Assign(
                LinqExpr.ArrayAccess(_out, _i),
                ConvertNumber(_translator.Translate(output), output.Type, NumType.F32)));

        protected override void EmitCommit(Commit commit) =>
            _current.Add(LinqExpr.Assign(Local(commit.State), _translator.Translate(commit.Value)));

        protected override void EndSampleLoop(LoweredProgram program)
        {
            _loopBody.Add(LinqExpr.PostIncrementAssign(_i));

            var breakLabel = LinqExpr.Label("LoopBreak");

            _current = _body;
            _current.Add(LinqExpr.Assign(_i, LinqExpr.Constant(0)));
            _current.Add(LinqExpr.Loop(
                LinqExpr.IfThenElse(
                    LinqExpr.LessThan(_i, _numSamples),
                    LinqExpr.Block(_loopBody),
                    LinqExpr.Break(breakLabel)),
                breakLabel));
        }

        protected override void EndProcess(LoweredProgram program)
        {
            foreach (var s in program.States)
                _current.Add(LinqExpr.Assign(Slot(s), ConvertNumber(Local(s), s.Type, NumType.F64)));
        }

        private LinqParam Local(Symbol symbol)
        {
            if (!_locals.TryGetValue(symbol, out var local))
            {
                local = LinqExpr.Variable(ClrType(symbol.Type), symbol.Name);
                _locals[symbol] = local;
            }

            return local;
        }

        private LinqExpr Slot(Symbol symbol) => LinqExpr.ArrayAccess(_storage, LinqExpr.Constant(_slots[symbol]));

        private LinqExpr FromStorage(Symbol symbol) => ConvertNumber(Slot(symbol), NumType.F64, symbol.Type);

        private static LinqExpr ConvertNumber(LinqExpr value, NumType from, NumType to) =>
            from == to ? value : LinqExpr.Convert(value, ClrType(to));

        private static Type ClrType(NumType type) => type switch
        {
            NumType.F64 => typeof(double),
            NumType.F32 => typeof(float),
            NumType.Bool => typeof(bool),
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };

        private class LinqTranslator(LinqBackend backend) : ExprTranslator<LinqExpr>
        {
            protected override LinqExpr Const(double value, NumType type) =>
                type == NumType.F32 ? LinqExpr.Constant((float)value) : LinqExpr.Constant(value);

            protected override LinqExpr Ref(Symbol symbol) => backend.Local(symbol);

            protected override LinqExpr Unary(UnaryOp op, LinqExpr operand, NumType type) => LinqExpr.Negate(operand);

            protected override LinqExpr Binary(BinaryOp op, LinqExpr left, LinqExpr right, NumType operandType) => op switch
            {
                BinaryOp.Add => LinqExpr.Add(left, right),
                BinaryOp.Sub => LinqExpr.Subtract(left, right),
                BinaryOp.Mul => LinqExpr.Multiply(left, right),
                BinaryOp.Div => LinqExpr.Divide(left, right),
                BinaryOp.Lt => LinqExpr.LessThan(left, right),
                BinaryOp.Le => LinqExpr.LessThanOrEqual(left, right),
                BinaryOp.Gt => LinqExpr.GreaterThan(left, right),
                BinaryOp.Ge => LinqExpr.GreaterThanOrEqual(left, right),
                BinaryOp.Min or BinaryOp.Max => LinqExpr.Call(MathMethod(op.ToString(), operandType, 2), left, right),
                _ => throw new NotSupportedException($"Unknown operator {op}."),
            };

            protected override LinqExpr Intrinsic(MathFn fn, LinqExpr[] args, NumType type) =>
                LinqExpr.Call(MathMethod(fn.ToString(), type, args.Length), args);

            protected override LinqExpr Select(LinqExpr condition, LinqExpr ifTrue, LinqExpr ifFalse, NumType type) =>
                LinqExpr.Condition(condition, ifTrue, ifFalse);

            protected override LinqExpr Convert(LinqExpr operand, NumType from, NumType to)
            {
                // LINQ has no bool-to-number conversion: false is 0, true is 1.
                if (from == NumType.Bool)
                    return LinqExpr.Condition(operand, Const(1.0, to), Const(0.0, to));

                return LinqExpr.Convert(operand, ClrType(to));
            }

            // MathF for float, Math for double, so float math stays in float.
            private static MethodInfo MathMethod(string name, NumType type, int argCount)
            {
                Type mathType = type == NumType.F32 ? typeof(MathF) : typeof(Math);
                Type[] argTypes = Enumerable.Repeat(ClrType(type), argCount).ToArray();

                return mathType.GetMethod(name, argTypes)
                    ?? throw new NotSupportedException($"{mathType.Name}.{name} not found.");
            }
        }
    }
}
