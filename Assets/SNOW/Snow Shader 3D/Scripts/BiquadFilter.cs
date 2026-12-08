// ============================================================
//  BiquadFilter.cs
//  Second-order IIR digital filter (Biquad / Direct Form II Transposed)
//
//  Implements Lowpass, Highpass, and Bandpass configurations
//  using the RBJ Audio Cookbook coefficient formulas.
//
//  Called ~48000 times/second on the audio thread inside
//  OnAudioFilterRead — keep this code allocation-free and fast.
// ============================================================

using System;
using UnityEngine;

[Serializable]
public class BiquadFilter
{
    // ── Filter Coefficients ──────────────────────────────────
    // Computed from fc (cutoff frequency) and Q (resonance).
    // b = feedforward, a = feedback
    private float b0, b1, b2;
    private float a1, a2;

    // ── Filter State (delay elements) ───────────────────────
    // These store the "memory" of the filter between samples.
    // Reset to 0 when starting a new sound event.
    private float z1, z2;

    // ════════════════════════════════════════════════════════
    //  Configuration Methods
    //  Call these from the main thread when parameters change.
    //  Uses RBJ Audio Cookbook formulas (standard DSP reference).
    // ════════════════════════════════════════════════════════

    /// <summary>
    /// Bandpass filter — passes a band of frequencies around fc.
    ///
    /// Snow science use: Isolates the crunch frequency range.
    ///   - Low temperature → high fc (colder ice, higher-freq fractures)
    ///   - Crystal size    → Q factor (fine = narrow band, coarse = wide)
    ///
    /// <param name="fc">Center frequency in Hz (e.g. 300–4000)</param>
    /// <param name="Q">Quality factor: high Q = narrow/tonal, low Q = broad/noisy</param>
    /// <param name="sampleRate">AudioSettings.outputSampleRate (e.g. 48000)</param>
    /// </summary>
    public void SetBandpass(float fc, float Q, float sampleRate)
    {
        Q = Mathf.Max(Q, 0.01f);  // Prevent division by zero

        float w0     = 2f * Mathf.PI * fc / sampleRate;
        float sinW0  = Mathf.Sin(w0);
        float cosW0  = Mathf.Cos(w0);
        float alpha  = sinW0 / (2f * Q);
        float a0_inv = 1f / (1f + alpha);  // Normalize by a0

        b0 =  alpha * a0_inv;
        b1 =  0f;
        b2 = -alpha * a0_inv;
        a1 = -2f * cosW0 * a0_inv;
        a2 = (1f - alpha) * a0_inv;
    }

    /// <summary>
    /// Lowpass filter (Butterworth, Q = 0.707) — passes frequencies below fc.
    ///
    /// Snow science use: Shapes the wet-snow (squelch) layer.
    ///   High moisture → low fc → only very low-frequency content passes through.
    ///
    /// <param name="fc">Cutoff frequency in Hz</param>
    /// </summary>
    public void SetLowpass(float fc, float sampleRate)
    {
        const float Q = 0.707f;  // Butterworth — maximally flat passband

        float w0     = 2f * Mathf.PI * fc / sampleRate;
        float sinW0  = Mathf.Sin(w0);
        float cosW0  = Mathf.Cos(w0);
        float alpha  = sinW0 / (2f * Q);
        float a0_inv = 1f / (1f + alpha);

        b0 = (1f - cosW0) * 0.5f * a0_inv;
        b1 = (1f - cosW0) * a0_inv;
        b2 = (1f - cosW0) * 0.5f * a0_inv;
        a1 = -2f * cosW0 * a0_inv;
        a2 = (1f - alpha) * a0_inv;
    }

    /// <summary>
    /// Highpass filter (Butterworth, Q = 0.707) — passes frequencies above fc.
    ///
    /// Snow science use: Extracts the air-puff component.
    ///   When a boot compresses porous snow, trapped air is expelled rapidly
    ///   → wideband high-frequency noise burst.
    ///
    /// <param name="fc">Cutoff frequency in Hz</param>
    /// </summary>
    public void SetHighpass(float fc, float sampleRate)
    {
        const float Q = 0.707f;

        float w0     = 2f * Mathf.PI * fc / sampleRate;
        float sinW0  = Mathf.Sin(w0);
        float cosW0  = Mathf.Cos(w0);
        float alpha  = sinW0 / (2f * Q);
        float a0_inv = 1f / (1f + alpha);

        b0 =  (1f + cosW0) * 0.5f * a0_inv;
        b1 = -(1f + cosW0) * a0_inv;
        b2 =  (1f + cosW0) * 0.5f * a0_inv;
        a1 = -2f * cosW0 * a0_inv;
        a2 = (1f - alpha) * a0_inv;
    }

    // ════════════════════════════════════════════════════════
    //  Process One Sample  (AUDIO THREAD — zero allocation!)
    //  Direct Form II Transposed — numerically stable.
    //
    //  Math:
    //    y[n]  = b0·x[n] + z1[n-1]
    //    z1[n] = b1·x[n] - a1·y[n] + z2[n-1]
    //    z2[n] = b2·x[n] - a2·y[n]
    // ════════════════════════════════════════════════════════

    /// <summary>Filter one audio sample. Called ~48 000× per second.</summary>
    public float Process(float x)
    {
        float y = b0 * x + z1;
        z1 = b1 * x - a1 * y + z2;
        z2 = b2 * x - a2 * y;
        return y;
    }

    /// <summary>
    /// Clear filter memory. Call before triggering a new sound
    /// to prevent residual signal from the previous event bleeding in.
    /// </summary>
    public void Reset()
    {
        z1 = 0f;
        z2 = 0f;
    }
}
