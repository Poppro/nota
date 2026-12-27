// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The right-click menus of the Live-style workspace (docs/LIVE-WORKSPACE.md): each opened with the
// real mouse, its commands run from the menu and taken back with one ⌘Z.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;
using Nota.Presentation;
using ArrangementSection = Nota.Engine.ArrangementSection;

internal sealed class LiveMenuChecks(Action<bool, string> check, Action pump, Action<string> shot, Action<PhysicalKey, RawInputModifiers> press, Window window, Engine engine, Track[] tracks)
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static readonly RawInputModifiers Cmd = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static object? Get(object of, string name) => of.GetType().GetField(name, Any)?.GetValue(of) ?? of.GetType().GetProperty(name, Any)?.GetValue(of);
    private static object? Call(object of, string name, params object[] args) => of.GetType().GetMethod(name, Any)!.Invoke(of, args);

    private List<MenuItem> Open() => window.GetVisualDescendants().OfType<MenuItem>().Where(i => i.IsEffectivelyVisible && i.FindAncestorOfType<MenuFlyoutPresenter>() is not null).ToList();
    private string[] Labels() => Open().Select(i => i.Header as string ?? "").Where(t => t.Length > 0).ToArray();
    private void Close() { press(PhysicalKey.Escape, RawInputModifiers.None); if (Open().Count > 0) press(PhysicalKey.Escape, RawInputModifiers.None); }
    private void Undo() => press(PhysicalKey.Z, Cmd);

    private void RightClick(Point at) { window.MouseMove(at); window.MouseDown(at, MouseButton.Right); window.MouseUp(at, MouseButton.Right); pump(); }

    private void Offers(string menu, params string[] wanted)
    {
        var have = Labels();
        var missing = wanted.Except(have).ToArray();
        check(missing.Length == 0, $"{menu} offers {string.Join(", ", wanted)}" + (missing.Length > 0 ? $" — missing {string.Join(", ", missing)} in [{string.Join(" | ", have)}]" : ""));
    }

    private void Pick(string label)
    {
        var item = Open().FirstOrDefault(i => i.Header as string == label);
        check(item is { IsEffectivelyEnabled: true }, $"“{label}” can be picked");
        item?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Close();
        pump();
    }

    private static string Spans(Track t)
    {
        var spans = new List<(double, double, bool)>();
        for (int i = 0; t.Clips.TryGetSnapshot(i, out var c); i++) spans.Add((c.StartBeat, c.StartBeat + c.LengthBeats, c.IsActive));
        return string.Join(" ", spans.Order().Select(s => $"{s.Item1:0.##}-{s.Item2:0.##}{(s.Item3 ? "" : "off")}"));
    }

    // ---- Arrangement
    internal void Arrangement(ArrangementView view)
    {
        var lanes = (Control)Get(view, "_lanes")!;
        Point At(double beat, int row, double down = 30) => lanes.TranslatePoint(new Point((double)Call(view, "BeatToX", beat)!, (double)Call(view, "RowTop", row)! + down), window)!.Value;
        void Range(double from, double to, int row, int last)
        {
            Point a = At(from, row), b = At(to, last);
            window.MouseDown(a, MouseButton.Left);
            for (int i = 1; i <= 6; i++) window.MouseMove(a + (b - a) * (i / 6.0), RawInputModifiers.LeftMouseButton);
            window.MouseUp(b, MouseButton.Left);
            pump();
        }
        bool Has() => (bool)Get(view, "HasTimeSelection")!;
        engine.Transport.SetSections([new ArrangementSection(0, 8, "A"), new ArrangementSection(8, 16, "B")]);
        view.ReloadSections();
        string[] before = tracks.Select(Spans).ToArray();
        string Sections() => string.Join(" ", engine.Transport.GetSections().Select(s => $"{s.Name}{s.StartBeat:0.##}+{s.LengthBeats:0.##}"));
        string sections = Sections();
        void Back(string what) { Undo(); check(tracks.Select(Spans).SequenceEqual(before) && Sections() == sections, $"⌘Z takes back {what} in one step ({Spans(tracks[0])}; {Sections()})"); }

        Range(5, 11, 0, 1);
        RightClick(At(7, 0));
        Offers("the selected time", "Copy", "Cut", "Paste", "Duplicate", "Insert MIDI clip", "Duplicate time", "Insert silence", "Split at the selection's edges",
            "Crop clips to the selection", "Reverse", "Deactivate", "Loop selection", "Zoom to selection", "Add track", "Grid", "Delete", "Delete time");
        check(Open().First(i => i.Header as string == "Grid").Items.OfType<MenuItem>().Count() > 8, "Grid opens the grid's own list");
        shot("menu-time");
        Pick("Split at the selection's edges");
        check(Spans(tracks[0]).StartsWith("0-5 5-11 11-16"), $"the clips are split at both edges ({Spans(tracks[0])})");
        Back("the split");

        Range(4, 10, 0, 1);
        RightClick(At(6, 0));
        Pick("Crop clips to the selection");
        check(Spans(tracks[0]).StartsWith("4-10 16-") && Spans(tracks[1]).StartsWith("4-10 16-"), $"the clips are trimmed to it, the next ones left ({Spans(tracks[0])})");
        Back("the crop");

        Range(5, 9, 0, 1);
        RightClick(At(8, 0));
        Pick("Deactivate");
        check(Spans(tracks[0]).StartsWith("0-5 5-9off 9-16") && Has(), $"only the selected part goes quiet, and it stays selected ({Spans(tracks[0])})");
        RightClick(At(7.5, 0));
        Offers("a quiet part", "Activate");
        Close();
        Back("deactivating");

        Range(6, 10, 0, 0);
        RightClick(At(9, 0));
        Pick("Loop selection");
        check(Math.Abs(engine.Transport.LoopStart - 6) < 0.01 && Math.Abs(engine.Transport.LoopEnd - 10) < 0.01, "the loop takes the selected time");

        Range(4, 12, 0, 0);
        RightClick(At(5, 0));
        Pick("Delete time");
        check(Spans(tracks[0]).Split(' ').Any(s => s.StartsWith("8-")) && Spans(tracks[4]) != before[4], $"later clips on every track move up ({Spans(tracks[0])}; {Spans(tracks[4])})");
        check(Sections() == "A0+4 B4+12", $"the sections close up with them ({Sections()})");
        Back("deleting time");

        Range(3, 13, 0, 0);
        RightClick(At(10, 0));
        Pick("Delete");
        check(Spans(tracks[0]).StartsWith("0-3 13-16 "), $"Delete leaves the gap ({Spans(tracks[0])})");
        Back("deleting");

        // ---- a clip
        view.Select(-1, -1);
        Call(view, "ClearTimeSelection");
        var late = tracks[2].Clips.GetNotes(0).Select(n => n with { StartBeat = n.StartBeat + 0.05 }).ToArray();
        tracks[2].Clips.SetNotes(0, late);
        view.Refresh(); pump();
        RightClick(At(3, 2));
        Offers("a MIDI clip", "Rename…", "Quantize notes", "Export as a MIDI file…", "Zoom to selection", "Add track", "Grid", "Delete");
        shot("menu-clip");
        Pick("Quantize notes");
        check(tracks[2].Clips.GetNotes(0).All(n => Math.Abs(n.StartBeat - Math.Round(n.StartBeat)) < 1e-6), "its notes go to the grid");
        Undo();
        check(Math.Abs(tracks[2].Clips.GetNotes(0).Min(n => n.StartBeat) - 0.05) < 1e-6, "⌘Z puts them back in one step");
        Undo();
        RightClick(At(6, 4));
        check(!Labels().Contains("Quantize notes") && Labels().Contains("Reverse"), "an audio clip has no notes to quantize");
        Close();

        // ---- the loop ruler, an empty lane
        var ruler = view.GetVisualDescendants().OfType<Control>().First(c => c.IsEffectivelyVisible && c.GetType().Name == "RulerControl");
        RightClick(ruler.TranslatePoint(new Point(300, 6), window)!.Value);
        Offers("the loop ruler", "Loop selection", "Follow playhead", "Grid");
        Close();
        view.Select(-1, -1); pump();
        RightClick(At(9.5, 3));
        Offers("an empty lane", "Paste", "Insert MIDI clip", "Select all clips", "Show or hide automation", "Add track", "Grid");
        check(!Labels().Contains("Delete time"), "with no time selected it deletes none");
        shot("menu-lane");
        Pick("Select all clips");
        check((int)Get(view, "SelectionCount")! == tracks.Sum(t => Spans(t).Split(' ').Length), "Select all clips picks every clip");
        engine.Transport.SetSections([]);
        engine.Transport.SetLoop(false, 0, 16);
        view.ReloadSections();
        view.Select(-1, -1);
        view.Refresh(); pump();
    }

    // ---- Session
    internal void Session(SessionView view)
    {
        object Column(int i) => ((System.Collections.IEnumerable)Get(view, "BlockCols")!).Cast<object>().ElementAt(i);
        Point Mid(Control c) => c.TranslatePoint(new Point(c.Bounds.Width * 0.6, c.Bounds.Height / 2), window)!.Value;
        Control Cell(int t, int s) => (Control)((System.Collections.IList)Get(Column(t), "Cells")!)[s]!;
        int Colour(int t, int s) => engine.Session.TryGetClipProps(tracks[t], s, out var p) ? p.Color : -2;
        void Click(Point at, RawInputModifiers mods = RawInputModifiers.None) { window.MouseDown(at, MouseButton.Left, mods); window.MouseUp(at, MouseButton.Left, mods); pump(); }

        Click(Mid(Cell(0, 0)));
        Click(Mid(Cell(1, 1)), RawInputModifiers.Shift);
        RightClick(Mid(Cell(1, 0)));
        Offers("a clip", "Rename…", "Quantize notes", "Export as a MIDI file…", "Insert scene", "Capture playing clips below", "Delete");
        shot("menu-slot");
        Close();
        check(view.HasBlock, "a right-click in the block keeps the block");
        view.ColourSlots(6);
        check(Colour(0, 0) == 6 && Colour(1, 1) == 6 && Colour(2, 0) != 6, "a colour goes to every clip in the block");
        Undo();
        check(Colour(0, 0) != 6 && Colour(1, 1) != 6, "⌘Z takes the colour back in one step");

        int scenes = engine.Session.SceneCount;
        Click(Mid(Cell(1, 2)));
        RightClick(Mid(Cell(1, 2)));
        Offers("an empty slot", "Insert MIDI clip", "Insert scene", "Capture playing clips below");
        Pick("Insert scene");
        check(engine.Session.SceneCount == scenes + 1, "Insert scene adds one");
        Undo();
        check(engine.Session.SceneCount == scenes, "⌘Z takes the scene back");

        RightClick(Mid((Control)Get(Column(1), "Header")!));
        Offers("a track's title", "Rename…", "Copy", "Cut", "Paste", "Duplicate", "Delete");
        shot("menu-track");
        int count = engine.Tracks.Count;
        Pick("Duplicate");
        check(engine.Tracks.Count == count + 1, "Duplicate copies the track");
        Undo();
        check(engine.Tracks.Count == count, "⌘Z takes the copy back");

        RightClick(new Point(1050, 300));   // right of the last track
        Offers("the Session's empty part", "Insert scene", "Capture playing clips below");
        Close();
        RightClick(Mid(((System.Collections.IList)Get(view, "_sceneCells")!).Cast<Control>().ElementAt(1)));
        Offers("a scene", "Rename…", "Duplicate", "Delete scene");
        shot("menu-scene");
        Close();
        Click(Mid(Cell(0, 0)));
    }

    // ---- the note editor, open on Keys
    internal void Notes()
    {
        var roll = window.GetVisualDescendants().OfType<PianoRollView>().First(r => r.IsEffectivelyVisible);
        var grid = (Control)Get(roll, "_gridControl")!;
        Point At(double beat, int pitch) => grid.TranslatePoint(new Point((double)Call(roll, "BeatToX", beat)!, (double)Call(roll, "PitchY", pitch)! + (double)Get(roll, "RowH")! / 2), window)!.Value;
        grid.Focus(); pump();
        var first = tracks[2].Clips.GetNotes(0).OrderBy(n => n.StartBeat).First();
        double Off() => tracks[2].Clips.GetNotes(0).Max(n => Math.Abs(n.StartBeat - Math.Round(n.StartBeat)));

        RightClick(At(first.StartBeat + 0.2, first.Pitch));
        Offers("a note", "Split note here", "Quantize notes", "Copy", "Cut", "Paste", "Duplicate", "Grid", "Delete");
        shot("menu-note");
        int notes = tracks[2].Clips.GetNotes(0).Length;
        Pick("Delete");
        check(tracks[2].Clips.GetNotes(0).Length == notes - 1, "Delete takes that note");
        Undo();
        check(tracks[2].Clips.GetNotes(0).Length == notes, "⌘Z brings it back");

        RightClick(At(first.StartBeat + 0.75, first.Pitch));
        Offers("the empty note grid", "Paste", "Select all notes", "Quantize all notes", "Grid", "Fold the piano roll", "Fit to notes");
        shot("menu-notes");
        Pick("Select all notes");
        check(((System.Collections.ICollection)Call(roll, "SelectedNotes")!).Count == notes, "Select all notes picks them all");
        // The clip again with every note a little late, and none selected.
        var original = tracks[2].Clips.GetNotes(0);
        tracks[2].Clips.SetNotes(0, original.Select(n => n with { StartBeat = n.StartBeat + 0.05 }).ToArray());
        window.GetType().GetMethod("OpenClipEditor", Any)!.Invoke(window, [tracks[2].Id, 0]);
        pump();
        roll = window.GetVisualDescendants().OfType<PianoRollView>().First(r => r.IsEffectivelyVisible);
        ((Control)Get(roll, "_gridControl")!).Focus(); pump();
        check(Off() > 0.04 && ((System.Collections.ICollection)Call(roll, "SelectedNotes")!).Count == 0, "the notes are late, and none is selected");
        press(PhysicalKey.U, Cmd);
        check(Off() < 1e-6, "⌘U with no note selected quantizes them all");
        Undo();
        check(Off() > 0.04, "⌘Z takes that back in one step");
        tracks[2].Clips.SetNotes(0, original);
        window.GetType().GetMethod("OpenClipEditor", Any)!.Invoke(window, [tracks[2].Id, 0]);
        pump();
    }

    // ---- a device's title bar and a browser row
    internal void DevicesAndBrowser()
    {
        var chain = window.GetVisualDescendants().OfType<DeviceChainView>().First(c => c.IsEffectivelyVisible);
        var title = chain.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && t.Text == "Synth");
        var at = title.TranslatePoint(new Point(4, title.Bounds.Height / 2), window)!.Value;
        RightClick(at);
        Offers("a device not selected yet", "Turn off", "Copy", "Cut", "Paste", "Remove instrument");
        shot("menu-device");
        Pick("Turn off");
        check(tracks[1].Devices.IsAudioEffectBypassed(-1), "Turn off switches the device off");
        RightClick(at);
        Pick("Turn on");
        check(!tracks[1].Devices.IsAudioEffectBypassed(-1), "Turn on switches it on again");
    }

    internal void Browser(ListBox list)
    {
        var row = list.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.IsEffectivelyVisible
            && (i.DataContext as BrowserItem ?? i.Content as BrowserItem)?.Kind is BrowserItemKind.BuiltinInstrument or BrowserItemKind.BuiltinEffect or BrowserItemKind.BuiltinMidiEffect or BrowserItemKind.Preset);
        RightClick(row.TranslatePoint(new Point(40, row.Bounds.Height / 2), window)!.Value);
        Offers("a browser row", "Load");
        shot("menu-browser");
        Close();
    }

    // ---- switched off, Nota's own menus are as they were
    internal void Off(ArrangementView view)
    {
        var lanes = (Control)Get(view, "_lanes")!;
        view.SetTimeSelection(5, 11, 0, 1);
        // Fitted to the window with or without the panel below, the fourth row can lie behind it.
        ((ScrollViewer)Get(view, "_scroller")!).Offset = new Vector(0, (double)Call(view, "RowTop", 3)!);
        pump();
        RightClick(lanes.TranslatePoint(new Point((double)Call(view, "BeatToX", 20.5)!, (double)Call(view, "RowTop", 3)! + 12), window)!.Value);
        var labels = Labels();
        check(labels.Contains("Paste") && !labels.Contains("Grid") && !labels.Contains("Select all clips"), $"switched off, a lane has Nota's own menu ({string.Join(" | ", labels)})");
        Close();
        Call(view, "ClearTimeSelection");
    }
}
