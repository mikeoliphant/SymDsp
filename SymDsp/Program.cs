using ComputerAlgebra;

namespace SymDsp;

public static class FilterBlocks
{
    public static Signal SaturatingOnePole(this Signal input, DspGraph graph, Signal cutoffHz, Signal drive)
    {
        Signal g = (Math.PI * cutoffHz) / graph.SampleRate;
        Signal alpha = g / (1.0 + g);
        Signal saturated = DspMath.Tanh(input * drive) / drive;

        return saturated.Feedback(graph, (x, yPrev) => yPrev + alpha * (x - yPrev));
    }
}

internal class Program
{
    private static void Main()
    {
        var graph = new DspGraph();

        // Register dynamic parameters
        var baseCutoff = graph.AddParameter("cutoffHz", defaultValue: 1200.0, min: 20.0, max: 18000.0);
        var drive = graph.AddParameter("drive", defaultValue: 2.5, min: 0.1, max: 10.0);
        var lfoRateHz = graph.AddParameter("lfoRate", defaultValue: 1.5, min: 0.05, max: 20.0);
        var lfoDepthHz = graph.AddParameter("lfoDepth", defaultValue: 400.0, min: 0.0, max: 5000.0);
        var mix = graph.AddParameter("mix", defaultValue: 1.0, min: 0.0, max: 1.0);

        // 1. Phasor + Sine LFO modulating cutoff frequency
        // Note: Using .Prev(graph) on the phase accumulator reads the pre-increment phase (matching your original output)
        Signal phase = lfoRateHz
            .Feedback(graph, (rate, prevPhase) => prevPhase + (rate / graph.SampleRate))
            .Prev(graph);

        Signal modCutoff = baseCutoff + DspMath.Sin(2.0 * Math.PI * phase) * lfoDepthHz;

        // 2. Two cascaded saturating 1-pole stages (12 dB/oct)
        Signal wet = graph.Input
            .SaturatingOnePole(graph, modCutoff, drive)
            .SaturatingOnePole(graph, modCutoff, drive);

        // 3. Dry/wet mix
        Signal output = (graph.Input * (1.0 - mix)) + (wet * mix);

        // Optimize & emit C++
        var audioInputs = new[] { (Variable)graph.Input.Expr };
        var lowered = DspOptimizer.Lower(graph, output.Expr, audioInputs);

        string cppCode = CppEmitter.EmitClass("ModulatedSaturatingFilter", graph, lowered);
        File.WriteAllText("ModulatedSaturatingFilter.hpp", cppCode);
        Console.WriteLine(cppCode);
    }
}

