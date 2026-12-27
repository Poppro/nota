// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;

namespace Nota.Application.Instruments;

/// <summary>Where "Slice to new MIDI track" cuts a clip: spans of source frames, in order, one per
/// Drum Rack pad.</summary>
public static class ClipSlices
{
    /// <summary>The first pad's note, C2, and how many pads the rack's banks show.</summary>
    public const int FirstNote = 36, MaxPads = 64;

    /// <summary>Slices of <paramref name="step"/> beats that start on the project's grid lines, so a
    /// clip that starts a little early still gives pads that start on the beat. Audio before the first
    /// line is a slice of its own, left out when it is only the quiet lead-in of a recording.</summary>
    public static List<(int Start, int End)> OnGrid(float[] mono, double startBeat, double clipBeats, double step)
    {
        var slices = new List<(int, int)>();
        if (mono.Length == 0 || !(clipBeats > 0) || !(step > 0)) return slices;
        double perBeat = mono.Length / clipBeats;
        int Frame(double beat) => (int)Math.Clamp(Math.Round((beat - startBeat) * perBeat), 0, mono.Length);
        double line = Math.Floor(startBeat / step + 1e-6);   // the grid line at or before the clip
        int from = 0;
        for (int k = 1; from < mono.Length; k++)
        {
            int to = Frame((line + k) * step);
            if (to <= from) continue;
            bool leadIn = from == 0 && to < 0.25 * step * perBeat;
            if (!(leadIn && Peak(mono, 0, to) < 0.1f * Peak(mono, 0, mono.Length))) slices.Add((from, to));
            from = to;
        }
        return slices;
    }

    /// <summary>Slices between detected cuts; fewer than two cuts give 16 equal slices.</summary>
    public static List<(int Start, int End)> AtCuts(IReadOnlyList<int> found, int frames, double sampleRate)
    {
        var cuts = new List<int>(found);
        if (cuts.Count == 0 || cuts[0] > (int)(sampleRate * 0.01)) cuts.Insert(0, 0);
        if (cuts.Count < 2)
        {
            cuts.Clear();
            for (int i = 0; i < 16; i++) cuts.Add((int)((long)frames * i / 16));
        }
        var slices = new List<(int, int)>();
        int shortest = (int)(sampleRate * 0.005);
        for (int i = 0; i < cuts.Count; i++)
        {
            int end = i + 1 < cuts.Count ? cuts[i + 1] : frames;
            if (end - cuts[i] >= shortest) slices.Add((cuts[i], end));
        }
        return slices;
    }

    private static float Peak(float[] mono, int from, int to)
    {
        float peak = 0;
        for (int i = from; i < to; i++) peak = Math.Max(peak, Math.Abs(mono[i]));
        return peak;
    }
}
