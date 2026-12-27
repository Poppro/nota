// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Pump's sixteen volume curves (specs/152), the same formulas the engine plays
// (effects/pump/PumpCurves.h). The card and the controller display draw them; the smoke test
// holds them to the engine's own table (device text 2).

using System;

namespace Nota.Application.Displays;

public static class PumpCurves
{
    public const int Count = 16;

    /// <summary>Beats per pass of the Length parameter's four values.</summary>
    public static double LengthBeats(int length) => 0.5 * (1 << Math.Clamp(length, 0, 3));

    /// <summary>The gain 0…1 at <paramref name="t"/> (0…1 of one pass) with the time bent by Slope.</summary>
    public static double Gain(int curve, double t, double slope = 0) =>
        Shape(curve, Math.Pow(Math.Clamp(t, 0, 1), Math.Pow(2, slope / 50)));

    /// <summary>The lowest gain of a curve: Slope moves it in time, never in depth.</summary>
    public static double Lowest(int curve)
    {
        double low = 1;
        for (int i = 0; i <= 256; i++) low = Math.Min(low, Shape(curve, i / 256.0));
        return low;
    }

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    private static double Rise(double t, double from, double to, double power = 1) =>
        Math.Pow(Math.Clamp((t - from) / (to - from), 0, 1), power);

    private static double Shape(int curve, double p)
    {
        switch (Math.Clamp(curve, 0, Count - 1))
        {
            case 0: return Smooth(Rise(p, 0.04, 0.72));                // Classic
            case 1: return Smooth(Rise(p, 0.02, 0.34));                // Tight
            case 2: return Math.Sin(Math.PI / 2 * Rise(p, 0, 0.85));   // Round
            case 3: return Rise(p, 0.05, 1, 2.6);                      // Late
            case 4: return p;                                          // Ramp
            case 5: return Smooth(Rise(p, 0.3, 0.7));                  // Hold
            case 6: return Rise(p, 0.22, 0.27);                        // Snap
            case 7: return Rise(p, 0.48, 0.52);                        // Half
            case 8: return 0.5 + 0.5 * Smooth(Rise(p, 0.03, 0.6));     // Shallow
            case 9: return 1 - 0.85 * Math.Exp(-Math.Pow((p - 0.12) / 0.11, 2)); // Dip
            case 10: return 0.5 - 0.5 * Math.Cos(2 * Math.PI * p);     // Valley
            case 11:                                                   // Double
                return p < 0.5 ? 0.75 * Smooth(Rise(p, 0.02, 0.4)) * (1 - Rise(p, 0.46, 0.5)) : Smooth(Rise(p, 0.52, 0.95));
            case 12:                                                   // Triplet
            {
                double x = p * 3 - Math.Floor(p * 3);
                return Smooth(Rise(x, 0.05, 0.8)) * (1 - Rise(x, 0.95, 1));
            }
            case 13: return Math.Min(1, Math.Floor(p * 4) / 3);        // Stairs
            case 14: return Math.Min(1, 1 - Math.Exp(-4.2 * p) * Math.Abs(Math.Cos(2.5 * Math.PI * p))); // Bounce
            default: return Rise(p, 0.1, 0.85, 1.6) * (1 - 0.75 * Rise(p, 0.88, 1)); // Swell
        }
    }
}
