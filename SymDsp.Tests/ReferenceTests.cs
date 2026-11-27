namespace SymDsp.Tests;

/// <summary>
/// Checks backends against independent, hand-written implementations of the same math. Unlike goldens,
/// these catch behavior that was wrong from the start.
/// </summary>
public class ReferenceTests
{
    private const int BlockSize = 64;
    private const double Tolerance = 1e-6;

    private static double Param(EffectCase effectCase, string name) =>
        effectCase.Parameters.Single(p => p.Name == name).Value;

    private static float[] RunCase(string backendName, string caseName, float[] input) =>
        DspBackend.Get(backendName).Run(EffectCases.Get(caseName), input, BlockSize);

    [Theory]
    [MemberData(nameof(DspBackend.AvailableNames), MemberType = typeof(DspBackend))]
    public void Passthrough(string backend)
    {
        var input = TestSignals.Noise.Samples;

        SignalAssert.Close(input, RunCase(backend, "Passthrough", input), 0.0, "Passthrough");
    }

    [Theory]
    [MemberData(nameof(DspBackend.AvailableNames), MemberType = typeof(DspBackend))]
    public void Gain(string backend)
    {
        var input = TestSignals.Noise.Samples;
        double gain = Param(EffectCases.Get("Gain"), "gain");

        var expected = input.Select(x => (float)(x * gain)).ToArray();

        SignalAssert.Close(expected, RunCase(backend, "Gain", input), 0.0, "Gain");
    }

    [Theory(Skip = "Known bug: state updates run in sequence, so Prev().Prev() delays by one sample. " +
                   "Fixed by the commit step (design note, migration step 4).")]
    [MemberData(nameof(DspBackend.AvailableNames), MemberType = typeof(DspBackend))]
    public void PrevPrevDelaysByTwoSamples(string backend)
    {
        var input = TestSignals.Noise.Samples;

        var expected = new float[input.Length];
        Array.Copy(input, 0, expected, 2, input.Length - 2);

        SignalAssert.Close(expected, RunCase(backend, "PrevPrev", input), 0.0, "PrevPrev");
    }

    [Theory]
    [MemberData(nameof(DspBackend.AvailableNames), MemberType = typeof(DspBackend))]
    public void OnePoleLowpass(string backend)
    {
        var input = TestSignals.Noise.Samples;
        double cutoff = Param(EffectCases.Get("OnePoleLowpass"), "cutoff");

        double g = Math.PI * cutoff / TestSignals.SampleRate;
        double alpha = g / (1.0 + g);
        double y = 0.0;

        var expected = new float[input.Length];

        for (int i = 0; i < input.Length; i++)
        {
            y += alpha * (input[i] - y);
            expected[i] = (float)y;
        }

        SignalAssert.Close(expected, RunCase(backend, "OnePoleLowpass", input), Tolerance, "OnePoleLowpass");
    }

    [Theory]
    [MemberData(nameof(DspBackend.AvailableNames), MemberType = typeof(DspBackend))]
    public void ButterworthLP2(string backend)
    {
        var input = TestSignals.Noise.Samples;
        double cutoff = Param(EffectCases.Get("ButterworthLP2"), "cutoff");

        // RBJ cookbook lowpass with Q = 1/sqrt(2), transposed direct form II.
        double w0 = 2.0 * Math.PI * cutoff / TestSignals.SampleRate;
        double cosW0 = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * Math.Sqrt(0.5));
        double a0 = 1.0 + alpha;

        double b1 = (1.0 - cosW0) / a0;
        double b0 = b1 * 0.5;
        double b2 = b0;
        double a1 = -2.0 * cosW0 / a0;
        double a2 = (1.0 - alpha) / a0;

        double s1 = 0.0;
        double s2 = 0.0;

        var expected = new float[input.Length];

        for (int i = 0; i < input.Length; i++)
        {
            double x = input[i];
            double y = (b0 * x) + s1;

            s1 = (b1 * x) - (a1 * y) + s2;
            s2 = (b2 * x) - (a2 * y);

            expected[i] = (float)y;
        }

        SignalAssert.Close(expected, RunCase(backend, "ButterworthLP2", input), Tolerance, "ButterworthLP2");
    }

    /// <summary>
    /// An LR4 crossover's bands sum to a 2nd-order allpass with the same cutoff, which is exactly what
    /// AllpassLR4 is for (phase-aligning the other bands in Crossover4LR4).
    /// </summary>
    [Theory]
    [MemberData(nameof(DspBackend.AvailableNames), MemberType = typeof(DspBackend))]
    public void Crossover2SumEqualsAllpassLR4(string backend)
    {
        var input = TestSignals.Noise.Samples;

        Assert.Equal(
            Param(EffectCases.Get("Crossover2Sum"), "cutoff"),
            Param(EffectCases.Get("AllpassLR4"), "cutoff"));

        var crossoverSum = RunCase(backend, "Crossover2Sum", input);
        var allpass = RunCase(backend, "AllpassLR4", input);

        SignalAssert.Close(allpass, crossoverSum, 1e-5, "Crossover2Sum vs AllpassLR4");
    }

    /// <summary>
    /// The summed bands of an LR4 crossover form an allpass, so the impulse response has unit energy.
    /// </summary>
    [Theory]
    [MemberData(nameof(CrossoverData))]
    public void CrossoverSumIsAllpass(string backend, string caseName)
    {
        // Long enough for the lowest band (200 Hz) to decay completely.
        var input = new float[16384];
        input[0] = 1.0f;

        var output = RunCase(backend, caseName, input);
        double energy = output.Sum(s => (double)s * s);

        Assert.InRange(energy, 1.0 - 1e-4, 1.0 + 1e-4);
    }

    public static IEnumerable<object[]> CrossoverData() =>
        from backend in DspBackend.Available()
        from caseName in new[] { "Crossover2Sum", "AllpassLR4" }
        select new object[] { backend.Name, caseName };

    [Theory(Skip = "Known bug: state updates run in sequence, so chained biquads read state that was already " +
                   "updated this sample (energy 2.495 instead of 1). Fixed by the commit step (migration step 4).")]
    [MemberData(nameof(DspBackend.AvailableNames), MemberType = typeof(DspBackend))]
    public void Crossover4SumIsAllpass(string backend) => CrossoverSumIsAllpass(backend, "Crossover4Sum");

    [Theory]
    [MemberData(nameof(DspBackend.AvailableNames), MemberType = typeof(DspBackend))]
    public void AmpFollower(string backend)
    {
        var input = TestSignals.Burst.Samples;
        var effectCase = EffectCases.Get("AmpFollower");

        // AmpFollower sets no parameters, so these are the defaults from AmpFollowerEffect.
        Assert.Empty(effectCase.Parameters);

        double attCoeff = Math.Exp(-1.0 / (0.005 * TestSignals.SampleRate));
        double relCoeff = Math.Exp(-1.0 / (0.08 * TestSignals.SampleRate));
        double env = 0.0;

        var expected = new float[input.Length];

        for (int i = 0; i < input.Length; i++)
        {
            double x = Math.Abs((double)input[i]);
            double coeff = x > env ? attCoeff : relCoeff;

            env = x + (coeff * (env - x));
            expected[i] = (float)env;
        }

        SignalAssert.Close(expected, RunCase(backend, "AmpFollower", input), Tolerance, "AmpFollower");
    }
}
