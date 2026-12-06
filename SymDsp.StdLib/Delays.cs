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

    /// <summary>
    /// Delay by a fractional number of samples with a first-order allpass (Thiran) interpolator: unlike linear
    /// interpolation it has no high-frequency loss, so it suits taps inside feedback loops (reverbs, tuned
    /// combs), where a lowpass would compound on every pass. The delay is exact at low frequencies; it's meant
    /// for lengths that change slowly (a glide), not for fast modulation, since the interpolator has state.
    /// The fraction is kept between 0.5 and 1.5 samples, so the shortest delay is 0.5 samples (1.5 inside a
    /// DelayLoop, whose taps are at least 1). maxSeconds must cover the longest length plus a sample.
    /// </summary>
    public static Signal AllpassDelay(this Signal x, Signal samples, double maxSeconds)
    {
        Signal whole = DspMath.Floor(samples - 0.5);
        Signal fraction = samples - whole;
        Signal eta = (1.0 - fraction) / (1.0 + fraction);

        Signal earlier = x.Delay(whole, maxSeconds);
        Signal later = x.Delay(whole + 1.0, maxSeconds);

        // y = η·x(n - whole) + x(n - whole - 1) - η·y'
        return earlier.Feedback((e, yPrev) => (eta * (e - yPrev)) + later);
    }
}
