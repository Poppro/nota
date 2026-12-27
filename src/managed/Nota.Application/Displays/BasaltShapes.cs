// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt (specs/154) as the engine makes it (modules/devices/src/instruments/basalt): the
// wavetables, the bent cycle, the filters, envelopes and movers, for the card and the controller
// display to draw. The smoke test holds them to the engine's sound.

using System;
using System.Collections.Generic;

namespace Nota.Application.Displays;

public static class BasaltShapes
{
    public const int Tables = 5, Steps = 16, Shapes = 7;
    public static readonly double[] RateBeats = [0.25, 0.5, 1, 2, 4];

    public static double CutoffHz(double v) => 30 * Math.Pow(2, 9.3 * v);
    public static double Seconds(double v) => 0.002 + 4 * Math.Pow(v, 2.4);
    public static double FromSeconds(double s) => Math.Clamp(Math.Pow(Math.Max(0, s - 0.002) / 4, 1 / 2.4), 0, 1);
    public static int Unison(double v) => 1 + (int)Math.Round(Math.Clamp(v, 0, 1) * 7);
    /// <summary>The cross oscillator's pitch against the note: ½, 1, 2, 4 or 8.</summary>
    public static double CrossRatio(double v) => Math.Pow(2, Math.Round(v * 4) - 1);
    public static double EqDb(double v) => (v - 0.5) * 30;

    /// <summary>How strong partial n = 1, 2, 3… of a table is at position w.</summary>
    public static double Partial(int table, int n, double w)
    {
        static double Hump(double d) => Math.Exp(-d * d);
        switch (table)
        {
            case 0: return (n % 2 != 0 ? 1 : 1 - w) / n;
            case 1: return (n == 1 ? 0.55 : 0) + Hump((n - 2 - w * 20) / (1.6 + w * 3)) * 0.8 + 0.25 / ((double)n * n);
            case 2: return n is 1 or 2 or 3 or 5 or 8 or 13 or 21 ? Hump((Math.Log2(n) - w * 4) / 1.1) * 0.7 : 0;
            case 3: return Math.Sin(Math.PI * n * (0.5 - w * 0.45)) / n;
            default: return Math.Cos(n * (1 + w * 3.1)) / Math.Pow(n, 0.85) * (n % 3 != 0 ? 1 : 0.3);
        }
    }

    private const int Points = 256, Frames = 17, Drawn = 36;
    private static readonly Dictionary<int, float[][]> Cache = [];

