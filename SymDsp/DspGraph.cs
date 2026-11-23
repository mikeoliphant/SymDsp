using ComputerAlgebra;

namespace SymDsp
{
    public readonly struct Signal
    {
        public Expression Expr { get; }
        public Signal(Expression expr) => Expr = expr;

        public static implicit operator Signal(double value) => new(Constant.New(value));
        public static implicit operator Signal(Expression expr) => new(expr);

        public static Signal operator +(Signal a, Signal b) => new(a.Expr + b.Expr);
        public static Signal operator -(Signal a, Signal b) => new(a.Expr - b.Expr);
        public static Signal operator *(Signal a, Signal b) => new(a.Expr * b.Expr);
        public static Signal operator /(Signal a, Signal b) => new(a.Expr / b.Expr);
    }

    public class StateVar
    {
        public Variable Var { get; }
        public double InitialValue { get; }
        public Expression? NextExpr { get; private set; }

        public StateVar(string name, double initialValue = 0.0)
        {
            Var = Variable.New(name);
            InitialValue = initialValue;
        }

        public Signal Read() => new(Var);
        public void Write(Signal next) => NextExpr = next.Expr;
    }

    public record ParamDescriptor(string Name, double DefaultValue, double Min, double Max, Variable Var);

    public class DspGraph
    {
        private readonly List<StateVar> _states = new();
        private readonly Dictionary<string, ParamDescriptor> _params = new();

        public IReadOnlyList<StateVar> States => _states;
        public IReadOnlyCollection<ParamDescriptor> Parameters => _params.Values;

        public Signal Input { get; } = new(Variable.New("inSample"));
        public Signal SampleRate { get; } = new(Variable.New("sampleRate"));

        public Signal Param(string name, double defaultValue = 0.0, double min = 0.0, double max = 1.0)
        {
            if (!_params.TryGetValue(name, out var desc))
            {
                desc = new ParamDescriptor(name, defaultValue, min, max, Variable.New(name));
                _params[name] = desc;
            }
            return new Signal(desc.Var);
        }

        public StateVar CreateState(string name, double initialValue = 0.0)
        {
            var state = new StateVar(name, initialValue);
            _states.Add(state);
            return state;
        }
    }
}
