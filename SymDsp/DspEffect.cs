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
        /// <summary>Runs the effect's Build and returns its graph, ready to compile with any backend.</summary>
        public static DspGraph Build<TEffect>() where TEffect : DspEffect, new()
        {
            var effect = new TEffect();
            var graph = new DspGraph();

            using (graph.EnterScope())
            {
                graph.Output = effect.Build(DspGraph.Input).Node;
            }

            return graph;
        }

        public static string CompileCpp(DspGraph graph, string className)
        {
            var (view, lowered) = Lower(graph);

            return CppEmitter.EmitClass(className, view, lowered);
        }

        public static string CompileCpp<TEffect>(string? className = null) where TEffect : DspEffect, new() =>
            CompileCpp(Build<TEffect>(), className ?? typeof(TEffect).Name);

        public static void EmitCppFile<TEffect>(string outputPath, string? className = null)
            where TEffect : DspEffect, new()
        {
            string cppCode = CompileCpp<TEffect>(className);

            File.WriteAllText(outputPath, cppCode);
        }

        public static JitDspInstance CompileJit(DspGraph graph)
        {
            var (view, lowered) = Lower(graph);

            return LinqJitRunner.Compile(view, lowered);
        }

        public static JitDspInstance CompileJit<TEffect>() where TEffect : DspEffect, new() =>
            CompileJit(Build<TEffect>());

        // TEMPORARY (migration step 2): lowering still runs on ComputerAlgebra. Replaced in step 3.
        private static (CaGraphView View, LoweredDspProgram Program) Lower(DspGraph graph)
        {
            var view = IrToCa.Convert(graph);

            return (view, DspOptimizer.Lower(view));
        }
    }

}
