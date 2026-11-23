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

public class ModulatedSaturatingFilter : DspEffect
{
    public override Signal Build(Signal input)
    {
        var baseCutoff = Param("cutoffHz", defaultValue: 1200.0, min: 20.0, max: 18000.0);
        var drive = Param("drive", defaultValue: 2.5, min: 0.1, max: 10.0);
        var lfoRateHz = Param("lfoRate", defaultValue: 1.5, min: 0.05, max: 20.0);
        var lfoDepthHz = Param("lfoDepth", defaultValue: 400.0, min: 0.0, max: 5000.0);
        var mix = Param("mix", defaultValue: 1.0, min: 0.0, max: 1.0);

        Signal phase = lfoRateHz.Feedback((rate, prevPhase) => prevPhase + (rate / SampleRate));
        Signal modCutoff = baseCutoff + DspMath.Sin(2.0 * Math.PI * phase) * lfoDepthHz;

        Signal wet = input
            .SaturatingOnePole(modCutoff, drive)
            .SaturatingOnePole(modCutoff, drive);

        return (input * (1.0 - mix)) + (wet * mix);
    }
}

internal class Program
{
    private static void Main()
    {
        DspCompiler.EmitCppFile<ModulatedSaturatingFilter>("ModulatedSaturatingFilter.hpp");
        Console.WriteLine(File.ReadAllText("ModulatedSaturatingFilter.hpp"));


        var jit = DspCompiler.CompileJit<ModulatedSaturatingFilter>();
        jit.Prepare(48000.0);
        jit.SetParameter("cutoffHz", 1500.0);
        jit.SetParameter("drive", 2.0);

        float[] input = new float[16];
        float[] output = new float[16];
        input[0] = 1.0f; // Unit impulse

        jit.Process(input, output);

        jit.Process(input, output);
        Console.WriteLine("JIT Impulse Response: " + string.Join(", ", output.Select(x => x.ToString("F5"))));
    }
}


