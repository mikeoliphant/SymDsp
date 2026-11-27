namespace SymDsp.Tests;

/// <summary>
/// Runs an effect case over an input signal in blocks, the way a host would.
/// New backends (e.g. Roslyn) get a subclass here, and every test picks them up.
/// </summary>
public abstract class DspBackend
{
    public abstract string Name { get; }

    public abstract float[] Run(
        EffectCase effectCase,
        float[] input,
        int blockSize,
        DspPrecision precision = DspPrecision.Double);

    public override string ToString() => Name;

    public static readonly DspBackend Jit = new JitBackend();
    public static readonly DspBackend Cpp = new CppBackend();

    /// <summary>Backends usable on this machine. C++ is left out when no compiler is found.</summary>
    public static IEnumerable<DspBackend> Available()
    {
        yield return Jit;

        if (CppToolchain.Instance is not null)
            yield return Cpp;
    }

    public static DspBackend Get(string name) => Available().Single(b => b.Name == name);

    public static IEnumerable<object[]> AvailableNames() => Available().Select(b => new object[] { b.Name });
}

public class JitBackend : DspBackend
{
    public override string Name => "jit";

    public override float[] Run(EffectCase effectCase, float[] input, int blockSize, DspPrecision precision)
    {
        var jit = effectCase.CompileJit(precision);
        jit.Prepare(TestSignals.SampleRate);

        foreach (var (name, value) in effectCase.Parameters)
            jit.SetParameter(name, value);

        var output = new float[input.Length];
        var inBlock = new float[blockSize];
        var outBlock = new float[blockSize];

        for (int start = 0; start < input.Length; start += blockSize)
        {
            int count = Math.Min(blockSize, input.Length - start);

            Array.Copy(input, start, inBlock, 0, count);
            jit.Process(inBlock, outBlock, count);
            Array.Copy(outBlock, 0, output, start, count);
        }

        return output;
    }
}

public class CppBackend : DspBackend
{
    public override string Name => "cpp";

    public override float[] Run(EffectCase effectCase, float[] input, int blockSize, DspPrecision precision)
    {
        var toolchain = CppToolchain.Instance
            ?? throw new InvalidOperationException("No C++ toolchain available.");

        string exePath = toolchain.GetDriver(effectCase, precision);

        var order = effectCase.ParameterOrder();
        var parameterArgs = effectCase.Parameters.Select(p =>
        {
            int index = IndexOf(order, p.Name, effectCase.Name);
            return FormattableString.Invariant($"{index}={p.Value:R}");
        });

        return toolchain.RunDriver(exePath, input, blockSize, TestSignals.SampleRate, parameterArgs);
    }

    private static int IndexOf(IReadOnlyList<string> order, string name, string caseName)
    {
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i] == name)
                return i;
        }

        throw new InvalidOperationException($"Case '{caseName}' sets unknown parameter '{name}'.");
    }
}
