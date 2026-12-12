namespace SymDsp.Tests;

/// <summary>
/// A JIT program is compiled once and makes any number of instances: each runs as a separately compiled one would,
/// with its own state, parameter values and delay buffers.
/// </summary>
public class JitProgramTests
{
    private const int BlockSize = 64;

    [Fact]
    public void InstancesMatchSeparatelyCompiledOnes()
    {
        var input = TestSignals.Noise.Samples;

        var program = DspCompiler.CompileJitProgram<EchoEffect>();

        var shared = program.CreateInstance();
        var separate = DspCompiler.CompileJit<EchoEffect>();

        Assert.Equal(Run(separate, input), Run(shared, input));
    }

    [Fact]
    public void InstancesKeepTheirOwnState()
    {
        var noise = TestSignals.Noise.Samples;
        var impulse = TestSignals.Impulse.Samples;

        var program = DspCompiler.CompileJitProgram<EchoEffect>();

        // Blocks interleaved with another instance's on noise: its echoes and state mustn't reach this output.
        Assert.Equal(Run(DspCompiler.CompileJit<EchoEffect>(), impulse), RunInterleaved(program, impulse, noise));
    }

    [Fact]
    public void InstancesKeepTheirOwnParameters()
    {
        var program = DspCompiler.CompileJitProgram<EchoEffect>();

        var first = program.CreateInstance();
        var second = program.CreateInstance();

        first.SetParameter("feedback", 0.9);

        Assert.Equal(0.9, first.GetParameter("feedback"));
        Assert.Equal(0.5, second.GetParameter("feedback"));

        // A later instance starts from the defaults, not from an earlier one's values.
        Assert.Equal(0.5, program.CreateInstance().GetParameter("feedback"));
    }

    [Fact]
    public void InstancesKeepTheirOwnSampleRate()
    {
        var input = TestSignals.Impulse.Samples;

        var program = DspCompiler.CompileJitProgram<EchoEffect>();

        var at96 = program.CreateInstance();
        at96.Prepare(96000);

        var at48 = program.CreateInstance();

        var separate96 = DspCompiler.CompileJit<EchoEffect>();
        separate96.Prepare(96000);

        Assert.Equal(Run(separate96, input), Run(at96, input));
        Assert.Equal(Run(DspCompiler.CompileJit<EchoEffect>(), input), Run(at48, input));
    }

    [Fact]
    public void InstancesShareTheProgram()
    {
        var instance = DspCompiler.CompileJit<OutputParamEffect>();

        var other = instance.Program.CreateInstance();

        Assert.Same(instance.Program, other.Program);
        Assert.Equal(instance.OutputParameterNames, other.OutputParameterNames);
        Assert.Equal(instance.NumOutputs, other.NumOutputs);
    }

    /// <summary>The input through the instance, a block at a time.</summary>
    private static float[] Run(JitDspInstance instance, float[] input)
    {
        float[] output = new float[input.Length];
        float[] block = new float[BlockSize];
        float[] blockOut = new float[BlockSize];

        for (int start = 0; start < input.Length; start += BlockSize)
        {
            int count = Math.Min(BlockSize, input.Length - start);

            Array.Copy(input, start, block, 0, count);

            instance.Process(block, blockOut, count);

            Array.Copy(blockOut, 0, output, start, count);
        }

        return output;
    }

    /// <summary>
    /// The input through one instance of the program while another runs the other input, their blocks interleaved.
    /// </summary>
    private static float[] RunInterleaved(JitDspProgram program, float[] input, float[] otherInput)
    {
        var instance = program.CreateInstance();
        var other = program.CreateInstance();

        float[] output = new float[input.Length];
        float[] block = new float[BlockSize];
        float[] blockOut = new float[BlockSize];
        float[] otherBlock = new float[BlockSize];
        float[] otherOut = new float[BlockSize];

        for (int start = 0; start < input.Length; start += BlockSize)
        {
            int count = Math.Min(BlockSize, input.Length - start);

            Array.Copy(otherInput, start % (otherInput.Length - BlockSize), otherBlock, 0, count);

            other.Process(otherBlock, otherOut, count);

            Array.Copy(input, start, block, 0, count);

            instance.Process(block, blockOut, count);

            Array.Copy(blockOut, 0, output, start, count);
        }

        return output;
    }
}
