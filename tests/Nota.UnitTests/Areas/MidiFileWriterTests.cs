// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Midi;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>A clip saved as a MIDI file reads back as the notes that sound in it.</summary>
public class MidiFileWriterTests
{
    [Fact]
    public void WhatIsWritten_ReadsBack()
    {
        MidiNote[] notes = [new(60, 0, 0.5, 0.8f), new(64, 0.25, 1.5, 0.5f), new(60, 0.5, 0.5, 1f), new(127, 200, 2, 0.01f)];
        var read = MidiFileReader.Parse(MidiFileWriter.Write(notes, 256, 123.4, "Bässe")).AllNotes();
        Assert.Equal(notes.Length, read.Count);
        foreach (var (a, b) in notes.OrderBy(n => n.StartBeat).ThenBy(n => n.Pitch).Zip(read.OrderBy(n => n.StartBeat).ThenBy(n => n.Pitch)))
        {
            Assert.Equal(a.Pitch, b.Pitch);
            Assert.Equal(a.StartBeat, b.StartBeat, 3);
            Assert.Equal(a.LengthBeats, b.LengthBeats, 3);
            Assert.Equal(a.Velocity, b.Velocity, 2);
        }
    }

    [Fact]
    public void OnlyWhatSounds_IsWritten()
    {
        MidiNote[] notes = [new(60, 3, 4, 0.8f), new(62, 1, 1, 0.8f, IsMuted: true), new(64, 4, 1, 0.8f), new(65, -1, 0.5, 0.8f)];
        var note = Assert.Single(MidiFileReader.Parse(MidiFileWriter.Write(notes, 4, 120)).AllNotes());
        Assert.Equal((60, 3.0, 1.0), (note.Pitch, note.StartBeat, Math.Round(note.LengthBeats, 3)));
    }

    [Fact]
    public void AnEmptyClip_IsStillAFile()
        => Assert.Empty(MidiFileReader.Parse(MidiFileWriter.Write([], 4, 120)).AllNotes());
}
