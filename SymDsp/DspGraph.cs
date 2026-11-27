namespace SymDsp
{
    public readonly struct Signal
    {
        internal DspNode Node { get; }

        internal Signal(DspNode node) => Node = node;

        public static implicit operator Signal(double value) => new(new ConstNode(value));

        public static Signal operator +(Signal a, Signal b) => Binary(BinaryOp.Add, a, b);
        public static Signal operator -(Signal a, Signal b) => Binary(BinaryOp.Sub, a, b);
        public static Signal operator *(Signal a, Signal b) => Binary(BinaryOp.Mul, a, b);
        public static Signal operator /(Signal a, Signal b) => Binary(BinaryOp.Div, a, b);
        public static Signal operator -(Signal a) => new(new UnaryNode(UnaryOp.Neg, a.Node));
        public static Signal operator +(Signal a) => a;

        // Comparisons produce a Bool signal: 0 or 1 when used as a number, and the only kind of
        // condition DspMath.Select accepts.
        public static Signal operator >(Signal a, Signal b) => Binary(BinaryOp.Gt, a, b);
        public static Signal operator <(Signal a, Signal b) => Binary(BinaryOp.Lt, a, b);
        public static Signal operator >=(Signal a, Signal b) => Binary(BinaryOp.Ge, a, b);
        public static Signal operator <=(Signal a, Signal b) => Binary(BinaryOp.Le, a, b);

        internal static Signal Binary(BinaryOp op, Signal a, Signal b) => new(new BinaryNode(op, a.Node, b.Node));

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

    /// <summary>A value kept from one sample to the next. Reads see the previous sample's value.</summary>
    public class StateDecl
    {
        internal StateDecl(string hint, int index, double initialValue)
        {
            Hint = hint;
            Index = index;
            InitialValue = initialValue;

            ReadNode = new StateReadNode(this);
        }

        /// <summary>Short name used for generated identifiers, for example "z1" or "bq1".</summary>
        public string Hint { get; }

        /// <summary>Position in the graph's state list.</summary>
        public int Index { get; }

        public double InitialValue { get; }

        internal StateReadNode ReadNode { get; }

        /// <summary>The value the state takes at the end of the sample, or null if it's never written.</summary>
        internal DspNode? Next { get; private set; }

        public Signal Read() => new(ReadNode);

        public void Write(Signal next) => Next = next.Node;
    }

    public class ParamDecl
    {
        internal ParamDecl(string name, double defaultValue, double min, double max)
        {
            Name = name;
            DefaultValue = defaultValue;
            Min = min;
            Max = max;

            Node = new ParamNode(this);
        }

        public string Name { get; }
        public double DefaultValue { get; }
        public double Min { get; }
        public double Max { get; }

        internal ParamNode Node { get; }
    }

    public class DspGraph
    {
        private readonly List<StateDecl> _states = new();
        private readonly List<ParamDecl> _params = new();
        private readonly Dictionary<string, ParamDecl> _paramsByName = new();

        private static readonly AsyncLocal<DspGraph?> _current = new();

        public static DspGraph Current =>
            _current.Value ?? throw new InvalidOperationException(
                "No active DspGraph. Wrap your DSP construction in 'using (graph.EnterScope())'.");

        public static Signal SampleRate => Current.SampleRateSignal;
        public static Signal Input => Current.InputSignal;

        public IReadOnlyList<StateDecl> States => _states;

        /// <summary>Parameters in the order they were declared. Generated code indexes them in this order.</summary>
        public IReadOnlyList<ParamDecl> Parameters => _params;

        internal InputNode InputNode { get; } = new();
        internal SampleRateNode SampleRateNode { get; } = new();

        /// <summary>The effect's output, set when the graph is built.</summary>
        internal DspNode? Output { get; set; }

        public Signal InputSignal => new(InputNode);
        public Signal SampleRateSignal => new(SampleRateNode);

        public IDisposable EnterScope()
        {
            var previous = _current.Value;
            _current.Value = this;

            return new ScopeRestorer(previous);
        }

        private class ScopeRestorer(DspGraph? previous) : IDisposable
        {
            public void Dispose() => _current.Value = previous;
        }

        public Signal AddParameter(string name, double defaultValue = 0.0, double min = 0.0, double max = 1.0)
        {
            if (!_paramsByName.TryGetValue(name, out var decl))
            {
                decl = new ParamDecl(name, defaultValue, min, max);

                _params.Add(decl);
                _paramsByName[name] = decl;
            }

            return new Signal(decl.Node);
        }

        public StateDecl CreateState(string hint = "state", double initialValue = 0.0)
        {
            var state = new StateDecl(hint, _states.Count, initialValue);
            _states.Add(state);

            return state;
        }
    }
}
