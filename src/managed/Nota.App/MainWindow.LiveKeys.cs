// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the Live-style workspace's keys do (docs/LIVE-WORKSPACE.md) where Nota had no command
// yet: switching Session ↔ Arrangement, zoom to the selection and back, draw mode, solo / arm /
// activate, and the computer keyboard as a switch. They are ordinary commands without a default
// key: the palette offers them in every workspace, and any key can be given to them.

using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nota.Application;
using Nota.Application.Editing.EditTools;
using Nota.Application.Input;
using Nota.Application.Localization;
using Nota.Application.Palette;
using Nota.App.Input;
using Nota.Presentation.OnScreenController;
using Nota.Engine;

namespace Nota.App;

public partial class MainWindow
{
    private const double KeyZoomStep = 1.25;

    private void BindLiveCommands(System.Action<string, System.Action> bind)
    {
        bind("view.toggleMain", () => SetView(_session?.IsVisible == true ? MainView.Arrangement : MainView.Session));
        bind("view.searchBrowser", () => { Browser.IsVisible = true; Browser.FocusSearch(); });
        bind("view.zoomIn", () => ZoomFocused(KeyZoomStep));
        bind("view.zoomOut", () => ZoomFocused(1 / KeyZoomStep));
        bind("view.zoomSelection", () => { if (!Timeline.ZoomToSelection()) Say(Loc.T("main.live.nothing_to_zoom")); });
        bind("view.zoomBack", () => Timeline.ZoomBack());
        bind("view.fitWidth", () => Timeline.FitWidth());
        bind("view.fitHeight", () => Timeline.FitHeight());
        bind("view.typingKeyboard", ToggleTypingKeyboard);
        bind("transport.goToStart", GoToStart);
        bind("edit.rename", RenameSelected);
        bind("edit.insertMidiClip", InsertMidiClip);
        bind("edit.drawMode", ToggleDrawMode);
        bind("track.solo", () => FlipSelectedTracks(t => t.IsSoloed, (track, on) => track.SetSolo(on)));
        bind("track.arm", ArmSelectedTracks);
        bind("track.activate1", () => ActivateTrackAt(0));
        bind("track.activate2", () => ActivateTrackAt(1));
        bind("track.activate3", () => ActivateTrackAt(2));
        bind("track.activate4", () => ActivateTrackAt(3));
        bind("track.activate5", () => ActivateTrackAt(4));
        bind("track.activate6", () => ActivateTrackAt(5));
        bind("track.activate7", () => ActivateTrackAt(6));
        bind("track.activate8", () => ActivateTrackAt(7));
    }

    private void Say(string text) { if (_vm is not null) _vm.StatusText = text; }

    // ---- view ----------------------------------------------------------------------------

    // + and − act on the note editor while its grid has the keyboard, else on the arrangement.
    private void ZoomFocused(double factor)
    {
        if (_editorRoll is { GridFocused: true } roll) roll.ZoomAtCentre(factor);
        else if (ArrangementShown) Timeline.ZoomAtCentre(factor);
    }

    private void GoToStart()
    {
        Engine.Transport.Seek(0);
        ShowPlayhead();
    }

    // ---- the computer keyboard -------------------------------------------------------------

    private TypingKeyboard Typing => _vm is { } vm ? LiveWorkspace.KeyboardOf(vm.Settings.Current) : TypingKeyboard.Always;

    private void ToggleTypingKeyboard()
    {
        if (_vm is null) return;
        TypedNotes.ReleaseAll(NoteHand.Key);   // a note held through the switch would never hear its key-up
        var now = LiveWorkspace.ToggleKeyboard(_vm.Settings.Current);
        _vm.Settings.Save();
        Keys.Bindings.Reload();   // whether the notes share their letters with commands depends on it
        Say(now == TypingKeyboard.On ? Loc.T("main.live.keyboard_on") : Loc.T("main.live.keyboard_off"));
    }

    private void OnToggleTypingKeyboard(object? sender, RoutedEventArgs e) => _commands.Run("view.typingKeyboard");

    private void SyncTypingKeyboard()
    {
        var k = Typing;
        TypingKeysBtn.IsVisible = k != TypingKeyboard.Always;
        TypingKeysBtn.IsChecked = k == TypingKeyboard.On;
        RequestTransportFit();
    }

    // Switched on, the note map comes before every command and view: that is what the switch is for.
    // Runs in the tunnel phase, so a letter plays wherever the keyboard focus is — text fields aside,
    // which the caller has let go already.
    private bool TakesTypedNote(KeyEventArgs e)
    {
        if (Typing != TypingKeyboard.On) return false;
        if (Keys.NoteIndex(e) is int note and >= 0)
        {
            if (_heldKeys.Press(e.Key)) TypedNotes.KeyDown(new(NoteHand.Key, (int)e.Key), note);
            return true;
        }
        return TakesTypedShift(e);
    }

