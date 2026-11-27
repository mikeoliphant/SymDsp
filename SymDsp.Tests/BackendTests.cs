namespace SymDsp.Tests;

public class CrossBackendTests
{
    private const int BlockSize = 64;

    // Both backends compute in double; differences come from libm vs. .NET math in the last bits.
    private const double Tolerance = 1e-5;

    [CppTheory]
    [MemberData(nameof(EffectCases.AllData), MemberType = typeof(EffectCases))]
    public void CppMatchesJit(string caseName, string signalName)
    {
        var effectCase = EffectCases.Get(caseName);
        var signal = TestSignals.Get(signalName);

        var jit = DspBackend.Jit.Run(effectCase, signal.Samples, BlockSize);
        var cpp = DspBackend.Cpp.Run(effectCase, signal.Samples, BlockSize);

        SignalAssert.Close(jit, cpp, Tolerance, $"{caseName}/{signalName}: cpp vs jit");
    }

    [CppFact]
    public void CppToolchainCompilesGeneratedCode()
    {
        var effectCase = EffectCases.Get("Passthrough");
        var input = TestSignals.Noise.Samples;

        var output = DspBackend.Cpp.Run(effectCase, input, BlockSize);

        Assert.Equal(input, output);
    }
}

/// <summary>
/// State must carry across Process calls: any block size has to give the same output as one big block.
/// </summary>
public class BlockSizeTests
{
    public static IEnumerable<object[]> Data() =>
        from backend in DspBackend.Available()
        from effectCase in EffectCases.All
        select new object[] { backend.Name, effectCase.Name };

    [Theory]
    [MemberData(nameof(Data))]
    public void OutputDoesNotDependOnBlockSize(string backendName, string caseName)
    {
        var backend = DspBackend.Get(backendName);
        var effectCase = EffectCases.Get(caseName);
        var input = TestSignals.Noise.Samples;

        var whole = backend.Run(effectCase, input, input.Length);

        foreach (int blockSize in new[] { 1, 7, 64 })
        {
            var blocked = backend.Run(effectCase, input, blockSize);

            SignalAssert.Close(whole, blocked, 0.0, $"{caseName} on {backendName}, block size {blockSize}");
        }
    }
}
