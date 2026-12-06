namespace SymDsp.StdLib;

public static class Reverbs
{
    // Freeverb is by Jezar at Dreampoint (2000), released into the public domain; these are its tunings, in
    // samples at 44.1 kHz.
    private const double TuningSampleRate = 44100.0;

    private static readonly int[] FreeverbCombTunings = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617];
    private static readonly int[] FreeverbAllpassTunings = [556, 441, 341, 225];

    /// <summary>
    /// Freeverb's lowpass-feedback comb filter: the output is the line's value from `samples` ago, and the line
    /// is written with the input plus feedback × the output through a one-pole lowpass (pole damp, so 0 is no
    /// damping). The loop is exactly `samples` long, read with AllpassDelay, so the length can be fractional
    /// and glide (at least 1.5 samples). maxSeconds must cover the longest length plus a sample.
    /// </summary>
    public static Signal FreeverbComb(this Signal input, Signal samples, Signal feedback, Signal damp,
        double maxSeconds)
    {
        Signal output = default;

        input.DelayLoop((x, loop) =>
        {
            output = loop.AllpassDelay(samples, maxSeconds);

            return x + (feedback * output.Smooth(damp));
        });

        return output;
    }

    /// <summary>
    /// Freeverb's allpass: the line is written with the input plus feedback × its value from `samples` ago, and
    /// the output is that value minus the input. Like Freeverb's (and Faust's freeverb), it's a true allpass only
    /// at feedback 1/φ ≈ 0.618 (then with gain 1/feedback); at Freeverb's 0.5 its gain ripples between 0 and
    /// +4.4 dB. Kept as it is: that's Freeverb's sound. The length is read as in FreeverbComb.
    /// </summary>
    public static Signal FreeverbAllpass(this Signal input, Signal samples, Signal feedback, double maxSeconds)
    {
        Signal delayed = default;

        input.DelayLoop((x, loop) =>
        {
            delayed = loop.AllpassDelay(samples, maxSeconds);

            return x + (feedback * delayed);
        });

        return delayed - input;
    }

    /// <summary>
    /// One channel of Jezar's Freeverb, as Faust's re.mono_freeverb: eight lowpass-feedback combs in parallel,
    /// then four allpasses in series. combFeedback sets the decay (Freeverb's room size maps 0..1 to
    /// 0.7..0.98), allpassFeedback is 0.5 in Freeverb, damp is the combs' lowpass pole (Freeverb: 0..0.4).
    /// spreadSamples lengthens every line (Freeverb's right channel is 23 longer than its left). The tunings and
    /// spread are samples at 44.1 kHz, scaled to the sample rate and rounded. Freeverb scales its input by
    /// 0.015 before the combs; that's left to the caller.
    /// </summary>
    public static Signal MonoFreeverb(this Signal input, Signal combFeedback, Signal allpassFeedback, Signal damp,
        double spreadSamples = 0.0)
    {
        Signal scale = DspGraph.SampleRate * (1.0 / TuningSampleRate);

        Signal Length(int tuning) => DspMath.Floor(((tuning + spreadSamples) * scale) + 0.5);

        // A sample over the longest rounded length.
        double MaxSeconds(int tuning) => (tuning + spreadSamples + 1.0) / TuningSampleRate;

        Signal output = FreeverbCombTunings
            .Select(tuning => input.FreeverbComb(Length(tuning), combFeedback, damp, MaxSeconds(tuning)))
            .Aggregate((sum, comb) => sum + comb);

        foreach (int tuning in FreeverbAllpassTunings)
            output = output.FreeverbAllpass(Length(tuning), allpassFeedback, MaxSeconds(tuning));

        return output;
    }

    // Freeverb()'s output gain once the combs' energy is normalized (below): undoes the allpasses' energy gain on
    // white noise. A Freeverb allpass's impulse response is -1, then 1, g, g², ... every `samples`, so its
    // energy is 1 + 1/(1 - g²) = 7/3 at g = 0.5; four in series, (7/3)⁴ (measured: within 0.1 dB).
    private const double FreeverbNormalization = (3.0 / 7.0) * (3.0 / 7.0);

    // The time constant of a room scale change.
    private const double RoomGlideSeconds = 0.5;

    /// <summary>
    /// A Freeverb (eight lowpass-feedback combs into four allpasses, Jezar's tunings) controlled by what it
    /// sounds like rather than by its loop gains:
    /// - roomScale stretches every line (1 is Freeverb's tunings; maxRoomScale is the largest it can be): the
    ///   spacing and density of the reflections. A change glides (0.5 s), bending the tail's pitch while it moves.
    /// - decaySeconds is the time to fall 60 dB (RT60) at low frequencies. Each comb's feedback comes from its
    ///   own length, so all eight decay together (Freeverb's one feedback for all lets the short combs die first).
    /// - dampingHz is the cutoff of the combs' lowpass: higher frequencies decay faster than decaySeconds.
    /// The output is scaled so that, fully wet, white noise comes out at about its own level whatever the room,
    /// decay and damping. The controls are smoothed inside: pass them unsmoothed.
    /// </summary>
    public static Signal Freeverb(this Signal input, Signal roomScale, Signal decaySeconds, Signal dampingHz,
        double maxRoomScale)
    {
        Signal samplesPerTuning = roomScale * (DspGraph.SampleRate * (1.0 / TuningSampleRate));
        Signal smoothedSamplesPerTuning = samplesPerTuning.GlideFromFirst(RoomGlideSeconds);

        // ln of the gain per sample that falls 60 dB in decaySeconds.
        Signal logGainPerSample = (-3.0 * Math.Log(10.0)) / (decaySeconds * DspGraph.SampleRate);

        Signal damp = DspMath.Exp(dampingHz * (-2.0 * Math.PI / DspGraph.SampleRate));
        Signal smoothedDamp = damp.SmoothControlFromFirst();

        Signal oneMinusDampSquared = (1.0 - damp) * (1.0 - damp);
        Signal onePlusDampSquared = (1.0 + damp) * (1.0 + damp);

        // The longest length plus the interpolator's extra sample (at 44.1 kHz; less time at higher rates).
        double MaxSeconds(int tuning) => ((tuning * maxRoomScale) + 2.0) / TuningSampleRate;

        Signal? sum = null;
        Signal? energy = null;

        foreach (int tuning in FreeverbCombTunings)
        {
            Signal feedback = DspMath.Exp((tuning * samplesPerTuning) * logGainPerSample);

            Signal comb = input.FreeverbComb(tuning * smoothedSamplesPerTuning, feedback.SmoothControlFromFirst(),
                smoothedDamp, MaxSeconds(tuning));

            // The comb's energy gain on white noise. For a long loop it's the mean over frequency of
            // 1 / (1 - g²|LP(ω)|²), with |LP|² = (1 - p)² / (1 - 2p·cos ω + p²) the damping lowpass's; the
            // integral has a closed form, 1 + c / √((a - b)(a + b)) with c = g²(1 - p)², a = 1 + p² - c, b = 2p,
            // that is 1 + c / √(((1 - p)² - c)((1 + p)² - c)). Without damping (p = 0) it's 1 / (1 - g²).
            Signal c = (feedback * feedback) * oneMinusDampSquared;
            Signal combEnergy = 1.0 + (c / DspMath.Sqrt((oneMinusDampSquared - c) * (onePlusDampSquared - c)));

            sum = sum is Signal s ? s + comb : comb;
            energy = energy is Signal e ? e + combEnergy : combEnergy;
        }

        Signal output = sum!.Value;

        foreach (int tuning in FreeverbAllpassTunings)
            output = output.FreeverbAllpass(tuning * smoothedSamplesPerTuning, 0.5, MaxSeconds(tuning));

        Signal gain = (FreeverbNormalization / DspMath.Sqrt(energy!.Value)).SmoothControlFromFirst();

        return output * gain;
    }
}
