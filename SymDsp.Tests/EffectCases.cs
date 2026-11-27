using SymDsp.Examples;

namespace SymDsp.Tests;

/// <summary>
/// One effect plus the parameter values it's tested with. All compilation goes through the public
/// DspCompiler API, so when the pipeline changes only this class needs to follow it.
/// </summary>
public class EffectCase
{
    private readonly Func<JitDspInstance> _compileJit;
    private readonly Func<string, string> _compileCpp;
    private readonly Func<IReadOnlyList<string>> _parameterOrder;

    private EffectCase(
        string name,
        IReadOnlyList<(string Name, double Value)> parameters,
        IReadOnlyList<TestSignal> signals,
        bool hasGolden,
        Func<JitDspInstance> compileJit,
        Func<string, string> compileCpp,
        Func<IReadOnlyList<string>> parameterOrder)
    {
        Name = name;
        Parameters = parameters;
        Signals = signals;
        HasGolden = hasGolden;

        _compileJit = compileJit;
        _compileCpp = compileCpp;
        _parameterOrder = parameterOrder;
    }

    public string Name { get; }

    /// <summary>Parameter values set before processing. Parameters not listed keep their defaults.</summary>
    public IReadOnlyList<(string Name, double Value)> Parameters { get; }

    public IReadOnlyList<TestSignal> Signals { get; }

    /// <summary>False for cases whose current output is known to be wrong, so it isn't frozen as a golden.</summary>
    public bool HasGolden { get; }

    public JitDspInstance CompileJit() => _compileJit();

    public string CompileCpp(string className) => _compileCpp(className);

    /// <summary>Parameter names in the index order used by the generated C++ SetParameter(int, double).</summary>
    public IReadOnlyList<string> ParameterOrder() => _parameterOrder();

    public override string ToString() => Name;

    public static EffectCase Create<TEffect>(
        string name,
        (string Name, double Value)[]? parameters = null,
        IReadOnlyList<TestSignal>? signals = null,
        bool hasGolden = true)
        where TEffect : DspEffect, new()
    {
        return new EffectCase(
            name,
            parameters ?? [],
            signals ?? [TestSignals.Impulse, TestSignals.Step, TestSignals.Noise],
            hasGolden,
            () => DspCompiler.CompileJit<TEffect>(),
            className => DspCompiler.CompileCpp<TEffect>(className),
            () => DspCompiler.BuildAndLower<TEffect>().Graph.Parameters.Select(p => p.Name).ToList());
    }
}

public static class EffectCases
{
    public static readonly IReadOnlyList<EffectCase> All =
    [
        EffectCase.Create<PassthroughEffect>("Passthrough"),
        EffectCase.Create<GainEffect>("Gain", [("gain", 0.5)]),

        // Known bug: acts as a one-sample delay (state-update ordering). See ReferenceTests.
        EffectCase.Create<PrevPrevEffect>("PrevPrev", hasGolden: false),

        EffectCase.Create<OnePoleLowpassEffect>("OnePoleLowpass", [("cutoff", 2500.0)]),
        EffectCase.Create<SaturatingOnePoleEffect>("SaturatingOnePole", [("cutoff", 2500.0), ("drive", 3.0)]),
        EffectCase.Create<ButterworthLP2Effect>("ButterworthLP2", [("cutoff", 2500.0)]),
        EffectCase.Create<ButterworthHP2Effect>("ButterworthHP2", [("cutoff", 2500.0)]),
        EffectCase.Create<AllpassLR4Effect>("AllpassLR4", [("cutoff", 2500.0)]),
        EffectCase.Create<Crossover2SumEffect>("Crossover2Sum", [("cutoff", 2500.0)]),
        // Crossover4Sum and MultibandNoiseGate goldens include the state-update ordering bug; the
        // commit-step fix (migration step 4) changes them intentionally.
        EffectCase.Create<Crossover4SumEffect>("Crossover4Sum"),

        EffectCase.Create<AmpFollowerEffect>("AmpFollower", signals: TestSignals.All),
        EffectCase.Create<SimpleGateEffect>("SimpleGate", [("threshold", -30.0)], TestSignals.All),
        EffectCase.Create<GateMonoEffect>("GateMono", [("threshold", -30.0)], TestSignals.All),

        EffectCase.Create<MultibandNoiseGate>("MultibandNoiseGate", [("threshold", -30.0)], TestSignals.All),
        EffectCase.Create<ModulatedSaturatingFilter>("ModulatedSaturatingFilter", [("lfoRate", 5.0)]),
    ];

    public static EffectCase Get(string name) => All.Single(c => c.Name == name);

    /// <summary>(case, signal) pairs that have golden outputs.</summary>
    public static IEnumerable<object[]> GoldenData() =>
        All.Where(c => c.HasGolden).SelectMany(c => c.Signals.Select(s => new object[] { c.Name, s.Name }));

    /// <summary>Every (case, signal) pair.</summary>
    public static IEnumerable<object[]> AllData() =>
        All.SelectMany(c => c.Signals.Select(s => new object[] { c.Name, s.Name }));

    public static IEnumerable<object[]> CaseNames() => All.Select(c => new object[] { c.Name });
}
