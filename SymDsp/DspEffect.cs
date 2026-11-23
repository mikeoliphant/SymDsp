namespace SymDsp
{
    public abstract class DspEffect
    {
        protected Signal SampleRate => DspGraph.SampleRate;

        protected Signal Param(string name, double defaultValue = 0.0, double min = 0.0, double max = 1.0) =>
            DspGraph.Current.AddParameter(name, defaultValue, min, max);

        public abstract Signal Build(Signal input);
    }

    public static class DspCompiler
    {
        public static (DspGraph Graph, LoweredDspProgram Program) BuildAndLower<TEffect>()
            where TEffect : DspEffect, new()
        {
            var effect = new TEffect();
            var graph = new DspGraph();

            using (graph.EnterScope())
            {
                Signal output = effect.Build(DspGraph.Input);
                var lowered = DspOptimizer.Lower(
                    graph,
                    output.Expr,
                    audioRateInputs: new[] { graph.InputVar });

                return (graph, lowered);
            }
        }

        public static string CompileCpp<TEffect>(string? className = null)
            where TEffect : DspEffect, new()
        {
            var (graph, lowered) = BuildAndLower<TEffect>();
            return CppEmitter.EmitClass(className ?? typeof(TEffect).Name, graph, lowered);
        }

        public static void EmitCppFile<TEffect>(string outputPath, string? className = null)
            where TEffect : DspEffect, new()
        {
            string cppCode = CompileCpp<TEffect>(className);
            File.WriteAllText(outputPath, cppCode);
        }

        public static JitDspInstance CompileJit<TEffect>() where TEffect : DspEffect, new()
        {
            var (graph, lowered) = BuildAndLower<TEffect>();
            return LinqJitRunner.Compile(graph, lowered);
        }
    }

}
