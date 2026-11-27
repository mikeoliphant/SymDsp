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

        public static string CompileCpp(DspGraph graph, string className, DspPrecision precision = DspPrecision.Double)
        {
            var program = DspLowering.Lower(graph, precision, reservedNames: [className]);

            return CppBackend.Emit(program, className);
        }

        public static string CompileCpp<TEffect>(string? className = null, DspPrecision precision = DspPrecision.Double)
            where TEffect : DspEffect, new() =>
            CompileCpp(Build<TEffect>(), className ?? typeof(TEffect).Name, precision);

        public static void EmitCppFile<TEffect>(
            string outputPath,
            string? className = null,
            DspPrecision precision = DspPrecision.Double)
            where TEffect : DspEffect, new()
        {
            string cppCode = CompileCpp<TEffect>(className, precision);

            File.WriteAllText(outputPath, cppCode);
        }

        public static JitDspInstance CompileJit(DspGraph graph, DspPrecision precision = DspPrecision.Double)
        {
            var program = DspLowering.Lower(graph, precision);

            return LinqBackend.Compile(program);
        }

        public static JitDspInstance CompileJit<TEffect>(DspPrecision precision = DspPrecision.Double)
            where TEffect : DspEffect, new() =>
            CompileJit(Build<TEffect>(), precision);
    }

}