    private bool TakesTypedShift(KeyEventArgs e)
    {
        if (Keys.Which(e, "notes.octaveDown", "notes.octaveUp", "notes.velocityDown", "notes.velocityUp") is not { } typing) return false;
        if (!_heldKeys.Press(e.Key)) return true;
        switch (typing)
        {
            case "notes.octaveDown": ShiftTypingOctave(-1); break;
            case "notes.octaveUp": ShiftTypingOctave(+1); break;
            case "notes.velocityDown": ShiftTypingVelocity(-10); break;
            default: ShiftTypingVelocity(+10); break;
        }
        return true;
    }

    // ---- editing ---------------------------------------------------------------------------

    // The Session's selected clip or scene; in the Arrangement the selected clip, else the track.
    private void RenameSelected()
    {
        if (_session?.IsVisible == true) { if (!_session.RenameSelection() && !_session.RenameSelectedTrack()) Say(Loc.T("main.live.nothing_to_rename")); return; }
        if (!_trackHeadersFocused && Timeline.RenameSelectedClip()) return;
        if (!Timeline.RenameSelectedTrack()) Say(Loc.T("main.live.nothing_to_rename"));
    }

    private void InsertMidiClip()
    {
        bool done = _session?.IsVisible == true ? _session.InsertMidiClipAtSelection() : Timeline.InsertMidiClipAtSelection();
        if (done && _session?.IsVisible != true) _session?.Refresh();
        Say(done ? Loc.T("main.live.inserted_clip") : Loc.T("main.live.pick_midi_track"));
    }

    private EditTool _toolBeforeDraw = EditTool.Select;

    // B: the pencil and back to the tool before it, in both clip editors.
    private void ToggleDrawMode()
    {
        var tools = ClipToolPrefs.State;
        bool on = tools.Primary != EditTool.Draw;
        if (on) _toolBeforeDraw = tools.Primary;
        tools.SetPrimary(on ? EditTool.Draw : _toolBeforeDraw == EditTool.Draw ? EditTool.Select : _toolBeforeDraw);
        Say(on ? Loc.T("main.live.draw_on") : Loc.T("main.live.draw_off"));
    }

    // ---- tracks ----------------------------------------------------------------------------

    private List<Track> KeyTracks()
    {
        IEnumerable<int> ids;
        if (_session?.IsVisible == true) ids = _session.CurrentSelection is { Kind: not SessionView.SelKind.Scene } sel ? [sel.TrackId] : [];
        else ids = Timeline.SelectedTrackIds() is { Count: > 0 } many ? many : [Timeline.SelectedTrackId];
        return ids.Where(id => id > 0).Select(id => Engine.Tracks.FindById(id)).OfType<Track>().ToList();
    }

    // One state for the whole selection: on, unless every track is on already.
    private void FlipSelectedTracks(System.Func<TrackSnapshot, bool> read, System.Action<Track, bool> write)
    {
        var tracks = KeyTracks();
        if (tracks.Count == 0) { Say(Loc.T("main.live.pick_track")); return; }
        bool on = !tracks.All(t => t.TryGetSnapshot(out var s) && read(s));
        foreach (var t in tracks) write(t, on);
        AfterMixKey();
    }

    private void ArmSelectedTracks()
    {
        var tracks = KeyTracks().Where(t => t.TryGetSnapshot(out var s) && s.Kind is TrackKind.Instrument or TrackKind.Audio).ToList();
        if (tracks.Count == 0) { Say(Loc.T("main.live.pick_track")); return; }
        bool on = !tracks.All(t => t.TryGetSnapshot(out var s) && s.IsArmed);
        for (int i = 0; i < tracks.Count; i++)
            TrackArming.Set(Engine.Tracks, Engine.Recorder, tracks[i].Id, on, additive: i > 0);
        AfterMixKey();
    }

    // F1–F8: the first eight tracks, left to right in the Session and top to bottom here.
    private void ActivateTrackAt(int place)
    {
        var tracks = Engine.Tracks;
        for (int i = 0, seen = 0; i < tracks.Count; i++)
        {
            if (!tracks.TryGetSnapshot(i, out var t) || t.Kind == TrackKind.Return || seen++ != place) continue;
            tracks.FindById(t.Id)?.SetMute(!t.IsMuted);
            AfterMixKey();
            return;
        }
    }

    private void AfterMixKey()
    {
        Timeline.Refresh();
        if (_session?.IsVisible == true) _session.UpdateStates();
    }
}
