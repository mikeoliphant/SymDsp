namespace SymDsp.StdLib;

public static class Dynamics
{
    /// <summary>
    /// Soft-knee downward gate matching Faust's simple_gate.
    /// </summary>
    public static Signal SimpleGate(
        this Signal input,
        Signal thresholdDb,
        Signal attackSec,
        Signal releaseSec,
        Signal softnessDb,
        Signal strengthDb)
    {
        Signal inDb = input.AmpFollowerAR(attackSec, releaseSec).LinearToDb();
        Signal diff = inDb - thresholdDb;

        // Guard against softnessDb == 0 with a tiny floor (1e-6)
        Signal safeSoft = DspMath.Max(softnessDb, 1e-6);
        Signal clampedRatio = DspMath.Max(DspMath.Min(diff, safeSoft), 0.0) / safeSoft;
        Signal gateGain = ((1.0 - clampedRatio) * -strengthDb).DbToLinear();

        return input * gateGain;
    }

    /// <summary>
    /// Hard-knee gate with hold time matching Faust's gate_mono / gate_gain_mono.
    /// </summary>
    public static Signal GateMono(
        this Signal input,
        Signal thresholdDb,
        Signal attackSec,
        Signal holdSec,
        Signal releaseSec)
    {
        Signal minRate = DspMath.Min(attackSec, releaseSec);
        Signal inLevel = input.AmpFollowerAR(minRate, minRate);
        Signal rawGateSig = inLevel > thresholdDb.DbToLinear();

        // Reset hold counter when raw gate drops from 1.0 to 0.0
        Signal holdReset = rawGateSig < rawGateSig.Prev();
        Signal holdSamples = DspMath.Floor(holdSec * DspGraph.SampleRate);

        Signal holdCounter = holdReset.Feedback((reset, prevCount) =>
            DspMath.Max(reset * holdSamples, prevCount - 1.0));

        Signal holdSig = holdCounter > 0.0;
        Signal extendedGate = DspMath.Max(rawGateSig, holdSig);
        Signal smoothedGain = extendedGate.AmpFollowerAR(attackSec, releaseSec);

        return input * smoothedGain;
    }
}
