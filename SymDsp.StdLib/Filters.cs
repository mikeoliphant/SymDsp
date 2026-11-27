namespace SymDsp.StdLib;

public static class Filters
{
    // Q of a 2nd-order Butterworth section (and of the allpass an LR4 crossover sums to).
    private static readonly double ButterworthQ = 1.0 / Math.Sqrt(2.0);

    public static Signal OnePoleLowpass(this Signal input, Signal cutoffHz)
    {
        Signal g = (Math.PI * cutoffHz) / DspGraph.SampleRate;
        Signal alpha = g / (1.0 + g);
        return input.Feedback((x, yPrev) => yPrev + alpha * (x - yPrev));
    }

    public static Signal SaturatingOnePole(this Signal input, Signal cutoffHz, Signal drive)
    {
        Signal g = (Math.PI * cutoffHz) / DspGraph.SampleRate;
        Signal alpha = g / (1.0 + g);
        Signal saturated = DspMath.Tanh(input * drive) / drive;
        return saturated.Feedback((x, yPrev) => yPrev + alpha * (x - yPrev));
    }

    /// <summary>
    /// Normalized Transposed Direct Form II Biquad (a0 already divided out).
    /// </summary>
    public static Signal Biquad(this Signal x, Signal b0, Signal b1, Signal b2, Signal a1, Signal a2)
    {
        var s1 = DspGraph.Current.CreateState("bq1", 0.0);
        var s2 = DspGraph.Current.CreateState("bq2", 0.0);

        Signal y = (b0 * x) + s1.Read();
        s1.Write((b1 * x) - (a1 * y) + s2.Read());
        s2.Write((b2 * x) - (a2 * y));

        return y;
    }

    public static Signal ButterworthLP2(this Signal input, Signal cutoffHz)
    {
        Signal w0 = (2.0 * Math.PI * cutoffHz) / DspGraph.SampleRate;
        Signal cosW0 = DspMath.Cos(w0);
        Signal alpha = DspMath.Sin(w0) / (2.0 * ButterworthQ);
        Signal invA0 = 1.0 / (1.0 + alpha);

        Signal b1 = (1.0 - cosW0) * invA0;
        Signal b0 = b1 * 0.5;
        Signal a1 = (-2.0 * cosW0) * invA0;
        Signal a2 = (1.0 - alpha) * invA0;

        return input.Biquad(b0, b1, b0, a1, a2);
    }

    public static Signal ButterworthHP2(this Signal input, Signal cutoffHz)
    {
        Signal w0 = (2.0 * Math.PI * cutoffHz) / DspGraph.SampleRate;
        Signal cosW0 = DspMath.Cos(w0);
        Signal alpha = DspMath.Sin(w0) / (2.0 * ButterworthQ);
        Signal invA0 = 1.0 / (1.0 + alpha);

        Signal b0 = (1.0 + cosW0) * 0.5 * invA0;
        Signal b1 = -(1.0 + cosW0) * invA0;
        Signal a1 = (-2.0 * cosW0) * invA0;
        Signal a2 = (1.0 - alpha) * invA0;

        return input.Biquad(b0, b1, b0, a1, a2);
    }

    /// <summary>
    /// 2nd-order Linkwitz-Riley (LR2) allpass equalizer matching the phase shift of an LR4 split at cutoffHz.
    /// </summary>
    public static Signal AllpassLR4(this Signal input, Signal cutoffHz)
    {
        Signal w0 = (2.0 * Math.PI * cutoffHz) / DspGraph.SampleRate;
        Signal cosW0 = DspMath.Cos(w0);
        Signal alpha = DspMath.Sin(w0) / (2.0 * ButterworthQ);
        Signal invA0 = 1.0 / (1.0 + alpha);

        Signal b0 = (1.0 - alpha) * invA0;
        Signal b1 = (-2.0 * cosW0) * invA0;

        return input.Biquad(b0, b1, 1.0, b1, b0);
    }

    /// <summary>
    /// 4th-order Linkwitz-Riley (LR4 = 24 dB/oct) 2-way crossover.
    /// </summary>
    public static (Signal Low, Signal High) Crossover2LR4(this Signal input, Signal cutoffHz)
    {
        Signal low = input.ButterworthLP2(cutoffHz).ButterworthLP2(cutoffHz);
        Signal high = input.ButterworthHP2(cutoffHz).ButterworthHP2(cutoffHz);
        return (low, high);
    }

    /// <summary>
    /// Phase-coherent 4-band Linkwitz-Riley 4th-order crossover (matching Faust's fi.crossover4LR4).
    /// </summary>
    public static Signal[] Crossover4LR4(this Signal input, Signal f1, Signal f2, Signal f3)
    {
        // First split at f2 with phase alignment for f1 and f3
        var (lowMid, midHigh) = input.Crossover2LR4(f2);
        var (band0, band1) = lowMid.AllpassLR4(f3).Crossover2LR4(f1);
        var (band2, band3) = midHigh.AllpassLR4(f1).Crossover2LR4(f3);

        return new Signal[] { band0, band1, band2, band3 };
    }
}
