namespace SymDsp
{
    // The lowered program: what every backend translates. All semantic decisions have been made by the time
    // it exists. Every expression has a concrete type, conversions are explicit nodes, block-rate math is
    // hoisted into Block, shared values are temporaries, and Commit only reads values computed beforehand.
    // Backends never decide anything; they only spell it out.

    internal enum NumType
    {
        F64,
        F32,
        Bool,
    }

    internal abstract class Symbol(NumType type)
    {
        public NumType Type { get; } = type;

        /// <summary>The identifier in generated code, unique across every symbol of the program.</summary>
        public string Name { get; set; } = "";
    }

    internal class InputSymbol(NumType type) : Symbol(type);

    internal class SampleRateSymbol(NumType type) : Symbol(type);

    internal class ParamSymbol(ParamDecl decl, int index, NumType type) : Symbol(type)
    {
        public ParamDecl Decl { get; } = decl;

        /// <summary>Index used by the generated SetParameter(int, double).</summary>
        public int Index { get; } = index;
    }

    internal class StateSymbol(StateDecl decl, NumType type) : Symbol(type)
    {
        public StateDecl Decl { get; } = decl;
    }

    internal class TempSymbol(NumType type) : Symbol(type);

    internal abstract class LExpr(NumType type)
    {
        public NumType Type { get; } = type;

        /// <summary>
        /// Pure expressions give the same result for the same operands, so identical ones are merged.
        /// Every expression is pure today; future impure ones (noise, anything with side effects) override
        /// this to return false, so two of them never become one.
        /// </summary>
        public virtual bool IsPure => true;
    }

    internal class LConst(double value, NumType type) : LExpr(type)
    {
        public double Value { get; } = value;
    }

    internal class LRef(Symbol symbol) : LExpr(symbol.Type)
    {
        public Symbol Symbol { get; } = symbol;
    }

    internal class LUnary(UnaryOp op, LExpr operand) : LExpr(operand.Type)
    {
        public UnaryOp Op { get; } = op;
        public LExpr Operand { get; } = operand;
    }

    /// <summary>Both operands have the same type. Comparisons produce Bool; everything else the operand type.</summary>
    internal class LBinary(BinaryOp op, LExpr left, LExpr right)
        : LExpr(BinaryNode.IsComparison(op) ? NumType.Bool : left.Type)
    {
        public BinaryOp Op { get; } = op;
        public LExpr Left { get; } = left;
        public LExpr Right { get; } = right;
    }

    internal class LIntrinsic(MathFn fn, IReadOnlyList<LExpr> args, NumType type) : LExpr(type)
    {
        public MathFn Fn { get; } = fn;
        public IReadOnlyList<LExpr> Args { get; } = args;
    }

    internal class LSelect(LExpr condition, LExpr ifTrue, LExpr ifFalse) : LExpr(ifTrue.Type)
    {
        public LExpr Condition { get; } = condition;
        public LExpr IfTrue { get; } = ifTrue;
        public LExpr IfFalse { get; } = ifFalse;
    }

    /// <summary>F64 to F32, F32 to F64, or Bool to a number (false is 0, true is 1).</summary>
    internal class LConvert(LExpr operand, NumType type) : LExpr(type)
    {
        public LExpr Operand { get; } = operand;
    }

    internal record Assign(TempSymbol Target, LExpr Value);

    internal record Commit(StateSymbol State, LExpr Value);

    internal record LoweredProgram(
        DspPrecision Precision,
        NumType BlockType,
        NumType SampleType,
        InputSymbol Input,
        SampleRateSymbol SampleRate,
        IReadOnlyList<ParamSymbol> Parameters,
        IReadOnlyList<StateSymbol> States,
        IReadOnlyList<Assign> Block,     // once per Process call, before the sample loop
        IReadOnlyList<Assign> Sample,    // per sample, in dependency order
        LExpr Output,                    // per sample, after Sample and before Commit
        IReadOnlyList<Commit> Commits);  // per sample, last; reads only values computed before it
}
