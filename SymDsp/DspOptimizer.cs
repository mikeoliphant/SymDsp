using ComputerAlgebra;

namespace SymDsp
{
    public record LoweredDspProgram(
        IReadOnlyList<Arrow> BlockRateAssignments, // e.g., [tmp0 -> 1.0 / sampleRate, tmp1 -> ...]
        IReadOnlyList<Arrow> AudioRateAssignments, // e.g., [tmp2 -> lpState + tmp1 * (inSample - lpState)]
        IReadOnlyList<Arrow> StateUpdates,         // e.g., [lpState -> tmp2]
        Expression OutputExpression                // e.g., tmp2
    );

    public static class DspOptimizer
    {
        public static LoweredDspProgram Lower(
            DspGraph graph,
            Expression outputExpr,
            IEnumerable<Variable> audioRateInputs)
        {
            var audioVars = new HashSet<Variable>(audioRateInputs);
            audioVars.UnionWith(graph.States.Select(s => s.Var));

            var refCounts = new Dictionary<Expression, int>();
            var isAudio = new Dictionary<Expression, bool>();

            void Analyze(Expression expr)
            {
                if (refCounts.TryGetValue(expr, out int c))
                {
                    refCounts[expr] = c + 1;
                    return;
                }
                refCounts[expr] = 1;

                bool audio = expr switch
                {
                    Constant => false,
                    Variable v => audioVars.Contains(v),
                    Sum s => s.Terms.Select(t => { Analyze(t); return isAudio[t]; }).ToList().Any(x => x),
                    Product p => p.Terms.Select(t => { Analyze(t); return isAudio[t]; }).ToList().Any(x => x),
                    Power pow => new[] { pow.Left, pow.Right }.Select(t => { Analyze(t); return isAudio[t]; }).ToList().Any(x => x),
                    Call call => call.Arguments.Select(t => { Analyze(t); return isAudio[t]; }).ToList().Any(x => x),
                    _ => true
                };
                isAudio[expr] = audio;
            }

            Analyze(outputExpr);

            foreach (var s in graph.States)
            {
                if (s.NextExpr is { } nextExpr)
                    Analyze(nextExpr);
            }

            var replacements = new Dictionary<Expression, Variable>();
            var blockAssignments = new List<Arrow>();
            var audioAssignments = new List<Arrow>();
            int tmpIndex = 0;

            Expression Rewrite(Expression expr)
            {
                if (expr is Constant or Variable)
                    return expr;

                if (replacements.TryGetValue(expr, out var existingVar))
                    return existingVar;

                // Rewrite children first (bottom-up)
                Expression rebuilt = expr switch
                {
                    Sum s => Sum.New(s.Terms.Select(Rewrite)),
                    Product p => Product.New(p.Terms.Select(Rewrite)),
                    Power pow => Power.New(Rewrite(pow.Left), Rewrite(pow.Right)),
                    Call call => Call.New(call.Target, call.Arguments.Select(Rewrite)),
                    _ => expr
                };

                bool audio = isAudio.GetValueOrDefault(expr, true);
                int refs = refCounts.GetValueOrDefault(expr, 1);

                if (!audio || refs > 1)
                {
                    var tmpVar = Variable.New($"tmp{tmpIndex++}");
                    replacements[expr] = tmpVar;

                    var arrow = Arrow.New(tmpVar, rebuilt);
                    if (audio) audioAssignments.Add(arrow);
                    else blockAssignments.Add(arrow);

                    return tmpVar;
                }

                return rebuilt;
            }

            var finalOut = Rewrite(outputExpr);

            // State updates happen all at once at the end of the sample: every next value must be computed
            // from this sample's (old) state before any state is assigned. Generators emit the updates one
            // after another, so any next value that could read a state goes into a temporary first. The
            // temporaries are computed after every other audio-rate assignment, and before the updates.
            var stateVars = new HashSet<Variable>(graph.States.Select(s => s.Var));
            var stateUpdates = new List<Arrow>();

            foreach (var s in graph.States)
            {
                if (s.NextExpr is not { } nextExpr)
                    continue;

                Expression next = Rewrite(nextExpr);

                bool safeToAssignDirectly = next is Constant || (next is Variable v && !stateVars.Contains(v));

                if (!safeToAssignDirectly)
                {
                    var tmpVar = Variable.New($"tmp{tmpIndex++}");
                    audioAssignments.Add(Arrow.New(tmpVar, next));

                    next = tmpVar;
                }

                stateUpdates.Add(Arrow.New(s.Var, next));
            }

            return new LoweredDspProgram(blockAssignments, audioAssignments, stateUpdates, finalOut);
        }
    }
}
