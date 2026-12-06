namespace SymDsp
{
    public abstract class DspEffect
    {
        protected Signal SampleRate => DspGraph.SampleRate;

        protected Signal Param(
            string name,
            double defaultValue = 0.0,
            double min = 0.0,
            double max = 1.0,
            ParamOptions? options = null) =>
            DspGraph.Current.AddParameter(name, defaultValue, min, max, options);

        public abstract Signal Build(Signal input);
    }

    public static class DspCompiler
    {
        /// <summary>Runs the effect's Build and returns its graph, ready to compile with any backend.</summary>
        public static DspGraph Build<TEffect>() where TEffect : DspEffect, new()
        {
            var effect = new TEffect();
            var graph = new DspGraph { Info = EffectInfo.FromType(typeof(TEffect)) };

            using (graph.EnterScope())
            {
                graph.Output = effect.Build(DspGraph.Input).Node;
            }

            return graph;
        }

        public static string CompileCpp(DspGraph graph, string className, DspPrecision precision = DspPrecision.Double)
        {
            var program = DspLowering.Lower(graph, precision, reservedNames: [className]);

            return CppBackend.Emit(program, className, graph.Info);
        }

        public static string CompileCpp<TEffect>(string? className = null, DspPrecision precision = DspPrecision.Double)
            where TEffect : DspEffect, new() =>
            CompileCpp(Build<TEffect>(), className ?? typeof(TEffect).Name, precision);

        /// <summary>The file name generated C++ headers include for the descriptor types.</summary>
        public const string CppSupportHeaderName = CppBackend.SupportHeaderName;

        /// <summary>The support header's contents: the descriptor types. Put it next to the generated headers.</summary>
        public static string CppSupportHeader() => CppBackend.SupportHeader();

        /// <summary>Writes the effect's header, and the support header next to it.</summary>
        public static void EmitCppFile<TEffect>(
            string outputPath,
            string? className = null,
            DspPrecision precision = DspPrecision.Double)
            where TEffect : DspEffect, new()
        {
            string cppCode = CompileCpp<TEffect>(className, precision);

            File.WriteAllText(outputPath, cppCode);

            string supportPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath))!, CppSupportHeaderName);

            File.WriteAllText(supportPath, CppSupportHeader());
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
