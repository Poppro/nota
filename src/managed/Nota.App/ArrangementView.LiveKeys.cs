// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The arrangement's side of the Live-style workspace's keys (docs/LIVE-WORKSPACE.md): zoom to
// the selection and back, fit the song and the track heights, rename and insert by key.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ArrangementView
{
    // The views zoomed away from, latest last. Bounded: X walks back, it is no history.
    private readonly List<(double PixelsPerBeat, double ScrollBeats)> _zoomTrail = new();
    private const int ZoomTrailMax = 16;

    internal void ZoomAtCentre(double factor) => Zoom(factor);

    /// <summary>Fill the lanes with the time selection, else the selected clips. False when
    /// nothing is selected.</summary>
    internal bool ZoomToSelection()
    {
        double from, to;
        if (HasTimeSelection) (from, to) = (_timeSelStart, _timeSelEnd);
        else if (ClipSelectionSpan() is { } span) (from, to) = (span.Start, span.End);
        else return false;
        if (to - from < 1e-6) return false;
        double margin = (to - from) * 0.02;   // the ends stay in sight
        KeepZoom();
        ShowBeats(Math.Max(0, from - margin), to + margin);
        return true;
    }

    /// <summary>Back to the view before the last zoom to a selection or fit.</summary>
    internal bool ZoomBack()
    {
        if (_zoomTrail.Count == 0) return false;
        var (ppb, scroll) = _zoomTrail[^1];
        _zoomTrail.RemoveAt(_zoomTrail.Count - 1);
        ApplyOverviewView(ppb, scroll);
        return true;
    }

    internal void FitWidth() { KeepZoom(); ZoomToFitProject(); }

    /// <summary>Every track row the same height, as tall as lets them all show.</summary>
    internal void FitHeight()
    {
        int rows = AllTrackRowIds().Count();
        double room = _scroller?.Viewport.Height ?? 0;
        if (rows > 0 && room > 0) SetAllTrackHeights(ClampRowHeight(Math.Floor(room / rows)));
    }

    private void KeepZoom()
    {
        _zoomTrail.Add((_viewport.PixelsPerBeat, _viewport.ScrollBeats));
        if (_zoomTrail.Count > ZoomTrailMax) _zoomTrail.RemoveAt(0);
    }

    private void ShowBeats(double from, double to)
    {
        double w = _lanes.Bounds.Width;
        if (w <= 0) return;
        double ppb = TempoAxis ? w / Math.Max(1e-9, 2 * (TempoSeconds(to) - TempoSeconds(from))) : w / (to - from);
        ApplyOverviewView(ppb, from);
    }

    // ---- by key ------------------------------------------------------------------------------

    internal bool RenameSelectedTrack()
    {
        if (!_headerCards.TryGetValue(SelTrackId, out var header)) return false;
        PromptRenameTrack(header.card, SelTrackId);
        return true;
    }

    internal bool RenameSelectedClip()
    {
        if (SelClipIndex < 0 || _engine?.Tracks.FindById(SelTrackId)?.Clips is not { } clips) return false;
        _lanes.RenameClip(SelTrackId, SelClipIndex, clips);
        return true;
    }

    /// <summary>A MIDI clip over the time selection, on every MIDI track it covers and in place of
    /// what was there; without one, a bar at the playhead on the selected track. False without a
    /// MIDI track.</summary>
    internal bool InsertMidiClipAtSelection()
    {
        if (_engine is not { } engine) return false;
        if (!HasTimeSelection)
        {
            if (!IsMidiTrack(SelTrackId)) return false;
            AddMidiClipAt(SelTrackId, PlayheadBeats);
            return true;
        }
        var ids = MidiTracksInTimeSelection();
        if (ids.Length == 0) return false;
        double start = _timeSelStart, end = _timeSelEnd;
        var made = new List<(int, int)>();
        engine.History.BeginGroup();
        try
        {
            RemovingClips(ids, () => engine.Tracks.DeleteClipsInRange(ids, start, end));
            foreach (int id in ids)
                if (engine.Tracks.FindById(id) is { } track && track.Clips.TryAddMidi(start, end - start, out int clip)) made.Add((id, clip));
        }
        finally { engine.History.EndGroup(); }
        Refresh();
        if (made.Count == 0) return false;
        Select(made[0].Item1, made[0].Item2);   // ends the time selection: the new clips are what is picked
        if (made.Count > 1) { _sel.Replace(made); UpdateHeaderSelection(); Redraw(); }
        return true;
    }

    internal bool TimeSelectionHasMidiTrack => HasTimeSelection && MidiTracksInTimeSelection().Length > 0;

    private int[] MidiTracksInTimeSelection() => TimeSelectionTrackIds().Where(IsMidiTrack).ToArray();

    private bool IsMidiTrack(int id)
        => _engine?.Tracks.FindById(id) is { } track && track.TryGetSnapshot(out var info) && info.Kind == TrackKind.Instrument;

    // ---- the time selection ------------------------------------------------------------------

    /// <summary>A drag has selected time: play starts from it, and the track it began on is the
    /// selected one, so its devices show and a new clip goes there.</summary>
    internal void LandTimeSelection(int row)
    {
        if (!HasTimeSelection) return;
        if (_engine?.Transport.IsPlaying != true) SeekTo(_timeSelStart);
        if (row < 0 || row >= _tracks.Count) return;
        int id = _tracks[row].Id, before = SelTrackId;
        _selTracks.Clear();
        SelTrackId = FocusTrackId = id;
        if (before != id && (IsGroupTrack(before) || IsGroupTrack(id))) RelayoutRows();
        UpdateHeaderSelection();
        Redraw();
        if (before != id) TrackSelected?.Invoke(id);
    }

    /// <summary>⇧-click: the selection reaches to this beat and row.</summary>
    internal void ReachTimeSelection(double beat, int row)
    {
        bool inside = beat > _timeSelStart && beat < _timeSelEnd;
        SetTimeSelection(Math.Min(_timeSelStart, beat), inside ? beat : Math.Max(_timeSelEnd, beat),
            Math.Min(_timeSelRowLo, row), Math.Max(_timeSelRowHi, row));
    }
}
