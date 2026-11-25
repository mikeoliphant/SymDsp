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
        public static Signal operator -(Signal a) => new(-a.Expr);
        public static Signal operator +(Signal a) => a;

        public static Signal operator >(Signal a, Signal b) => new(Call.New("Gt", a.Expr, b.Expr));
        public static Signal operator <(Signal a, Signal b) => new(Call.New("Lt", a.Expr, b.Expr));
        public static Signal operator >=(Signal a, Signal b) => new(Call.New("Ge", a.Expr, b.Expr));
        public static Signal operator <=(Signal a, Signal b) => new(Call.New("Le", a.Expr, b.Expr));

        public Signal Prev(double initialValue = 0.0)
        {
            var state = DspGraph.Current.CreateState("z1", initialValue);
            state.Write(this);
            return state.Read();
        }

        public Signal Feedback(Func<Signal, Signal, Signal> loopBody, double initialValue = 0.0)
        {
            var state = DspGraph.Current.CreateState("fb", initialValue);
            Signal next = loopBody(this, state.Read());
            state.Write(next);
            return next;
        }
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

        private static readonly AsyncLocal<DspGraph?> _current = new();

        public static DspGraph Current =>
            _current.Value ?? throw new InvalidOperationException(
                "No active DspGraph. Wrap your DSP construction in 'using (graph.EnterScope())'.");

        public static Signal SampleRate => Current.SampleRateSignal;
        public static Signal Input => Current.InputSignal;

        public IReadOnlyList<StateVar> States => _states;
        public IReadOnlyCollection<ParamDescriptor> Parameters => _params.Values;

        public Variable InputVar { get; } = Variable.New("inSample");
        public Variable SampleRateVar { get; } = Variable.New("sampleRate");

        public Signal InputSignal => new(InputVar);
        public Signal SampleRateSignal => new(SampleRateVar);

        public IDisposable EnterScope()
        {
            var previous = _current.Value;
            _current.Value = this;
            return new ScopeRestorer(previous);
        }

        private sealed class ScopeRestorer(DspGraph? previous) : IDisposable
        {
            public void Dispose() => _current.Value = previous;
        }

        public Signal AddParameter(string name, double defaultValue = 0.0, double min = 0.0, double max = 1.0)
        {
            if (!_params.TryGetValue(name, out var desc))
            {
                desc = new ParamDescriptor(name, defaultValue, min, max, Variable.New(name));
                _params[name] = desc;
            }
            return new Signal(desc.Var);
        }

        public StateVar CreateState(string prefix = "state", double initialValue = 0.0)
        {
            var state = new StateVar($"{prefix}_{_states.Count}", initialValue);
            _states.Add(state);
            return state;
        }
    }
}
