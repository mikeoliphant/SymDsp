using ComputerAlgebra;

namespace SymDsp;

public static class FilterBlocks
{
    public static Signal SaturatingOnePole(this Signal input, Signal cutoffHz, Signal drive)
    {
        Signal g = (Math.PI * cutoffHz) / DspGraph.SampleRate;
        Signal alpha = g / (1.0 + g);
        Signal saturated = DspMath.Tanh(input * drive) / drive;

        return saturated.Feedback((x, yPrev) => yPrev + alpha * (x - yPrev));
    }
}

internal class Program
{
    private static void Main()
    {
        var graph = new DspGraph();

        using (graph.EnterScope())
        {
            var baseCutoff = graph.AddParameter("cutoffHz", defaultValue: 1200.0, min: 20.0, max: 18000.0);
            var drive = graph.AddParameter("drive", defaultValue: 2.5, min: 0.1, max: 10.0);
            var lfoRateHz = graph.AddParameter("lfoRate", defaultValue: 1.5, min: 0.05, max: 20.0);
            var lfoDepthHz = graph.AddParameter("lfoDepth", defaultValue: 400.0, min: 0.0, max: 5000.0);
            var mix = graph.AddParameter("mix", defaultValue: 1.0, min: 0.0, max: 1.0);

            Signal phase = lfoRateHz.Feedback((rate, prevPhase) => prevPhase + (rate / DspGraph.SampleRate));
            Signal modCutoff = baseCutoff + DspMath.Sin(2.0 * Math.PI * phase) * lfoDepthHz;

            Signal wet = DspGraph.Input
                .SaturatingOnePole(modCutoff, drive)
                .SaturatingOnePole(modCutoff, drive);

            Signal output = (DspGraph.Input * (1.0 - mix)) + (wet * mix);

            var lowered = DspOptimizer.Lower(graph, output.Expr, new[] { graph.InputVar });

            string cppCode = CppEmitter.EmitClass("ModulatedSaturatingFilter", graph, lowered);
            File.WriteAllText("ModulatedSaturatingFilter.hpp", cppCode);
            Console.WriteLine(cppCode);
        }
    }
}

