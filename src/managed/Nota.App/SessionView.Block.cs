// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A block of slots selected together (docs/LIVE-WORKSPACE.md): a drag from an empty slot, ⇧-click
// or ⇧ and the arrows span it from the selected slot. Copy, cut, paste, duplicate, delete, a drag
// and Copy to Arrangement then act on every clip in it, each as one undo step. The selected slot
// (_sel) stays the block's anchor, so everything that knows one slot keeps working.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class SessionView
{
    // The corner across from the selected slot; null while one slot is selected.
    private (int TrackId, int Scene)? _blockEnd;
    // How far a block being dragged would land from where it is: columns and scenes.
    private (int Cols, int Scenes)? _blockShift;

    private List<Column> BlockCols => LaunchCols.ToList();

    /// <summary>The block's columns (by place among the tracks) and scenes, both ends included.</summary>
    private (int Col0, int Col1, int Scene0, int Scene1)? BlockSpan(List<Column> cols)
    {
        if (_blockEnd is not { } end || _sel.Kind != SelKind.Slot) return null;
        int a = cols.FindIndex(c => c.TrackId == _sel.TrackId), b = cols.FindIndex(c => c.TrackId == end.TrackId);
        if (a < 0 || b < 0) return null;
        int last = Math.Max(0, _sceneCount - 1);
        return (Math.Min(a, b), Math.Max(a, b), Math.Min(Math.Min(_sel.Scene, end.Scene), last), Math.Min(Math.Max(_sel.Scene, end.Scene), last));
    }

    internal bool HasBlock => BlockSpan(BlockCols) is not null;

    /// <summary>The slot is selected: alone, or as part of the block.</summary>
    private bool SlotPicked(int trackId, int scene)
    {
        if (_sel.Kind != SelKind.Slot) return false;
        if (_sel.TrackId == trackId && _sel.Scene == scene) return true;
        return _blockEnd is not null && InBlock(trackId, scene);
    }

    private bool InBlock(int trackId, int scene)
    {
        var cols = BlockCols;
        if (BlockSpan(cols) is not { } b) return false;
        int col = cols.FindIndex(c => c.TrackId == trackId);
        return col >= b.Col0 && col <= b.Col1 && scene >= b.Scene0 && scene <= b.Scene1;
    }

    /// <summary>Spans the block from the selected slot to this one (the same one: no block).</summary>
    internal void SpanBlock(int trackId, int scene)
    {
        if (_sel.Kind != SelKind.Slot || ColumnFor(_sel.TrackId) is not { Kind: ColKind.Track } || ColumnFor(trackId) is not { Kind: ColKind.Track }) return;
        (int, int)? end = (trackId, scene) == (_sel.TrackId, _sel.Scene) ? null : (trackId, scene);
        if (end == _blockEnd) return;
        _blockEnd = end;
        InvalidateAll();
    }

    /// <summary>⇧ and an arrow: the block's free corner moves one slot.</summary>
    private bool StepBlock(SessionStep step)
    {
        var cols = BlockCols;
        var at = _blockEnd ?? (_sel.TrackId, _sel.Scene);
        int col = cols.FindIndex(c => c.TrackId == at.Item1);
        if (_sel.Kind != SelKind.Slot || col < 0) return false;
        int scene = at.Item2;
        switch (step)
        {
            case SessionStep.PrevScene: scene--; break;
            case SessionStep.NextScene: scene++; break;
            case SessionStep.PrevTrack: col--; break;
            default: col++; break;
        }
        SpanBlock(cols[Math.Clamp(col, 0, cols.Count - 1)].TrackId, Math.Clamp(scene, 0, Math.Max(0, _sceneCount - 1)));
        return true;
    }

    // The block's clips, by column place and scene.
    private List<(int Col, int Scene)> BlockClips(List<Column> cols)
    {
        var clips = new List<(int, int)>();
        if (BlockSpan(cols) is { } b)
            for (int c = b.Col0; c <= b.Col1; c++)
                for (int s = b.Scene0; s <= b.Scene1; s++)
                    if (SlotFilled(cols[c].TrackId, s)) clips.Add((c, s));
        return clips;
    }

    private bool TakeBlock(bool cut)
    {
        var cols = BlockCols;
        var clips = BlockClips(cols);
        if (clips.Count == 0) return true;   // an empty block: nothing to take, and nothing for the Arrangement either
        ClipTransfer.TookSlots(Launches.Slots, clips.Select(c => (cols[c.Col].TrackId, c.Scene)).ToArray(), cut);
        Say(Count(clips.Count, cut ? Loc.T("session.cut_clip_paste_to_move") : Loc.T("session.copied_clip"),
            n => cut ? Loc.F("session.block.cut", n) : Loc.F("session.block.copied", n)));
        return true;
    }

    // Several slots on the clipboard: they land as they stood, their top left on the selected slot
    // (or the block's own top left).
    private bool PasteSlots(IReadOnlyList<(int TrackId, int Scene, bool Cut)> held)
    {
        var cols = BlockCols;
        var from = held.Select(h => (Col: cols.FindIndex(c => c.TrackId == h.TrackId), h.Scene, h.Cut)).Where(h => h.Col >= 0).ToList();
        int col = cols.FindIndex(c => c.TrackId == _sel.TrackId);
        if (from.Count == 0 || col < 0) return false;
        int scene = _sel.Scene;
        if (BlockSpan(cols) is { } b) (col, scene) = (b.Col0, b.Scene0);
        var shift = (col - from.Min(h => h.Col), scene - from.Min(h => h.Scene));
        bool move = from.All(h => h.Cut);
        if (!PutBlock(cols, from.Select(h => (h.Col, h.Scene)).ToList(), shift, move)) return true;
        Say(Loc.F("session.block.pasted", from.Count));
        return true;
    }

    /// <summary>Moves or copies clips by so many columns and scenes, as one undo step, then selects
    /// them there. Nothing happens unless every one has a slot of its track's kind to land in.</summary>
    private bool PutBlock(List<Column> cols, List<(int Col, int Scene)> clips, (int Cols, int Scenes) by, bool move, bool ontoEmpty = false)
    {
        bool fits = clips.Count > 0 && clips.All(c =>
            c.Col + by.Cols >= 0 && c.Col + by.Cols < cols.Count && c.Scene + by.Scenes >= 0 && c.Scene + by.Scenes < _sceneCount
            && cols[c.Col].IsInstrument == cols[c.Col + by.Cols].IsInstrument
            && !(ontoEmpty && SlotFilled(cols[c.Col + by.Cols].TrackId, c.Scene + by.Scenes)));
        if (!fits) { Say(ontoEmpty ? Loc.T("session.block.no_room_below") : Loc.T("session.block.does_not_fit")); return false; }
        if (by == (0, 0)) return true;
        bool all = true;
        _engine.History.BeginGroup();
        try
        {
            // Those furthest along the way go first, so none lands on one that has yet to leave.
            foreach (var c in clips.OrderByDescending(c => c.Col * by.Cols + c.Scene * by.Scenes))
            {
                int track = cols[c.Col].TrackId, toTrack = cols[c.Col + by.Cols].TrackId, toScene = c.Scene + by.Scenes;
                all &= MoveOrCopySlot(track, c.Scene, toTrack, toScene, move);
                if (move) ClipTransfer.SlotMoved(Launches.Slots, (track, c.Scene), (toTrack, toScene));
            }
        }
        finally { _engine.History.EndGroup(); }
        SelectSpan(cols, clips.Min(c => c.Col) + by.Cols, clips.Max(c => c.Col) + by.Cols, clips.Min(c => c.Scene) + by.Scenes, clips.Max(c => c.Scene) + by.Scenes);
        return all;
    }

    private void SelectSpan(List<Column> cols, int col0, int col1, int scene0, int scene1)
    {
        Select(new Selection(SelKind.Slot, cols[col0].TrackId, scene0));
        SpanBlock(cols[col1].TrackId, scene1);
    }

    // ⌘D: the block again, right below itself.
    private bool DuplicateBlock()
    {
        var cols = BlockCols;
        var clips = BlockClips(cols);
        if (clips.Count == 0 || BlockSpan(cols) is not { } b) return true;
        if (PutBlock(cols, clips, (0, b.Scene1 - b.Scene0 + 1), move: false, ontoEmpty: true)) Say(Loc.F("session.block.duplicated", clips.Count));
        return true;
    }

    private bool DeleteBlock()
    {
        var cols = BlockCols;
        var clips = BlockClips(cols);
        int gone = 0;
        _engine.History.BeginGroup();
        try
        {
            foreach (var (col, scene) in clips)
                if (_engine.Tracks.FindById(cols[col].TrackId) is { } track && _engine.Session.TryClearSlot(track, scene)) { gone++; RefreshSlot(track.Id, scene); }
        }
        finally { _engine.History.EndGroup(); }
        if (gone > 0) Say(Count(gone, Loc.T("session.deleted_clip"), n => Loc.F("session.block.deleted", n)));
        return true;
    }

    // ---- dragging the block ------------------------------------------------------------------

    // The slot the grabbed clip is held over, as a shift of the whole block.
    private void HoldBlock((int TrackId, int Scene) grabbed, (int TrackId, int Scene)? over)
    {
        var cols = BlockCols;
        (int, int)? shift = over is { } o
            ? (cols.FindIndex(c => c.TrackId == o.TrackId) - cols.FindIndex(c => c.TrackId == grabbed.TrackId), o.Scene - grabbed.Scene) : null;
        if (shift == _blockShift) return;
        _blockShift = shift;
        InvalidateAll();
    }

    private void DropBlock((int Cols, int Scenes) by, bool copy)
    {
        var cols = BlockCols;
        var clips = BlockClips(cols);
        if (PutBlock(cols, clips, by, move: !copy))
            Say(Count(clips.Count, copy ? Loc.T("session.copied_clip") : Loc.T("session.moved_clip"),
                n => copy ? Loc.F("session.block.copied", n) : Loc.F("session.block.moved", n)));
    }

    // A clip of the dragged block would land here.
    private bool BlockLandsOn(int trackId, int scene)
    {
        if (_blockShift is not { } by) return false;
        var cols = BlockCols;
        int col = cols.FindIndex(c => c.TrackId == trackId) - by.Cols;
        return col >= 0 && col < cols.Count && InBlock(cols[col].TrackId, scene - by.Scenes) && SlotFilled(cols[col].TrackId, scene - by.Scenes);
    }

    private static string Count(int n, string one, Func<int, string> many) => n == 1 ? one : many(n);
}
