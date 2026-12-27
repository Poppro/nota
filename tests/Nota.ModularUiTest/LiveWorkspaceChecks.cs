// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Live-style workspace (docs/LIVE-WORKSPACE.md) in the real main window: a first run starts
// in it, its keys do what a Live user's hands expect, the Session puts the scenes in the Master's
// column, and switching it off gives Nota's own layout and keys back. --shots <folder> keeps
// pictures of each state.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing.EditTools;
using Nota.Application.Input;
using Nota.Engine;
using Nota.Presentation;

internal static class LiveWorkspaceChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    private static readonly RawInputModifiers Cmd = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    internal static int Run(Action<bool, string> check, Action pump, string? shots)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }

        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var settings = vm.Settings;
        Check(settings.IsFirstRun && LiveWorkspace.IsOn(settings.Current), "a first run starts in the Live-style workspace");
        Check(NotaThemeService.Look == Look.Live && NotaThemeService.WornTheme?.Id == LiveWorkspace.DarkTheme,
            $"the first frame wears the Live look, dark ({NotaThemeService.Look}, {NotaThemeService.WornTheme?.Id})");

        var engine = vm.Engine;
        engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm, Width = 1500, Height = 920 };
        window.Show();
        window.Activate();
        pump();
        var tracks = Project(engine);
        window.FindControl<ArrangementView>("Timeline")!.Refresh();
        pump();

        void Shot(string name)
        {
            pump();
            if (shots is null) return;
            Directory.CreateDirectory(shots);
            window.CaptureRenderedFrame()?.Save(Path.Combine(shots, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        void Press(PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None)
        {
            window.KeyPressQwerty(key, mods);
            window.KeyReleaseQwerty(key, mods);
            pump();
        }
        T Field<T>(object of, string name) => (T)of.GetType().GetField(name, Any)!.GetValue(of)!;
        TrackSnapshot Snap(Track t) => t.TryGetSnapshot(out var s) ? s : default;

        var timeline = window.FindControl<ArrangementView>("Timeline")!;
        SessionView? Session() => window.GetVisualDescendants().OfType<SessionView>().FirstOrDefault(v => v.IsEffectivelyVisible);
        void Focus(Control c) { c.Focusable = true; c.Focus(); pump(); }

        var menus = new LiveMenuChecks(Check, pump, Shot, Press, window, engine, tracks);

        // ---- views
        Shot("arrangement");
        Focus(timeline);
        Press(PhysicalKey.Tab);
        var session = Session();
        Check(session is not null && !timeline.IsEffectivelyVisible, "Tab shows the Session");
        Shot("session");
        if (session is null) return ran;
        SessionLayout(Check, session, engine);
        LiveSelectionChecks.Session(Check, pump, Shot, Press, window, session, engine, tracks);
        menus.Session(session);
        engine.Session.LaunchSlot(tracks[0], 0, 1f);
        engine.Session.LaunchSlot(tracks[2], 1, 1f);
        for (int i = 0; i < 300; i++) engine.RenderOffline(new float[1024], 512, 48000);
        engine.Session.LaunchSlot(tracks[1], 1, 1f);
        session.UpdateStates();
        Shot("session-playing");
        Check(engine.Session.GetPlayingSlot(tracks[0]) == 0, "a launched clip plays");
        int extra = engine.Tracks.Count;
        for (int i = 0; i < 8; i++) engine.Tracks.AddInstrument().Name = "Extra " + i;
        session.Refresh();
        Shot("session-many");
        Pinned(Check, session, window);
        while (engine.Tracks.Count > extra) engine.Tracks.Remove(engine.Tracks.FindById(LastTrack(engine))!);
        engine.Transport.Stop();
        Press(PhysicalKey.Tab);
        Check(Session() is null && timeline.IsEffectivelyVisible, "Tab goes back to the Arrangement");

        // ---- track keys
        Focus(timeline);
        Press(PhysicalKey.F2);
        Check(Snap(tracks[1]).IsMuted && !Snap(tracks[0]).IsMuted, "F2 switches the second track off");
        Press(PhysicalKey.F2);
        Check(!Snap(tracks[1]).IsMuted, "F2 again switches it on");
        timeline.Select(tracks[2].Id, -1);
        pump();
        Press(PhysicalKey.S);
        Check(Snap(tracks[2]).IsSoloed, "S solos the selected track");
        Press(PhysicalKey.S);
        Check(!Snap(tracks[2]).IsSoloed, "S again ends the solo");
        Press(PhysicalKey.C);
        Check(Snap(tracks[2]).IsArmed, "C arms it");
        Press(PhysicalKey.C);
        Check(!Snap(tracks[2]).IsArmed, "C again disarms it");
        int count = engine.Tracks.Count;
        Press(PhysicalKey.T, Cmd);
        Check(engine.Tracks.Count == count + 1, "⌘T adds a track");
        Press(PhysicalKey.Z, Cmd);
        Check(engine.Tracks.Count == count, "⌘Z takes it back");

        // ---- draw mode, automation, zoom
        Focus(timeline);
        var tool = ClipToolPrefs.State.Primary;
        Press(PhysicalKey.B);
        Check(ClipToolPrefs.State.Primary == EditTool.Draw, "B picks the pencil");
        Press(PhysicalKey.B);
        Check(ClipToolPrefs.State.Primary == tool, "B again brings the tool before it back");
        double ppb = Ppb(timeline);
        Press(PhysicalKey.Equal);
        Check(Ppb(timeline) > ppb, "+ zooms in");
        Press(PhysicalKey.Minus);
        Check(Math.Abs(Ppb(timeline) - ppb) < ppb * 0.01, "− zooms back out");
        timeline.Select(tracks[0].Id, 0);
        pump();
        Press(PhysicalKey.Z);
        double close = Ppb(timeline);
        Check(close > ppb * 1.2, $"Z zooms to the selected clip ({ppb:0.0} → {close:0.0})");
        Shot("arrangement-zoomed");
        Press(PhysicalKey.X);
        Check(Math.Abs(Ppb(timeline) - ppb) < 0.01, "X goes back");
        Press(PhysicalKey.H);
        Shot("arrangement-fit-height");
        TrackpadZoomChecks.Arrangement(Check, pump, Press, window, timeline);

        // ---- track headers: folded to one row and open again, wired as Nota's own
        void Fold(int i) { timeline.GetType().GetMethod("FoldRow", Any)!.Invoke(timeline, [tracks[i].Id]); pump(); }
        double RowH(int i) => ((ValueTuple<Border, TextBlock, bool, Border, Avalonia.Media.IBrush>)Field<System.Collections.IDictionary>(timeline, "_headerCards")[tracks[i].Id]!).Item1.Bounds.Height;
        double open = RowH(1);
        Fold(1); Fold(2); Fold(3);
        Check(Math.Abs(RowH(1) - 19) < 0.6 && open > 30, $"a folded track is one low row ({open:0} → {RowH(1):0})");
        Shot("arrangement-folded");
        Fold(1); Fold(2); Fold(3);
        Check(Math.Abs(RowH(1) - open) < 0.6, "opened again it is as high as before");
        LiveSelectionChecks.Arrangement(Check, pump, Shot, Press, window, timeline, engine, tracks);
        menus.Arrangement(timeline);
        var volume = (MiniFader)Field<System.Collections.IDictionary>(timeline, "_volFaders")[tracks[1].Id]!;
        engine.Tracks.FindById(tracks[1].Id)!.SetVolume(0.5f);
        timeline.UpdateMeters();
        Check(Math.Abs(volume.Value - 0.5) < 0.01, "its volume box follows the mixer");
        engine.Tracks.FindById(tracks[1].Id)!.SetVolume(1f);

        // ---- the computer keyboard
        var held = Field<object>(window, "_heldKeys");
        Check(LiveWorkspace.KeyboardOf(settings.Current) == TypingKeyboard.Off, "the computer keyboard starts switched off");
        Press(PhysicalKey.M);
        var keysButton = window.FindControl<Control>("TypingKeysBtn")!;
        Check(LiveWorkspace.KeyboardOf(settings.Current) == TypingKeyboard.On && keysButton is Avalonia.Controls.Primitives.ToggleButton { IsVisible: true, IsChecked: true },
            "M switches it on, and its button lights");
        Press(PhysicalKey.S);
        Check(!Snap(tracks[0]).IsSoloed && !Snap(tracks[2]).IsSoloed, "while it is on, S plays a note and solos nothing");
        Press(PhysicalKey.M);
        Check(LiveWorkspace.KeyboardOf(settings.Current) == TypingKeyboard.Off, "M switches it off again");
        _ = held;

        // ---- a picked browser row
        var list = window.FindControl<BrowserView>("Browser")!.GetVisualDescendants().OfType<ListBox>().First(l => l.Classes.Contains("browser") && l.ItemCount > 3);
        list.SelectedIndex = 3;
        pump();
        var row = list.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.IsSelected);
        var inks = row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => ((Avalonia.Media.ISolidColorBrush)t.Foreground!).Color).ToList();
        Check(inks.Count > 0 && inks.All(c => c.R < 90 && c.G < 90 && c.B < 90), $"a picked browser row is dark text on pale blue ({string.Join(", ", inks)})");
        Shot("browser-picked");
        list.SelectedIndex = -1;
        menus.Browser(list);

        // ---- search, detail
        Press(PhysicalKey.F, Cmd);
        var search = Field<TextBox>(window.FindControl<BrowserView>("Browser")!, "_search");
        Check(search.IsFocused, "⌘F puts the keyboard in the browser's search");
        window.KeyTextInput("s");
        pump();
        Press(PhysicalKey.S);
        Check(!Snap(tracks[0]).IsSoloed, "a letter typed there stays text");
        search.Text = "";
        Focus(timeline);

        var detail = window.FindControl<Control>("DetailPanel")!;
        bool shown = detail.IsVisible;
        Press(PhysicalKey.L, Cmd | RawInputModifiers.Alt);
        Check(detail.IsVisible != shown, "⌥⌘L folds and unfolds the clip and device panel");
        if (!detail.IsVisible) Press(PhysicalKey.L, Cmd | RawInputModifiers.Alt);
        Shot("arrangement-detail");
        window.GetType().GetMethod("OpenClipEditor", Any)!.Invoke(window, [tracks[2].Id, 0]);
        Shot("clip-midi");
        TrackpadZoomChecks.Notes(Check, pump, window);
        menus.Notes();
        window.GetType().GetMethod("OpenAudioClipEditor", Any)!.Invoke(window, [tracks[4].Id, 0]);
        Shot("clip-audio");
        TrackpadZoomChecks.Audio(Check, pump, window);
        window.GetType().GetMethod("ShowDevices", Any)!.Invoke(window, [tracks[1].Id, true, false]);
        pump();
        menus.DevicesAndBrowser();

        // ---- insert
        timeline.Select(tracks[1].Id, -1);
        engine.Transport.Seek(40);
        pump();
        int clips = Clips(tracks[1]);
        Press(PhysicalKey.M, Cmd | RawInputModifiers.Shift);
        Check(Clips(tracks[1]) == clips + 1, "⌘⇧M puts a MIDI clip on the selected track");
        engine.RenderOffline(new float[1024], 512, 48000);   // a seek lands with the next block
        double at = engine.Transport.PositionBeats;
        Press(PhysicalKey.Home);
        engine.RenderOffline(new float[1024], 512, 48000);
        Check(at > 30 && engine.Transport.PositionBeats < 0.1, $"Home goes to the start (from {at:0.0} to {engine.Transport.PositionBeats:0.00})");

        // ---- both themes, and the page the switch is on
        foreach (var (theme, name) in new[] { (LiveWorkspace.DarkTheme, "dark"), (LiveWorkspace.LightTheme, "light") })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, LiveWorkspace.DarkTheme, LiveWorkspace.LightTheme));
            Check(NotaThemeService.WornTheme?.Id == theme, $"the {name} theme is worn");
            Shot("arrangement-" + name);
            Press(PhysicalKey.Tab);
            Shot("session-" + name);
            Press(PhysicalKey.Tab);
        }

        // ---- off and on
        var transport = window.FindControl<Grid>("TransportGrid")!;
        int consoleLive = Grid.GetColumn(window.FindControl<Control>("ConsoleGroup")!);
        var left = (Nota.Presentation.ToolbarPart[])typeof(MainWindow).GetField("LiveLeavesOut", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        Check(left.Except(Nota.Presentation.ToolbarOverflow.Entries(0, left)).Any() == false, "what the Live bar leaves out is in its ⋯ menu");
        var bar = window.FindControl<Control>("TransportBar")!;
        double lowBar = bar.Bounds.Height;
        LiveWorkspaceSwitch.Set(settings, false);
        pump();
        Check(bar.Bounds.Height > lowBar && window.FindControl<Control>("SnapChip")!.IsVisible,
            "switched off, the control bar has its height and the snap grid again");
        Check(!LiveWorkspace.IsOn(settings.Current) && NotaThemeService.Look == Look.New
              && Grid.GetColumn(window.FindControl<Control>("ConsoleGroup")!) == 1 && consoleLive == 3 && !keysButton.IsVisible,
            "switched off, the look and the transport are Nota's own");
        Focus(timeline);
        Press(PhysicalKey.S);
        Check(!Snap(tracks[0]).IsSoloed && !Snap(tracks[1]).IsSoloed, "and S is a note again");
        Shot("off");
        menus.Off(timeline);
        LiveWorkspaceSwitch.Set(settings, true);
        pump();
        Check(LiveWorkspace.IsOn(settings.Current) && Grid.GetColumn(window.FindControl<Control>("ConsoleGroup")!) == 3, "switched on again, it is all back");
        _ = transport;
        return ran;
    }

    private static void SessionLayout(Action<bool, string> check, SessionView view, Engine engine)
    {
        T Get<T>(object of, string name) => (T)of.GetType().GetField(name, Any)!.GetValue(of)!;
        var scenes = Get<System.Collections.IList>(view, "_sceneCells").Cast<Control>().ToList();
        var cells = Get<StackPanel>(view, "_cellsRow");
        check(scenes.Count == engine.Session.SceneCount && scenes.All(s => ReferenceEquals(s.Parent, cells.Children[^1])),
            $"the scenes stand in the last column, the Master's ({scenes.Count} scenes)");
        check(scenes.All(s => Math.Abs(s.Bounds.Height - 18) < 0.6), "a scene is one low row");
        var faders = view.GetVisualDescendants().OfType<VFader>().Count();
        check(faders >= engine.Tracks.Count, $"every strip has an upright fader ({faders} for {engine.Tracks.Count} tracks)");
    }

    // More tracks than fit: the scenes stay at the right edge, wherever the tracks are scrolled to.
    private static void Pinned(Action<bool, string> check, SessionView view, Window window)
    {
        var scroll = (ScrollViewer)view.GetType().GetField("_outerScroll", Any)!.GetValue(view)!;
        var scene = ((System.Collections.IList)view.GetType().GetField("_sceneCells", Any)!.GetValue(view)!).Cast<Control>().First();
        double Right() => scene.TranslatePoint(new Point(scene.Bounds.Width, 0), scroll)!.Value.X;
        double start = Right();
        scroll.Offset = new Vector(120, 0);
        window.UpdateLayout();
        double moved = Right();
        check(scroll.Extent.Width > scroll.Viewport.Width + 120 && start <= scroll.Viewport.Width && start > scroll.Viewport.Width - 20 && Math.Abs(moved - start) < 1,
            $"with more tracks than fit the scenes stay at the right edge ({start:0} and {moved:0} of {scroll.Viewport.Width:0})");
        scroll.Offset = default;
    }

    private static double Ppb(ArrangementView v)
    {
        var vp = v.GetType().GetField("_viewport", Any)!.GetValue(v)!;
        return (double)vp.GetType().GetProperty("PixelsPerBeat", Any)!.GetValue(vp)!;
    }

    private static int LastTrack(Engine engine)
    {
        for (int i = engine.Tracks.Count - 1; i >= 0; i--)
            if (engine.Tracks.TryGetSnapshot(i, out var t) && engine.Tracks.FindById(t.Id)!.Name.StartsWith("Extra")) return t.Id;
        return -1;
    }

    // Six seconds of plucked notes, so an audio clip has a waveform to show.
    private static string Phrase()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-live-{Environment.ProcessId}.wav");
        if (File.Exists(path)) return path;
        const int rate = 44100, n = rate * 6;
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)rate, note = t % 0.5;
            w.Write((short)(26000 * Math.Exp(-5 * note) * (0.4 + 0.6 * Math.Abs(Math.Sin(t))) * Math.Sin(2 * Math.PI * (220 + 55 * Math.Floor(t * 2) % 4) * t)));
        }
        return path;
    }

    private static int Clips(Track t) { int n = 0; while (t.Clips.TryGetSnapshot(n, out _)) n++; return n; }

    // Five tracks and a Return with clips in both views: enough to see the layout at work.
    private static Track[] Project(Engine engine)
    {
        while (engine.Tracks.Count > 0 && engine.Tracks.TryGetSnapshot(0, out var old)) engine.Tracks.Remove(engine.Tracks.FindById(old.Id)!);
        string[] names = ["Drums", "Bass", "Keys", "Lead", "Vox"];
        var made = new Track[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            var t = made[i] = i == 4 ? engine.Tracks.AddAudio() : engine.Tracks.AddInstrument();
            t.Name = names[i];
            t.ColorIndex = i * 2;
            if (i == 4) { t.Clips.AddAudio(Phrase(), 4); t.Clips.AddAudio(Phrase(), 24); continue; }
            for (int c = 0; c < 3; c++)
            {
                if ((i + c) % 4 == 3) continue;
                var notes = Enumerable.Range(0, 16).Select(n => new MidiNote(48 + i * 5 + n * 7 % 12, n, 0.5, 0.8f)).ToArray();
                t.Clips.SetNotes(t.Clips.AddMidi(c * 16, 16), notes);
            }
            for (int s = 0; s < 6; s++)
            {
                if ((i * 2 + s) % 5 == 4) continue;
                engine.Session.AddMidiClip(t, s);
                engine.Session.SetClipName(t, s, $"{names[i]} {(char)('A' + s)}");
            }
        }
        engine.Tracks.AddReturn();
        engine.Session.SetSceneName(0, "Intro");
        engine.Session.SetSceneName(1, "Verse");
        engine.Session.SetSceneName(2, "Chorus");
        return made;
    }
}
