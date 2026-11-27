namespace SymDsp
{
    /// <summary>
    /// Turns a built DspGraph into a LoweredProgram. This is the one place semantic decisions are made, so
    /// every backend computes the same thing:
    ///
    /// 1. Typing: every node gets F64, F32 or Bool from the precision and its rate (block or sample).
    ///    Where types meet, an explicit LConvert is inserted, and a Bool used as a number becomes 0 or 1.
    ///    Identical pure expressions are merged into one, whether the author shared them or built them
    ///    separately. This is purely structural (no algebra), so results don't change.
    /// 2. Hoisting and shared values: block-rate math used by per-sample code moves into Block. A value with
    ///    more than one use becomes a temporary, so it's computed once.
    /// 3. Commit: every next state value is computed before any state is assigned.
    /// 4. Naming: every symbol gets one collision-free identifier (see Namer).
    /// </summary>
    internal static class DspLowering
    {
        public static LoweredProgram Lower(DspGraph graph, DspPrecision precision, IEnumerable<string>? reservedNames = null)
        {
            var output = graph.Output
                ?? throw new InvalidOperationException("The graph has no output. Build it with DspCompiler.Build.");

            var (blockType, sampleType) = precision switch
            {
                DspPrecision.Double => (NumType.F64, NumType.F64),
                DspPrecision.Float => (NumType.F32, NumType.F32),
                DspPrecision.FloatSampleDoubleBlock => (NumType.F64, NumType.F32),
                _ => throw new ArgumentOutOfRangeException(nameof(precision)),
            };

            // Parameters and the sample rate are only read by block-rate code (directly or via a conversion),
            // so they're stored in the block type. States are read and written per sample.
            var input = new InputSymbol(sampleType);
            var sampleRate = new SampleRateSymbol(blockType);
            var parameters = graph.Parameters.Select((p, i) => new ParamSymbol(p, i, blockType)).ToList();
            var states = graph.States.Select(s => new StateSymbol(s, sampleType)).ToList();

            var typer = new Typer(blockType, sampleType, input, sampleRate, parameters, states);

            LExpr typedOutput = typer.Coerce(output, sampleType);

            var typedNexts = states
                .Where(s => s.Decl.Next is not null)
                .Select(s => (State: s, Value: typer.Coerce(s.Decl.Next!, sampleType)))
                .ToList();

            var hoister = new Hoister([typedOutput, .. typedNexts.Select(n => n.Value)]);

            LExpr loweredOutput = hoister.Rewrite(typedOutput);

            var nexts = typedNexts.Select(n => (n.State, Value: hoister.Rewrite(n.Value))).ToList();

            // Generators assign states one after another, so a next value that could read a state goes into
            // a temporary first. These temporaries come after every other per-sample assignment.
            var commits = new List<Commit>();

            foreach (var (state, value) in nexts)
            {
                bool safeToAssignDirectly = value is LConst || (value is LRef r && r.Symbol is not StateSymbol);

                if (safeToAssignDirectly)
                {
                    commits.Add(new Commit(state, value));
                    continue;
                }

                var temp = new TempSymbol(value.Type);
                hoister.Sample.Add(new Assign(temp, value));

                commits.Add(new Commit(state, new LRef(temp)));
            }

            var program = new LoweredProgram(
                precision,
                blockType,
                sampleType,
                input,
                sampleRate,
                parameters,
                states,
                hoister.Block,
                hoister.Sample,
                loweredOutput,
                commits);

            Namer.AssignNames(program, reservedNames ?? []);

            return program;
        }

        /// <summary>Translates IR nodes into typed expressions.</summary>
        private class Typer(
            NumType blockType,
            NumType sampleType,
            InputSymbol input,
            SampleRateSymbol sampleRate,
            IReadOnlyList<ParamSymbol> parameters,
            IReadOnlyList<StateSymbol> states)
        {
            private readonly Dictionary<DspNode, bool> _isSampleRate = new(ReferenceEqualityComparer.Instance);
            private readonly Dictionary<DspNode, LExpr> _typed = new(ReferenceEqualityComparer.Instance);
            private readonly Dictionary<LExpr, LExpr> _merged = new(ShallowStructuralComparer.Instance);

            private readonly Dictionary<ParamDecl, ParamSymbol> _params = parameters.ToDictionary(p => p.Decl);
            private readonly Dictionary<StateDecl, StateSymbol> _states = states.ToDictionary(s => s.Decl);

            /// <summary>The node as an expression of the given type. Constants take the type directly.</summary>
            public LExpr Coerce(DspNode node, NumType type)
            {
                if (node is ConstNode c)
                {
                    if (type == NumType.Bool)
                        throw new InvalidOperationException("A constant can't be used as a condition.");

                    return Merge(new LConst(c.Value, type));
                }

                return Convert(Typed(node), type);
            }

            private LExpr Convert(LExpr expr, NumType type)
            {
                if (expr.Type == type)
                    return expr;

                if (type == NumType.Bool)
                    throw new InvalidOperationException("Only comparisons can be used as conditions.");

                return Merge(new LConvert(expr, type));
            }

            /// <summary>
            /// Returns the existing identical expression, if there is one. Children are always merged before
            /// their parents, so identical subtrees end up as one object, and later passes share it.
            /// </summary>
            private LExpr Merge(LExpr expr)
            {
                if (_merged.TryGetValue(expr, out var existing))
                    return existing;

                _merged[expr] = expr;

                return expr;
            }

            private NumType NumericType(DspNode node) => IsSampleRate(node) ? sampleType : blockType;

            private bool IsSampleRate(DspNode node)
            {
                if (_isSampleRate.TryGetValue(node, out bool known))
                    return known;

                bool result = node switch
                {
                    InputNode or StateReadNode => true,
                    ConstNode or ParamNode or SampleRateNode => false,
                    UnaryNode u => IsSampleRate(u.Operand),
                    BinaryNode b => IsSampleRate(b.Left) | IsSampleRate(b.Right),
                    IntrinsicNode i => i.Args.Aggregate(false, (any, a) => IsSampleRate(a) | any),
                    SelectNode s => IsSampleRate(s.Condition) | IsSampleRate(s.IfTrue) | IsSampleRate(s.IfFalse),
                    _ => throw new NotSupportedException($"Unknown node {node.GetType().Name}."),
                };

                _isSampleRate[node] = result;

                return result;
            }

            private LExpr Typed(DspNode node)
            {
                if (_typed.TryGetValue(node, out var existing))
                    return existing;

                LExpr expr = node switch
                {
                    ConstNode c => new LConst(c.Value, blockType),
                    InputNode => new LRef(input),
                    SampleRateNode => new LRef(sampleRate),
                    ParamNode p => new LRef(_params[p.Decl]),
                    StateReadNode s => new LRef(_states[s.Decl]),
                    UnaryNode u => new LUnary(u.Op, Coerce(u.Operand, NumericType(u))),
                    BinaryNode b => new LBinary(b.Op, Coerce(b.Left, NumericType(b)), Coerce(b.Right, NumericType(b))),
                    IntrinsicNode i => new LIntrinsic(i.Fn, i.Args.Select(a => Coerce(a, NumericType(i))).ToList(), NumericType(i)),
                    SelectNode s => Select(s),
                    _ => throw new NotSupportedException($"Unknown node {node.GetType().Name}."),
                };

                expr = Merge(expr);
                _typed[node] = expr;

                return expr;
            }

            private LExpr Select(SelectNode s)
            {
                NumType resultType = s.Type == DspType.Bool ? NumType.Bool : NumericType(s);

                return new LSelect(
                    Coerce(s.Condition, NumType.Bool),
                    Coerce(s.IfTrue, resultType),
                    Coerce(s.IfFalse, resultType));
            }
        }

        /// <summary>Decides which expressions become temporaries, and in which section they're computed.</summary>
        private class Hoister
        {
            private readonly Dictionary<LExpr, int> _uses = new(ReferenceEqualityComparer.Instance);
            private readonly HashSet<LExpr> _usedPerSample = new(ReferenceEqualityComparer.Instance);
            private readonly Dictionary<LExpr, bool> _isSampleRate = new(ReferenceEqualityComparer.Instance);
            private readonly Dictionary<LExpr, LExpr> _rewritten = new(ReferenceEqualityComparer.Instance);

            public Hoister(IEnumerable<LExpr> roots)
            {
                // Roots (the output and next state values) are used by the per-sample code.
                foreach (var root in roots)
                    CountUse(root, perSampleUser: true);
            }

            public List<Assign> Block { get; } = new();
            public List<Assign> Sample { get; } = new();

            private void CountUse(LExpr expr, bool perSampleUser)
            {
                if (perSampleUser)
                    _usedPerSample.Add(expr);

                bool firstVisit = !_uses.TryGetValue(expr, out int count);
                _uses[expr] = count + 1;

                if (!firstVisit)
                    return;

                bool sampleRate = IsSampleRate(expr);

                foreach (var child in Children(expr))
                    CountUse(child, sampleRate);
            }

            private bool IsSampleRate(LExpr expr)
            {
                if (_isSampleRate.TryGetValue(expr, out bool known))
                    return known;

                bool result = expr switch
                {
                    LConst => false,
                    LRef r => r.Symbol is InputSymbol or StateSymbol,
                    _ => Children(expr).Aggregate(false, (any, c) => IsSampleRate(c) | any),
                };

                _isSampleRate[expr] = result;

                return result;
            }

            /// <summary>The expression with hoisted and shared parts replaced by references to temporaries.</summary>
            public LExpr Rewrite(LExpr expr)
            {
                if (expr is LConst or LRef)
                    return expr;

                if (_rewritten.TryGetValue(expr, out var existing))
                    return existing;

                // Children first, so temporaries are assigned in dependency order.
                LExpr rebuilt = expr switch
                {
                    LUnary u => new LUnary(u.Op, Rewrite(u.Operand)),
                    LBinary b => new LBinary(b.Op, Rewrite(b.Left), Rewrite(b.Right)),
                    LIntrinsic i => new LIntrinsic(i.Fn, i.Args.Select(Rewrite).ToList(), i.Type),
                    LSelect s => new LSelect(Rewrite(s.Condition), Rewrite(s.IfTrue), Rewrite(s.IfFalse)),
                    LConvert c => new LConvert(Rewrite(c.Operand), c.Type),
                    _ => throw new NotSupportedException($"Unknown expression {expr.GetType().Name}."),
                };

                bool sampleRate = IsSampleRate(expr);
                bool shared = _uses.GetValueOrDefault(expr) > 1;

                // Block-rate math becomes a temporary where per-sample code uses it, so it runs once per block.
                // Block-rate math used once by other block-rate math stays inline in that expression.
                bool makeTemp = sampleRate ? shared : shared || _usedPerSample.Contains(expr);

                LExpr result = rebuilt;

                if (makeTemp)
                {
                    var temp = new TempSymbol(expr.Type);
                    (sampleRate ? Sample : Block).Add(new Assign(temp, rebuilt));

                    result = new LRef(temp);
                }

                _rewritten[expr] = result;

                return result;
            }

            private static IEnumerable<LExpr> Children(LExpr expr) => expr switch
            {
                LUnary u => [u.Operand],
                LBinary b => [b.Left, b.Right],
                LIntrinsic i => i.Args,
                LSelect s => [s.Condition, s.IfTrue, s.IfFalse],
                LConvert c => [c.Operand],
                _ => [],
            };
        }
    }
}
