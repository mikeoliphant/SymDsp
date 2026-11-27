namespace SymDsp.Tests;

/// <summary>
/// The float precisions: each backend must stay close to the double goldens, and the backends must agree
/// with each other (MathF vs. Math, conversions, literals are where they could drift apart).
/// </summary>
public class PrecisionTests
{
    private const int BlockSize = 64;

    private const double GoldenTolerance = 1e-4;
    private const double CrossBackendTolerance = 1e-5;

    public static IEnumerable<object[]> Data() =>
        from effectCase in EffectCases.All
        from precision in new[] { DspPrecision.Float, DspPrecision.FloatSampleDoubleBlock }
        select new object[] { effectCase.Name, precision };

    [Theory]
    [MemberData(nameof(Data))]
    public void FloatPrecisionStaysCloseToDouble(string caseName, DspPrecision precision)
    {
        var effectCase = EffectCases.Get(caseName);
        var signal = TestSignals.Noise;

        var golden = GoldenStore.TryLoad(caseName, signal.Name)
            ?? throw new InvalidOperationException($"No golden for {caseName}/{signal.Name}.");

        var jit = DspBackend.Jit.Run(effectCase, signal.Samples, BlockSize, precision);

        SignalAssert.Close(golden, jit, GoldenTolerance, $"{caseName}/{precision}: jit vs double golden");

        if (CppToolchain.Instance is null)
            return;

        var cpp = DspBackend.Cpp.Run(effectCase, signal.Samples, BlockSize, precision);

        SignalAssert.Close(jit, cpp, CrossBackendTolerance, $"{caseName}/{precision}: cpp vs jit");
    }
}
