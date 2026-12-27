// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The arrangement's right-click menus in the Live-style workspace (docs/LIVE-WORKSPACE.md): what
// they add to Nota's own, and the edits of the selected time those items make.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private MenuItem AddTrackMenu(int trackId)
    {
        var add = MenuKit.Item(Loc.T("arrangement.add_track"), GlyphKind.Plus);
        foreach (var item in AddTrackItems(trackId, inSubmenu: true)) add.Items.Add(item);
        AddRecentInstruments(add, trackId);
        return add;
    }

    /// <summary>A track's menu for its Session column; null for one without a row here.</summary>
    internal MenuFlyout? SessionTrackMenu(Control anchor, int trackId)
        => RowOfTrack(trackId) >= 0 ? BuildTrackMenu(anchor, trackId, heights: false) : null;

    /// <summary>A lane's menu: over the selected time what can be done to it, elsewhere the view.</summary>
    internal void AddLiveLaneItems(MenuFlyout menu, int trackId, bool inRange)
    {
        if (!LiveHeaders) return;
        Control[] place = [AddTrackMenu(trackId), LiveMenus.Grid(EditorKind.Arrangement)];
        if (!inRange)
        {
            MenuKit.AddGroups(menu.Items,
                [
                    LiveMenus.Command(this, Loc.T("commands.select_all_clips"), GlyphKind.Select, "edit.selectAll"),
                    LiveMenus.Command(this, Loc.T("live_menu.automation"), GlyphKind.Automation, "view.automation"),
                    LiveMenus.Command(this, Loc.T("commands.fit_width"), GlyphKind.Search, "view.fitWidth"),
                ], place);
            return;
        }
        var clips = ClipsInTimeSelection();
        bool any = clips.Count > 0;
        MenuKit.AddGroups(menu.Items,
            [
                MenuKit.Item(Loc.T("live_menu.split"), GlyphKind.Split, () => SplitTimeSelection(), MenuKit.SplitKey, any),
                MenuKit.Item(Loc.T("live_menu.crop"), GlyphKind.Cut, () => CropToTimeSelection(), enabled: any),
                MenuKit.Item(Loc.T("common.reverse"), GlyphKind.Reverse, () => EditClipsInTimeSelection(ToggleSelectedClipsReverse), enabled: clips.Any(c => !c.Clip.IsMidi)),
                clips.Any(c => c.Clip.Active) || !any
                    ? MenuKit.Item(Loc.T("arrangement.lane_control.deactivate"), GlyphKind.Bypass, () => EditClipsInTimeSelection(ToggleSelectedClipsActive), enabled: any)
                    : MenuKit.Item(Loc.T("arrangement.lane_control.activate"), GlyphKind.Bypass, () => EditClipsInTimeSelection(ToggleSelectedClipsActive)),
            ],
            [
                MenuKit.Item(Loc.T("arrangement.loop_selection"), GlyphKind.Cycle, () => { if (SelectionLoopRange() is { } r) SetLoopRegion(r.Start, r.End); }, MenuKit.LoopKey),
                LiveMenus.Command(this, Loc.T("commands.zoom_to_selection"), GlyphKind.Search, "view.zoomSelection"),
            ],
            place,
            [
                MenuKit.Danger(Loc.T("common.delete"), GlyphKind.Trash, () => DeleteTimeSelection(), MenuKit.DeleteKey, any),
                MenuKit.Danger(Loc.T("live_menu.delete_time"), GlyphKind.Trash, () => DeleteTime()),
            ]);
    }

    internal void AddLiveClipItems(MenuFlyout menu, int trackId, ClipVM clip, Action select)
    {
        if (!LiveHeaders) return;
        var midi = new List<Control>();
        if (clip.IsMidi)
        {
            midi.Add(MenuKit.Item(Loc.T("live_menu.quantize_notes"), GlyphKind.Snap, () => { select(); QuantizeSelectedClips(); }));
            midi.Add(MenuKit.Item(Loc.T("live_menu.export_midi"), GlyphKind.Midi, () => ExportMidiClip(trackId, clip)));
        }
        LiveMenus.AddAboveLast(menu, midi,
            [
                MenuKit.Item(Loc.T("commands.zoom_to_selection"), GlyphKind.Search, () => { select(); ZoomToSelection(); }, MenuKit.Bound("view.zoomSelection")),
                AddTrackMenu(trackId),
                LiveMenus.Grid(EditorKind.Arrangement),
            ]);
    }

    private void ExportMidiClip(int trackId, ClipVM clip)
    {
        if (_engine is not { } engine || engine.Tracks.FindById(trackId)?.Clips is not { } clips) return;
        _ = LiveMenus.SaveMidi(this, clip.Name, clips.GetNotes(clip.ClipIndex), clip.ArrangementLoop?.End ?? clip.LengthBeats,
            engine.Transport.Bpm, text => StatusMessage?.Invoke(text));
    }

    /// <summary>Puts the selected MIDI clips' notes on the Quantize grid, in one step.</summary>
    internal bool QuantizeSelectedClips()
    {
        if (_engine is not { } engine) return false;
        var changed = new List<(int Track, int Clip)>();
        engine.History.BeginGroup();
        try
        {
            foreach (var (track, index) in SelectionBlock())
            {
                if (FindClipVM(track, index) is not { IsMidi: true } clip || engine.Tracks.FindById(track)?.Clips is not { } clips) continue;
                if (LiveMenus.Quantized(clips.GetNotes(index), clip.ArrangementLoop?.End ?? clip.LengthBeats, _beatsPerBar) is not { } notes) continue;
                clips.SetNotes(index, notes);
                changed.Add((track, index));
            }
        }
        finally { engine.History.EndGroup(); }
        Refresh();
        foreach (var (track, index) in changed) RaiseClipGeometryChanged(track, index);
        StatusMessage?.Invoke(changed.Count > 0 ? Loc.T("main.commands.quantized_notes") : Loc.T("live_menu.already_quantized"));
        return changed.Count > 0;
    }

    // ---- the selected time ---------------------------------------------------------------------

    private List<(int Track, ClipVM Clip)> ClipsInTimeSelection(bool whole = false)
    {
        if (!HasTimeSelection) return [];
        var ids = TimeSelectionTrackIds();
        const double eps = 1e-6;
        return (from t in _tracks
                where ids.Contains(t.Id)
                from c in t.Clips
                let end = c.StartBeat + c.LengthBeats
                where whole ? c.StartBeat >= _timeSelStart - eps && end <= _timeSelEnd + eps
                            : c.StartBeat < _timeSelEnd - eps && end > _timeSelStart + eps
                select (t.Id, c)).ToList();
    }

    /// <summary>Splits the clips at the range's edges and edits the parts inside, in one step.
    /// The range stays selected.</summary>
    internal bool EditClipsInTimeSelection(Func<bool> edit)
    {
        if (_engine is not { } engine || !HasTimeSelection) return false;
        var (start, end, lo, hi) = (_timeSelStart, _timeSelEnd, _timeSelRowLo, _timeSelRowHi);
        bool done = false;
        engine.History.BeginGroup();
        try
        {
            SplitTimeSelection();
            SetTimeSelection(start, end, lo, hi);
            var inside = ClipsInTimeSelection(whole: true).Select(c => (c.Track, c.Clip.ClipIndex)).ToList();
            if (inside.Count > 0) { SetSelection(inside); done = edit(); }
        }
        finally { engine.History.EndGroup(); }
        SetTimeSelection(start, end, lo, hi);
        return done;
    }

    /// <summary>Trims the clips the range crosses to it, in one step.</summary>
    internal bool CropToTimeSelection()
    {
        if (_engine is not { } engine || !HasTimeSelection) return false;
        double start = _timeSelStart, end = _timeSelEnd;
        var spans = ClipsInTimeSelection().GroupBy(c => c.Track)
            .Select(g => (Track: g.Key, From: g.Min(c => c.Clip.StartBeat), To: g.Max(c => c.Clip.StartBeat + c.Clip.LengthBeats))).ToList();
        if (spans.Count == 0) return false;
        engine.History.BeginGroup();
        try
        {
            RemovingClips(spans.Select(s => s.Track), () =>
            {
                foreach (var s in spans)
                {
                    if (s.From < start - 1e-6) engine.Tracks.DeleteClipsInRange([s.Track], s.From, start);
                    if (s.To > end + 1e-6) engine.Tracks.DeleteClipsInRange([s.Track], end, s.To);
                }
            });
        }
        finally { engine.History.EndGroup(); }
        Refresh();
        return true;
    }

    /// <summary>Takes the selected time out of the song: on every track, what follows moves up to
    /// its start. One step.</summary>
    internal bool DeleteTime()
    {
        if (!HasTimeSelection) return false;
        double start = _timeSelStart, end = _timeSelEnd;
        double Moved(double beat) => beat <= start ? beat : beat >= end ? beat - (end - start) : start;
        // The engine closes the gap a section leaves, so the range is the only section for a moment.
        var sections = _sections.Select(s => new Nota.Engine.ArrangementSection(s.StartBeat, s.LengthBeats, s.Name)).ToList();
        var after = sections.Select(s => s with { StartBeat = Moved(s.StartBeat), LengthBeats = Moved(s.StartBeat + s.LengthBeats) - Moved(s.StartBeat) })
            .Where(s => s.LengthBeats > 1e-6).ToList();
        return SectionContentEdit(ctx =>
        {
            ctx.History.BeginGroup();
            try
            {
                ctx.Transport.SetSections([new Nota.Engine.ArrangementSection(start, end - start, "")]);
                bool done = ctx.Transport.DeleteSectionWithContent(0);
                ctx.Transport.SetSections(done ? after : sections);
                return done;
            }
            finally { ctx.History.EndGroup(); }
        });
    }
}
