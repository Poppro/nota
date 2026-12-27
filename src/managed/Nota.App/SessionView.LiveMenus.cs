// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Session's right-click menus in the Live-style workspace (docs/LIVE-WORKSPACE.md): what they
// add to Nota's own. A track's menu is the Arrangement's, so both views offer the same.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class SessionView
{
    /// <summary>The Arrangement's menu for a track; null for one it has no row for.</summary>
    internal Func<Control, int, MenuFlyout?>? TrackMenu;

    private Control[] SceneItems() =>
    [
        MenuKit.Item(Loc.T("commands.insert_scene"), GlyphKind.Plus, () => InsertSceneAtSelection(), MenuKit.Bound("session.insertScene")),
        MenuKit.Item(Loc.T("session.grid.capture_playing_clips_below"), GlyphKind.Copy, CaptureScene),
    ];

    private void AddLiveSlotItems(MenuFlyout menu, Track track, int scene, bool filled, bool midi)
    {
        if (!_live) return;
        if (!filled) { MenuKit.AddGroups(menu.Items, SceneItems()); return; }
        menu.FlyoutPresenterClasses.Add("rows");
        var session = _engine.Session;
        int colour = session.TryGetClipProps(track, scene, out var props) ? props.Color : -1;
        var notes = new List<Control>();
        if (midi)
        {
            notes.Add(MenuKit.Item(Loc.T("live_menu.quantize_notes"), GlyphKind.Snap, () => QuantizeSlots()));
            notes.Add(MenuKit.Item(Loc.T("live_menu.export_midi"), GlyphKind.Midi, () => _ = LiveMenus.SaveMidi(this, session.GetClipName(track, scene),
                session.GetNotes(track, scene), session.GetSlotLength(track, scene), _engine.Transport.Bpm, Say)));
        }
        LiveMenus.AddAboveLast(menu, [MenuKit.ColourGrid(colour, ColourSlots)], notes, SceneItems());
    }

    private void AddLiveSceneItems(MenuFlyout menu, int scene)
    {
        if (!_live) return;
        menu.FlyoutPresenterClasses.Add("rows");
        int colour = _engine.Session.TryGetSceneProps(scene, out var props) ? props.Color : -1;
        LiveMenus.AddAboveLast(menu, [MenuKit.ColourGrid(colour, pick =>
        {
            if (!_engine.Session.TryGetSceneProps(scene, out var now)) return;
            _engine.Session.SetSceneProps(scene, now with { Color = pick });
            Refresh();
        })]);
    }

    /// <summary>Every clip the selection holds takes this colour (−1: its track's), in one step.</summary>
    internal void ColourSlots(int colour) => EditSlots((track, scene) =>
    {
        if (!_engine.Session.TryGetClipProps(track, scene, out var props) || props.Color == colour) return false;
        _engine.Session.SetClipProps(track, scene, props with { Color = colour });
        return true;
    });

    /// <summary>Puts the selected MIDI clips' notes on the Quantize grid, in one step.</summary>
    internal bool QuantizeSlots()
    {
        int done = EditSlots((track, scene) =>
        {
            if (!track.TryGetSnapshot(out var info) || info.Kind != TrackKind.Instrument) return false;
            if (LiveMenus.Quantized(_engine.Session.GetNotes(track, scene), _engine.Session.GetSlotLength(track, scene), Meter.BeatsPerBar) is not { } notes) return false;
            _engine.Session.SetNotes(track, scene, notes);
            return true;
        });
        Say(done > 0 ? Loc.T("main.commands.quantized_notes") : Loc.T("live_menu.already_quantized"));
        return done > 0;
    }

    private int EditSlots(Func<Track, int, bool> edit)
    {
        int done = 0;
        _engine.History.BeginGroup();
        try
        {
            foreach (var slot in SelectedSlots())
                if (_engine.Tracks.FindById(slot.TrackId) is { } track && edit(track, slot.Index)) done++;
        }
        finally { _engine.History.EndGroup(); }
        if (done > 0) Refresh();
        return done;
    }
}
