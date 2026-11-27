namespace SymDsp
{
    // SymDsp's program representation (IR). Nodes are compared by object identity and are never rewritten
    // when built, so the structure the author wrote is kept: a Signal used twice is the same node.
    // See SymDsp-Design-IR.md.

    internal enum DspType
    {
        Real,
        Bool,
    }

    internal enum UnaryOp
    {
        Neg,
    }

    internal enum BinaryOp
    {
        Add,
        Sub,
        Mul,
        Div,
        Min,
        Max,
        Lt,
        Le,
        Gt,
        Ge,
    }

    internal enum MathFn
    {
        Sin,
        Cos,
        Tanh,
        Exp,
        Log,
        Sqrt,
        Abs,
        Floor,
    }

    internal abstract class DspNode
    {
        public abstract DspType Type { get; }
    }

    internal class ConstNode(double value) : DspNode
    {
        public double Value { get; } = value;

        public override DspType Type => DspType.Real;
    }

    internal class InputNode : DspNode
    {
        public override DspType Type => DspType.Real;
    }

    internal class SampleRateNode : DspNode
    {
        public override DspType Type => DspType.Real;
    }

    internal class ParamNode(ParamDecl decl) : DspNode
    {
        public ParamDecl Decl { get; } = decl;

        public override DspType Type => DspType.Real;
    }

    internal class StateReadNode(StateDecl decl) : DspNode
    {
        public StateDecl Decl { get; } = decl;

        public override DspType Type => DspType.Real;
    }

    internal class UnaryNode(UnaryOp op, DspNode operand) : DspNode
    {
        public UnaryOp Op { get; } = op;
        public DspNode Operand { get; } = operand;

        public override DspType Type => DspType.Real;
    }

    /// <summary>
    /// Comparisons produce Bool. Arithmetic, Min and Max produce Real; a Bool operand counts as 0 or 1.
    /// </summary>
    internal class BinaryNode(BinaryOp op, DspNode left, DspNode right) : DspNode
    {
        public BinaryOp Op { get; } = op;
        public DspNode Left { get; } = left;
        public DspNode Right { get; } = right;

        public override DspType Type => IsComparison(Op) ? DspType.Bool : DspType.Real;

        public static bool IsComparison(BinaryOp op) => op is BinaryOp.Lt or BinaryOp.Le or BinaryOp.Gt or BinaryOp.Ge;
    }

    internal class IntrinsicNode(MathFn fn, params DspNode[] args) : DspNode
    {
        public MathFn Fn { get; } = fn;
        public IReadOnlyList<DspNode> Args { get; } = args;

        public override DspType Type => DspType.Real;
    }

    /// <summary>The condition must be a Bool, so no backend needs a hidden threshold.</summary>
    internal class SelectNode : DspNode
    {
        public SelectNode(DspNode condition, DspNode ifTrue, DspNode ifFalse)
        {
            if (condition.Type != DspType.Bool)
            {
                throw new ArgumentException(
                    "Select's condition must be a comparison (for example x > 0.5), not a number.", nameof(condition));
            }

            Condition = condition;
            IfTrue = ifTrue;
            IfFalse = ifFalse;
        }

        public DspNode Condition { get; }
        public DspNode IfTrue { get; }
        public DspNode IfFalse { get; }

        public override DspType Type =>
            IfTrue.Type == DspType.Bool && IfFalse.Type == DspType.Bool ? DspType.Bool : DspType.Real;
    }
}
