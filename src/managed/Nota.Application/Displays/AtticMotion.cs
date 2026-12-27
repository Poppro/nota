// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The wobble of Nota Attic (specs/153) as the engine makes it (effects/attic/AtticTape.h, Wobble):
// five sines whose rates share no common cycle, in cents over the tape's time. The card and the
// controller display draw it; the smoke test holds it to the engine's own points (device text 2).

using System;

namespace Nota.Application.Displays;

public readonly record struct AtticMotion(double Wow, double Flutter, double Speed, double Uneven)
{
    /// <summary>A stage's amount 0…1 from its value and Age, both in percent.</summary>
    public static double Amount(bool on, double value, double age) => on ? Math.Min(1, value * age * 1e-4) : 0;

    /// <summary>The pitch in cents <paramref name="t"/> seconds into the song.</summary>
    public double Cents(double t)
    {
        double wow = 42 * Wow;
        return wow * (1 - 0.5 * Uneven) * Math.Sin(Math.Tau * Speed * t)
            + wow * 0.7 * Uneven * Math.Sin(Math.Tau * Math.Max(0.15, Speed * 0.3719) * t + 1.3)
            + wow * 0.5 * Uneven * Math.Sin(Math.Tau * (Speed * 1.713 + 0.157) * t + 4)
            + 9 * Flutter * Math.Sin(Math.Tau * 8.29 * t)
            + 5.4 * Flutter * Math.Sin(Math.Tau * 11.13 * t);
    }
}
