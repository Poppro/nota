// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The clip clipboard shared by the Arrangement and the Session view. Each view keeps its own
// kind of copy — the arrangement's is the engine's block clipboard (a snapshot, so a cut
// survives), the session's a reference to a slot (a cut moves it on paste) — and the last
// copy or cut decides which one ⌘V takes from in either view. So clips copied on the
// timeline paste into session slots, and a slot copied in the grid pastes onto the timeline.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

internal static class ClipTransfer
{
    internal enum Source { None, Arrangement, Session }

    /// <summary>The view the last clip copy / cut came from.</summary>
    public static Source Last { get; private set; }

    /// <summary>The slots of one project, as the clipboard reads them.</summary>
    internal readonly record struct Slots(Session Session, TrackCollection Tracks, Mixer Mixer)
    {
        internal object Project => (Session, Mixer.ProjectGeneration);
    }

    // One slot, or a block of them; each follows its own clip.
    private static SlotClipboard<SlotClip>[] s_slots = [];

    /// <summary>The session clipboard: a slot of this project; a cut moves it on paste.</summary>
    public static (int TrackId, int Scene, bool Cut)? SlotOf(Slots slots)
    {
        return SlotsOf(slots) is [var first, ..] ? first : null;
    }

    /// <summary>Every slot on it, in the order taken.</summary>
    public static IReadOnlyList<(int TrackId, int Scene, bool Cut)> SlotsOf(Slots slots)
    {
        LookAtSlots(slots);   // the grid may be hidden, and not have seen an edit
        return Held(slots).Select(slot => (slot.TrackId, slot.Scene, slot.Cut)).ToArray();
    }

    private static SlotClipboard<SlotClip>[] Held(Slots slots)
        => [.. s_slots.Where(slot => !slot.IsEmpty && slot.IsFrom(slots.Project))];

    // Only the Arrangement's keyboard paste competes with the envelope clipboard.
    public static bool AutomationLast { get; private set; }
    public static void TookAutomation() => AutomationLast = true;

    public static void TookFromArrangement()
    {
        AutomationLast = false;
        Last = Source.Arrangement;
    }

    public static void TookSlot(Slots slots, int trackId, int scene, bool cut) => TookSlots(slots, [(trackId, scene)], cut);

    public static void TookSlots(Slots slots, IReadOnlyList<(int TrackId, int Scene)> taken, bool cut)
    {
        AutomationLast = false;
        s_slots = [.. from slot in taken
                      let clips = SlotClip.Column(slots, slot.TrackId)
                      where clips.ElementAtOrDefault(slot.Scene) is not null
                      select new SlotClipboard<SlotClip>(slots.Project, slot.TrackId, slot.Scene, cut, clips)];
        Last = Source.Session;
    }

    /// <summary>After a cut slot was pasted: it now lives at its new place (or nowhere).</summary>
    public static void SlotMoved(Slots slots, (int TrackId, int Scene) from, (int TrackId, int Scene) to)
    {
        foreach (var slot in s_slots)
            if (slot.IsFrom(slots.Project) && (slot.TrackId, slot.Scene) == from) slot.Moved(to.TrackId, to.Scene, SlotClip.Column(slots, to.TrackId));
    }
    public static void SlotGone() => s_slots = [];

    /// <summary>The grid put another clip into a slot.</summary>
    public static void SlotReplaced(int trackId, int scene)
    {
        foreach (var slot in s_slots) slot.Replaced(trackId, scene);
    }

    /// <summary>The grid moved its rows: where each scene is now, −1 for a deleted one.</summary>
    public static void RowsMoved(Slots slots, Func<int, int> map)
    {
        foreach (var slot in Held(slots)) slot.RowsMoved(map, SlotClip.Column(slots, slot.TrackId));
    }

    /// <summary>The slots may have changed (undo, an agent's edit): the clipboard follows its clip.</summary>
    public static void LookAtSlots(Slots slots)
    {
        foreach (var slot in Held(slots)) slot.Look(SlotClip.Column(slots, slot.TrackId));
    }

    /// <summary>⌘V takes from the session clipboard, also when its clip is gone: an older copy from the
    /// timeline must not turn up in its place.</summary>
    public static bool FromSession => Last == Source.Session;

    /// <summary>⌘V has something to put onto the timeline.</summary>
    public static bool HasForTimeline(Slots slots) => FromSession ? SlotOf(slots) is not null : slots.Tracks.ClipboardBlockCount > 0;

    /// <summary>⌘V should paste the arrangement's block clipboard.</summary>
    public static bool FromArrangement(TrackCollection tracks)
        => Last == Source.Arrangement && tracks.ClipboardBlockCount > 0;

    // What tells one slot's clip from another's: its name, length and notes or sample.
    private sealed record SlotClip(string Name, double Length, SessionAudioSlotInfo? Audio, MidiNote[] Notes)
    {
        /// <summary>What a track holds in each scene.</summary>
        internal static SlotClip?[] Column(Slots slots, int trackId) => slots.Tracks.FindById(trackId) is { } track
            ? [.. Enumerable.Range(0, slots.Session.SceneCount).Select(scene => Read(slots.Session, track, scene))] : [];

        private static SlotClip? Read(Session session, Track track, int scene)
            => session.GetSlotState(track, scene) != SlotState.Empty
                ? new(session.GetClipName(track, scene), session.GetSlotLength(track, scene),
                    session.TryGetAudioSlot(track, scene, out var audio) ? audio : null, session.GetNotes(track, scene)) : null;

        public bool Equals(SlotClip? other) => other is not null
            && (Name, Length, Audio) == (other.Name, other.Length, other.Audio) && Notes.SequenceEqual(other.Notes);

        public override int GetHashCode() => HashCode.Combine(Name, Length, Audio, Notes.Length);
    }
}
