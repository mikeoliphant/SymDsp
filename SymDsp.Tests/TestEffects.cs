using SymDsp.StdLib;

namespace SymDsp.Tests;

// Small effects that wrap single StdLib blocks, so each block can be tested on its own.

public class PassthroughEffect : DspEffect
{
    public override Signal Build(Signal input) => input;
}

public class GainEffect : DspEffect
{
    public override Signal Build(Signal input) => input * Param("gain", 1.0, 0.0, 2.0);
}

public class PrevPrevEffect : DspEffect
{
    public override Signal Build(Signal input) => input.Prev().Prev();
}

public class OnePoleLowpassEffect : DspEffect
{
    public override Signal Build(Signal input) => input.OnePoleLowpass(Param("cutoff", 1000.0, 20.0, 20000.0));
}

public class SaturatingOnePoleEffect : DspEffect
{
    public override Signal Build(Signal input) =>
        input.SaturatingOnePole(Param("cutoff", 1000.0, 20.0, 20000.0), Param("drive", 1.0, 0.1, 10.0));
}

public class ButterworthLP2Effect : DspEffect
{
    public override Signal Build(Signal input) => input.ButterworthLP2(Param("cutoff", 1000.0, 20.0, 20000.0));
}

public class ButterworthHP2Effect : DspEffect
{
    public override Signal Build(Signal input) => input.ButterworthHP2(Param("cutoff", 1000.0, 20.0, 20000.0));
}

public class AllpassLR4Effect : DspEffect
{
    public override Signal Build(Signal input) => input.AllpassLR4(Param("cutoff", 1000.0, 20.0, 20000.0));
}

public class Crossover2SumEffect : DspEffect
{
    public override Signal Build(Signal input)
    {
        var (low, high) = input.Crossover2LR4(Param("cutoff", 1000.0, 20.0, 20000.0));

        return low + high;
    }
}

public class Crossover4SumEffect : DspEffect
{
    public override Signal Build(Signal input)
    {
        var bands = input.Crossover4LR4(
            Param("f1", 200.0, 20.0, 20000.0),
            Param("f2", 1500.0, 20.0, 20000.0),
            Param("f3", 6000.0, 20.0, 20000.0));

        return bands.Aggregate((a, b) => a + b);
    }
}

public class AmpFollowerEffect : DspEffect
{
    public override Signal Build(Signal input) =>
        input.AmpFollowerAR(Param("attack", 0.005, 0.0001, 1.0), Param("release", 0.08, 0.001, 2.0));
}

public class SimpleGateEffect : DspEffect
{
    public override Signal Build(Signal input) =>
        input.SimpleGate(
            Param("threshold", -40.0, -90.0, 0.0),
            Param("attack", 0.005, 0.0001, 1.0),
            Param("release", 0.08, 0.001, 2.0),
            Param("softness", 6.0, 0.1, 24.0),
            Param("strength", 24.0, 0.0, 60.0));
}

public class GateMonoEffect : DspEffect
{
    public override Signal Build(Signal input) =>
        input.GateMono(
            Param("threshold", -40.0, -90.0, 0.0),
            Param("attack", 0.001, 0.0001, 1.0),
            Param("hold", 0.01, 0.0, 1.0),
            Param("release", 0.05, 0.001, 2.0));
}