    // The first 36 partials: what a graph a hundred pixels wide can show.
    private static float[][] Cycles(int table)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(table, out var known)) return known;
            var frames = new float[Frames][];
            for (int f = 0; f < Frames; f++)
            {
                var wave = new float[Points + 1];
                for (int n = 1; n <= Drawn; n++)
                {
                    double g = Partial(table, n, f / (Frames - 1.0));
                    if (Math.Abs(g) < 1e-4) continue;
                    for (int i = 0; i <= Points; i++) wave[i] += (float)(g * Math.Sin(Math.Tau * i * n / Points));
                }
                float peak = 1e-9f;
                foreach (float v in wave) peak = Math.Max(peak, Math.Abs(v));
                for (int i = 0; i <= Points; i++) wave[i] /= peak;
                frames[f] = wave;
            }
            return Cache[table] = frames;
        }
    }

    /// <summary>The wave −1…1 at phase 0…1, position and shape as the knobs have them.</summary>
    public static double Wave(int table, int mode, double phase, double position, double shape)
    {
        var frames = Cycles(table);
        double f = Math.Clamp(position, 0, 1) * (Frames - 1), x = Warp(phase - Math.Floor(phase), mode, shape) * Points;
        int frame = Math.Min((int)f, Frames - 2), i = Math.Min((int)x, Points - 1);
        double r = x - i;
        double At(float[] w) => w[i] + (w[i + 1] - w[i]) * r;
        double a = At(frames[frame]), b = At(frames[frame + 1]);
        return a + (b - a) * (f - frame);
    }

    /// <summary>Shape bends the way the cycle is read.</summary>
    public static double Warp(double phase, int mode, double shape)
    {
        if (shape < 0.005) return phase;
        double p, k = 0.5 - shape * 0.42;
        if (mode == 0) p = phase < k ? phase / k * 0.5 : 0.5 + (phase - k) / (1 - k) * 0.5;
        else if (mode == 1) p = phase * (1 + 3 * shape);
        else p = Math.Min(1, phase * (1 + 4 * shape));
        return p - Math.Floor(p);
    }

    /// <summary>A filter's gain at a frequency: Low 24, Low 12, Band, High, Notch.</summary>
    public static double FilterGain(int type, double hz, double cutoff, double resonance)
    {
        double x = hz / CutoffHz(cutoff), q = 0.6 + resonance * resonance * 14, r = 1 - x * x;
        double d = Math.Sqrt(r * r + x * x / (q * q));
        return type switch
        {
            0 => 1 / d / Math.Sqrt(r * r + x * x / 0.49),
            1 => 1 / d,
            2 => 1.2 * x / q / d,
            3 => x * x / d,
            _ => Math.Abs(r) / d,
        };
    }

    /// <summary>An envelope's level <paramref name="t"/> seconds into a note let go at <paramref name="held"/>;
    /// the times are in seconds.</summary>
    public static double Envelope(double attack, double decay, double sustain, double release, bool loop, double t, double held)
    {
        if (t > held) return Envelope(attack, decay, sustain, release, loop, held, held) * Math.Exp(-4 * (t - held) / release);
        double from = 0, low = sustain + (1 - sustain) * Math.Exp(-3.5);
        for (int turn = 0; turn < 400; turn++)
        {
            double rise = (1 - from) * attack;
            if (t < rise) return from + t / attack;
            t -= rise;
            if (!loop || t < decay) return sustain + (1 - sustain) * Math.Exp(-3.5 * t / decay);
            t -= decay;
            from = low;
        }
        return low;
    }

    /// <summary>One of the seven phrase shapes at t = 0…1.</summary>
    public static double Phrase(int shape, double t) => shape switch
    {
        0 => 1,
        1 => 1 - t,
        2 => t,
        3 => Math.Sin(Math.PI * t),
        4 => (1 - t) * (1 - t) * (1 - t),
        5 => t < 0.5 ? 1 : 0,
        _ => 0,
    };

    /// <summary>The LFO's shape over its cycle: a sine … a falling saw.</summary>
    public static double Lfo(double blend, double t) =>
        0.5 + 0.5 * ((1 - blend) * Math.Sin(Math.Tau * t) + blend * (1 - 2 * (t - Math.Floor(t))));

    /// <summary>The beats a mover's graph spans: two LFO cycles, or all sixteen steps.</summary>
    public static double Span(int kind, double beats) => kind switch { 0 => 2 * beats, 1 => Steps * beats, _ => Steps * beats * 0.5 };
}

/// <summary>The sources and targets of Basalt's 32 routes, in the engine's order (BasaltParams.h).</summary>
public static class BasaltRouting
{
    public const int Slots = 32, SourceSteps = 32, TargetSteps = 64;
    public const int Env = 1, Move = 5, Macro = 9, Velocity = 17, Key = 18, Wheel = 19, Pressure = 20, Sources = 21;

    /// <summary>The sources by the names the assistant's tools use; the card has its own, translated.</summary>
    public static readonly string[] Names =
    [
        "", "Env 1", "Env 2", "Env 3", "Env 4", "Move 1", "Move 2", "Move 3", "Move 4", "Macro 1", "Macro 2", "Macro 3", "Macro 4",
        "Macro 5", "Macro 6", "Macro 7", "Macro 8", "Velocity", "Key", "Mod wheel", "Pressure",
    ];

    /// <summary>The parameter id behind each target; 0 = none.</summary>
    public static readonly string[] Targets =
    [
        "", "o1pos", "o1shape", "o1level", "o1semi", "o2pos", "o2shape", "o2level", "o2semi", "o3pos", "o3shape", "o3level", "o3semi",
        "xbend", "xring", "xmove", "xpitch", "noise", "colour", "feedback", "f1cut", "f1reso", "f1drive", "f2cut", "f2reso", "f2drive",
        "in2", "out", "detune", "i1amt", "i1tone", "i2amt", "i2tone", "s1amt", "s1size", "s2amt", "s2size", "eqlow", "eqmid", "eqhigh", "unison",
    ];

    public static int TargetOf(string id) => Math.Max(0, Array.IndexOf(Targets, id));
    public static float SourceValue(int source) => source / (SourceSteps - 1f);
    public static float TargetValue(int target) => target / (TargetSteps - 1f);
    public static int SourceAt(float value) => (int)Math.Round(value * (SourceSteps - 1));
    public static int TargetAt(float value) => (int)Math.Round(value * (TargetSteps - 1));
    public static float AmountValue(double amount) => (float)(0.5 + Math.Clamp(amount, -1, 1) * 0.5);
    public static double AmountAt(float value) => (value - 0.5) * 2;
}
