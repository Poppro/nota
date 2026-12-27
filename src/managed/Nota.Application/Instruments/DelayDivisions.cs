// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Delay's note values and where each sits on its Div L / Div R parameters (mirrors
// Delay::kDivBeats). 1/16 … 1/2 are k / 7 of 0..1, as they have always been, so projects,
// presets and automation keep their timing. The faster values were added later and continue the
// same steps below 0: 1/16T is −1/7, 1/64 is −4/7.

namespace Nota.Application.Instruments;

public static class DelayDivisions
{
    /// <summary>How many values sit below 0 (the ones faster than 1/16).</summary>
    public const int Fast = 4;
    private const double Steps = 7.0;

    public static readonly string[] Names =
        { "1/64", "1/32T", "1/32", "1/16T", "1/16", "1/8T", "1/8", "1/8.", "1/4T", "1/4", "1/4.", "1/2" };
    /// <summary>Lengths in beats (a quarter note = 1), in the order of <see cref="Names"/>.</summary>
    public static readonly double[] Beats =
        { 0.0625, 1.0 / 12, 0.125, 1.0 / 6, 0.25, 1.0 / 3, 0.5, 0.75, 2.0 / 3, 1.0, 1.5, 2.0 };

    private static int Last => Names.Length - 1;

    /// <summary>The note value a parameter value plays.</summary>
    public static int Index(double value) =>
        double.IsNaN(value) ? Fast : Math.Clamp((int)Math.Round(value * Steps, MidpointRounding.AwayFromZero) + Fast, 0, Last);

    /// <summary>The parameter value of a note value.</summary>
    public static float Value(int index) => (float)((Math.Clamp(index, 0, Last) - Fast) / Steps);

    /// <summary>A parameter value's place on a knob that turns 0..1 over the whole list.</summary>
    public static double ToKnob(double value) => Math.Clamp((value * Steps + Fast) / Last, 0, 1);

    /// <summary>The note value under a knob position.</summary>
    public static int AtKnob(double position) => Math.Clamp((int)Math.Round(position * Last, MidpointRounding.AwayFromZero), 0, Last);

    /// <summary>The note value closest to a length in beats.</summary>
    public static int Nearest(double beats)
    {
        int best = 0;
        for (int k = 1; k < Beats.Length; k++)
            if (Math.Abs(Beats[k] - beats) < Math.Abs(Beats[best] - beats)) best = k;
        return best;
    }

    /// <summary>The card's echo window for the longer of its two note values, in beats: two bars,
    /// or half a bar when both are faster than 1/16, so the repeats stay apart.</summary>
    public static double WindowBeats(double longerBeats) => longerBeats < 0.25 ? 2.0 : 8.0;
}
