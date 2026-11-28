namespace SymDsp.StdLib;

public static class Delays
{
    /// <summary>
    /// Delay by a fractional number of samples, interpolating linearly between the two nearest samples.
    /// Both taps are clamped to maxSeconds, so within a sample of the maximum the delay stops at it.
    /// </summary>
    public static Signal LinearDelay(this Signal x, Signal samples, double maxSeconds)
    {
        Signal whole = DspMath.Floor(samples);
        Signal fraction = samples - whole;

        Signal earlier = x.Delay(whole, maxSeconds);
        Signal later = x.Delay(whole + 1.0, maxSeconds);

        return earlier + ((later - earlier) * fraction);
    }
}
