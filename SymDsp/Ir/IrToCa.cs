using ComputerAlgebra;

namespace SymDsp
{
    // TEMPORARY (migration step 2): a ComputerAlgebra view of an IR graph, so the old DspOptimizer and
    // generators keep working unchanged. Step 3 replaces them with IR passes and backends, and this file goes.

    internal record CaState(Variable Var, double InitialValue, Expression? NextExpr);

    internal record CaParam(string Name, double DefaultValue, double Min, double Max, Variable Var);

    internal record CaGraphView(
        Variable InputVar,
        Variable SampleRateVar,
        IReadOnlyList<CaParam> Parameters,
        IReadOnlyList<CaState> States,
        Expression Output);

    /// <summary>
    /// Builds the same ComputerAlgebra expressions the DSL used to build directly, with the same variable
    /// names, so the lowered program and the generated code don't change.
    /// </summary>
    internal class IrToCa
    {
        private readonly Dictionary<DspNode, Expression> _converted = new(ReferenceEqualityComparer.Instance);

        private readonly Variable _inputVar = Variable.New("inSample");
        private readonly Variable _sampleRateVar = Variable.New("sampleRate");
        private readonly Dictionary<ParamDecl, Variable> _paramVars = new();
        private readonly Dictionary<StateDecl, Variable> _stateVars = new();

        public static CaGraphView Convert(DspGraph graph)
        {
            var output = graph.Output
                ?? throw new InvalidOperationException("The graph has no output. Build it with DspCompiler.Build.");

            var converter = new IrToCa();

            foreach (var p in graph.Parameters)
                converter._paramVars[p] = Variable.New(p.Name);

            foreach (var s in graph.States)
                converter._stateVars[s] = Variable.New($"{s.Hint}_{s.Index}");

            Expression outputExpr = converter.ToCa(output);

            var states = graph.States
                .Select(s => new CaState(converter._stateVars[s], s.InitialValue, s.Next is { } next ? converter.ToCa(next) : null))
                .ToList();

            var parameters = graph.Parameters
                .Select(p => new CaParam(p.Name, p.DefaultValue, p.Min, p.Max, converter._paramVars[p]))
                .ToList();

            return new CaGraphView(converter._inputVar, converter._sampleRateVar, parameters, states, outputExpr);
        }

        private Expression ToCa(DspNode node)
        {
            if (_converted.TryGetValue(node, out var existing))
                return existing;

            Expression expr = node switch
            {
                ConstNode c => Constant.New(c.Value),
                InputNode => _inputVar,
                SampleRateNode => _sampleRateVar,
                ParamNode p => _paramVars[p.Decl],
                StateReadNode s => _stateVars[s.Decl],
                UnaryNode { Op: UnaryOp.Neg } u => -ToCa(u.Operand),
                BinaryNode b => Binary(b),
                IntrinsicNode i => Call.New(i.Fn.ToString(), i.Args.Select(ToCa)),
                SelectNode s => Call.New("Select", ToCa(s.Condition), ToCa(s.IfTrue), ToCa(s.IfFalse)),
                _ => throw new NotSupportedException($"No ComputerAlgebra conversion for {node.GetType().Name}."),
            };

            _converted[node] = expr;

            return expr;
        }

        private Expression Binary(BinaryNode b)
        {
            Expression l = ToCa(b.Left);
            Expression r = ToCa(b.Right);

            return b.Op switch
            {
                BinaryOp.Add => l + r,
                BinaryOp.Sub => l - r,
                BinaryOp.Mul => l * r,
                BinaryOp.Div => l / r,
                BinaryOp.Min => Call.New("Min", l, r),
                BinaryOp.Max => Call.New("Max", l, r),
                BinaryOp.Lt => Call.New("Lt", l, r),
                BinaryOp.Le => Call.New("Le", l, r),
                BinaryOp.Gt => Call.New("Gt", l, r),
                BinaryOp.Ge => Call.New("Ge", l, r),
                _ => throw new NotSupportedException($"No ComputerAlgebra conversion for {b.Op}."),
            };
        }
    }
}
