// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Writes notes as a Standard MIDI File (format 0, one track): the other half of MidiFileReader.

using System.Buffers.Binary;
using System.Text;
using Nota.Engine;

namespace Nota.Application.Midi;

public static class MidiFileWriter
{
    public const int TicksPerBeat = 960;

    /// <summary>The notes that sound inside the clip, on channel 1, with the clip's name and
    /// tempo. Muted notes stay out; a note is cut at the clip's end.</summary>
    public static byte[] Write(IEnumerable<MidiNote> notes, double lengthBeats, double bpm, string name = "")
    {
        ArgumentNullException.ThrowIfNull(notes);
        long end = Ticks(lengthBeats);
        // At one tick an ending note goes before a starting one, so a repeated pitch sounds again.
        var events = new List<(long Tick, int Order, byte Status, byte Pitch, byte Velocity)>();
        foreach (var n in notes)
        {
            long on = Ticks(n.StartBeat), off = Math.Min(end, Ticks(n.StartBeat + n.LengthBeats));
            if (n.IsMuted || n.Pitch is < 0 or > 127 || on < 0 || off <= on) continue;
            events.Add((on, 1, 0x90, (byte)n.Pitch, (byte)Math.Clamp((int)Math.Round(n.Velocity * 127), 1, 127)));
            events.Add((off, 0, 0x80, (byte)n.Pitch, 0));
        }

        var track = new List<byte>();
        Meta(track, 0x03, Encoding.UTF8.GetBytes(name));
        int perBeat = (int)Math.Clamp(Math.Round(60_000_000 / Math.Clamp(bpm, 4, 1000)), 1, 0xFFFFFF);
        Meta(track, 0x51, [(byte)(perBeat >> 16), (byte)(perBeat >> 8), (byte)perBeat]);
        long at = 0;
        foreach (var e in events.OrderBy(e => e.Tick).ThenBy(e => e.Order).ThenBy(e => e.Pitch))
        {
            Variable(track, e.Tick - at);
            track.AddRange([e.Status, e.Pitch, e.Velocity]);
            at = e.Tick;
        }
        Variable(track, Math.Max(0, end - at));
        track.AddRange([0xFF, 0x2F, 0x00]);

        var file = new byte[22 + track.Count];
        "MThd"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(4), 6);
        BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(8), 0);
        BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(10), 1);
        BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(12), TicksPerBeat);
        "MTrk"u8.CopyTo(file.AsSpan(14));
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(18), (uint)track.Count);
        track.CopyTo(file, 22);
        return file;
    }

    private static long Ticks(double beats) => (long)Math.Round(beats * TicksPerBeat);

    private static void Meta(List<byte> track, byte kind, byte[] data)
    {
        track.AddRange([0x00, 0xFF, kind]);
        Variable(track, data.Length);
        track.AddRange(data);
    }

    private static void Variable(List<byte> track, long value)
    {
        for (int shift = 63; shift > 0; shift -= 7)
            if (value >> shift != 0) track.Add((byte)(((value >> shift) & 0x7F) | 0x80));
        track.Add((byte)(value & 0x7F));
    }
}
