// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Selecting by drag in the Live-style workspace (docs/LIVE-WORKSPACE.md), with the real mouse in
// the real window: time across tracks in the Arrangement, a block of slots in the Session, and
// what the editing keys then do to them.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

internal static class LiveSelectionChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static readonly RawInputModifiers Cmd = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static void Drag(Window window, Action pump, Point from, Point to, RawInputModifiers mods = RawInputModifiers.None)
    {
        window.MouseDown(from, MouseButton.Left, mods);
        for (int i = 1; i <= 6; i++) window.MouseMove(from + (to - from) * (i / 6.0), mods | RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left, mods);
        pump();
    }

    private static void Click(Window window, Action pump, Point at, RawInputModifiers mods = RawInputModifiers.None)
    {
        window.MouseDown(at, MouseButton.Left, mods);
        window.MouseUp(at, MouseButton.Left, mods);
        pump();
    }

    // ---- Arrangement: Drums, Bass, Keys, Lead and Vox, where Lead is empty up to beat 16.
    internal static void Arrangement(Action<bool, string> check, Action pump, Action<string> shot, Action<PhysicalKey, RawInputModifiers> press,
        Window window, ArrangementView view, Engine engine, Track[] tracks)
    {
        object? Get(string name) => typeof(ArrangementView).GetField(name, Any)?.GetValue(view) ?? typeof(ArrangementView).GetProperty(name, Any)?.GetValue(view);
        object? Call(string name, params object[] args) => typeof(ArrangementView).GetMethod(name, Any)!.Invoke(view, args);
        var lanes = (Control)Get("_lanes")!;
        Point At(double beat, int row, double down) => lanes.TranslatePoint(new Point((double)Call("BeatToX", beat)!, (double)Call("RowTop", row)! + down), window)!.Value;
        (double Start, double End, int Lo, int Hi) Range() => ((double)Get("_timeSelStart")!, (double)Get("_timeSelEnd")!, (int)Get("_timeSelRowLo")!, (int)Get("_timeSelRowHi")!);
        bool Has() => (bool)Get("HasTimeSelection")!;
        int Selected() => (int)Get("SelectionCount")!;
        double Start(Track t, int clip) => t.Clips.TryGetSnapshot(clip, out var c) ? c.StartBeat : -1;
        bool Covers(Track t, double beat)
        {
            for (int i = 0; t.Clips.TryGetSnapshot(i, out var c); i++) if (beat >= c.StartBeat && beat < c.StartBeat + c.LengthBeats) return true;
            return false;
        }

        engine.Transport.Stop();
        engine.RenderOffline(new float[1024], 512, 48000);   // Stop goes back to the start with the next block
        Drag(window, pump, At(4, 3, 30), At(8, 3, 30));
        var r = Range();
        check(Has() && Math.Abs(r.Start - 4) < 0.01 && Math.Abs(r.End - 8) < 0.01 && r is { Lo: 3, Hi: 3 },
            $"a drag on an empty lane selects its time ({r.Start:0.##}–{r.End:0.##}, rows {r.Lo}–{r.Hi})");
        engine.RenderOffline(new float[1024], 512, 48000);
        check(Math.Abs(engine.Transport.PositionBeats - 4) < 0.05 && (int)Get("SelTrackId")! == tracks[3].Id, $"play starts from it, and its track is selected ({engine.Transport.PositionBeats:0.##}, {Get("SelTrackId")} of {tracks[3].Id})");

        Drag(window, pump, At(8, 0, 30), At(12, 2, 30));
        r = Range();
        check(Has() && Selected() == 0 && Math.Abs(r.Start - 8) < 0.01 && Math.Abs(r.End - 12) < 0.01 && r is { Lo: 0, Hi: 2 } && Start(tracks[0], 0) == 0,
            "a drag from inside a clip selects time over three tracks, and moves nothing");
        shot("arrangement-time-selection");
        press(PhysicalKey.Delete, RawInputModifiers.None);
        check(!Covers(tracks[0], 10) && !Covers(tracks[2], 10) && Covers(tracks[0], 7) && Covers(tracks[0], 13), "Delete clears that time on those tracks alone");
        press(PhysicalKey.Z, Cmd);
        check(Covers(tracks[0], 10) && Covers(tracks[2], 10), "⌘Z brings it back in one step");

        Drag(window, pump, At(4, 3, 30), At(8, 3, 30));
        Click(window, pump, At(12, 4, 30), RawInputModifiers.Shift);
        r = Range();
        check(Has() && Math.Abs(r.Start - 4) < 0.01 && Math.Abs(r.End - 12) < 0.01 && r is { Lo: 3, Hi: 4 }, $"⇧-click reaches further ({r.Start:0.##}–{r.End:0.##}, rows {r.Lo}–{r.Hi})");

        Drag(window, pump, At(8, 0, 6), At(12, 0, 6));
        check(!Has() && Enumerable.Range(0, 3).Any(i => Math.Abs(Start(tracks[0], i) - 4) < 0.01), "a drag on a clip's title bar moves the clip");
        press(PhysicalKey.Z, Cmd);
        check(Start(tracks[0], 0) == 0, "⌘Z puts it back");

        Drag(window, pump, At(1, 3, 30), At(3, 1, 30), RawInputModifiers.Shift);
        check(!Has() && Selected() == 2, $"⇧ and a drag picks the whole clips it crosses ({Selected()})");
        Click(window, pump, At(6, 1, 30));
        check(!Has() && Selected() == 1, "a click in a clip still picks the clip");
        Click(window, pump, At(6, 3, 30));
        check(!Has() && Selected() == 0 && (int)Get("SelTrackId")! == tracks[3].Id, "a click on an empty lane picks its track");

        // ---- Insert MIDI clip takes the selected time
        string Spans(Track t)
        {
            var spans = new List<(double, double)>();
            for (int i = 0; t.Clips.TryGetSnapshot(i, out var c); i++) spans.Add((c.StartBeat, c.StartBeat + c.LengthBeats));
            return string.Join(" ", spans.Order().Select(s => $"{s.Item1:0.##}-{s.Item2:0.##}"));
        }
        string[] before = tracks.Select(Spans).ToArray();
        bool AsBefore() => tracks.Select(Spans).SequenceEqual(before);
        MenuItem? Item(string text) => window.GetVisualDescendants().Concat(TopLevel.GetTopLevel(view)!.GetVisualDescendants()).OfType<MenuItem>().FirstOrDefault(i => i.IsEffectivelyVisible && i.Header as string == text);
        void RightClick(Point at) { window.MouseDown(at, MouseButton.Right); window.MouseUp(at, MouseButton.Right); pump(); }

        Drag(window, pump, At(9, 3, 30), At(14, 3, 30));   // away from the click above: a press there would be a double-click
        press(PhysicalKey.M, Cmd | RawInputModifiers.Shift);
        check(Spans(tracks[3]).StartsWith("9-14 ") && Selected() == 1 && !Has(), $"⇧⌘M fills the selected time, off the bar lines too ({Spans(tracks[3])})");
        press(PhysicalKey.Z, Cmd);
        check(AsBefore(), "⌘Z takes the new clip back in one step");

        Drag(window, pump, At(10, 0, 30), At(20, 0, 30));
        RightClick(At(12, 0, 30));
        var insert = Item("Insert MIDI clip");
        check(insert is not null && Has(), "a right-click on a clip in the selection offers it, and keeps the selection");
        shot("arrangement-insert-menu");
        insert?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        press(PhysicalKey.Escape, RawInputModifiers.None);
        check(Spans(tracks[0]) == "0-10 10-20 20-32 32-48", $"it takes the selected time from the clips there ({Spans(tracks[0])})");
        shot("arrangement-inserted");
        press(PhysicalKey.Z, Cmd);
        check(AsBefore(), "⌘Z brings those clips back in one step");

        Drag(window, pump, At(17, 2, 30), At(22, 4, 30));
        press(PhysicalKey.M, Cmd | RawInputModifiers.Shift);
        check(Spans(tracks[2]).Contains("17-22") && Spans(tracks[3]).Contains("17-22") && Spans(tracks[4]) == before[4] && Selected() == 2,
            "over several tracks each MIDI track gets one, and an audio track is left alone");
        press(PhysicalKey.Z, Cmd);
        check(AsBefore(), "⌘Z takes them all back in one step");

        RightClick(At(6, 3, 30));
        Item("Insert MIDI clip")?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        press(PhysicalKey.Escape, RawInputModifiers.None);
        check(Spans(tracks[3]).StartsWith("4-8 "), $"with no selection it is a bar where you clicked ({Spans(tracks[3])})");
        press(PhysicalKey.Z, Cmd);
        check(AsBefore(), "⌘Z takes that back");
    }

    // ---- Session: each track has six clips but one (LiveWorkspaceChecks.Project).
    internal static void Session(Action<bool, string> check, Action pump, Action<string> shot, Action<PhysicalKey, RawInputModifiers> press,
        Window window, SessionView view, Engine engine, Track[] tracks)
    {
        var slotAt = typeof(SessionView).GetMethod("BlockClips", Any)!;
        var blockCols = typeof(SessionView).GetProperty("BlockCols", Any)!;
        Point At(int track, int scene)
        {
            var cols = ((System.Collections.IEnumerable)blockCols.GetValue(view)!).Cast<object>().ToList();
            var cells = (System.Collections.IList)(cols[track].GetType().GetProperty("Cells", Any)?.GetValue(cols[track]) ?? cols[track].GetType().GetField("Cells", Any)!.GetValue(cols[track])!);
            var cell = (Control)cells[scene]!;
            return cell.TranslatePoint(new Point(cell.Bounds.Width * 0.6, cell.Bounds.Height / 2), window)!.Value;
        }
        bool Filled(int t, int s) => engine.Session.GetSlotState(tracks[t], s) != SlotState.Empty;
        string Name(int t, int s) => Filled(t, s) ? engine.Session.GetClipName(tracks[t], s) : "";
        int Count() => ((System.Collections.ICollection)slotAt.Invoke(view, [blockCols.GetValue(view)])!).Count;
        string All() => string.Join("|", Enumerable.Range(0, 4).Select(t => string.Join(",", Enumerable.Range(0, 8).Select(s => Name(t, s)))));

        view.Focusable = true; view.Focus(); pump();
        string before = All();
        Drag(window, pump, At(1, 2), At(2, 4));
        check(view.HasBlock && Count() == 5, $"a drag from an empty slot selects the slots it crosses ({Count()} clips)");
        shot("session-block");
        press(PhysicalKey.D, Cmd);
        check(Name(1, 6) == Name(1, 3) && Name(2, 5) == Name(2, 2) && Name(2, 7) == Name(2, 4), "⌘D puts the block again right below itself");
        press(PhysicalKey.Z, Cmd);
        check(All() == before, "⌘Z takes the copies back in one step");
        Click(window, pump, At(0, 0));
        Click(window, pump, At(0, 1), RawInputModifiers.Shift);
        press(PhysicalKey.D, Cmd);
        check(All() == before, "⌘D covers no clip below when there is no room");
        Drag(window, pump, At(1, 2), At(2, 4));
        press(PhysicalKey.Delete, RawInputModifiers.None);
        check(!Filled(1, 3) && !Filled(2, 2) && !Filled(2, 4) && Filled(1, 1) && Filled(0, 3), "Delete clears every clip in the block and no other");
        press(PhysicalKey.Z, Cmd);
        check(All() == before, "⌘Z brings them back in one step");

        Click(window, pump, At(0, 0));
        check(!view.HasBlock, "a click ends the block");
        Click(window, pump, At(1, 1), RawInputModifiers.Shift);
        check(view.HasBlock && Count() == 4, "⇧-click selects up to there");
        press(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        check(Count() == 5, $"⇧→ takes one more track in ({Count()})");
        press(PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        press(PhysicalKey.C, Cmd);
        Click(window, pump, At(0, 6));
        press(PhysicalKey.V, Cmd);
        check(Name(0, 6) == Name(0, 0) && Name(1, 7) == Name(1, 1) && Name(0, 7) == Name(0, 1) && Filled(0, 0), "⌘C and ⌘V put the block down as it stood");
        press(PhysicalKey.Z, Cmd);
        check(All() == before, "⌘Z takes the paste back in one step");

        Click(window, pump, At(0, 0));
        Click(window, pump, At(0, 1), RawInputModifiers.Shift);
        string a = Name(0, 0), b = Name(0, 1), c = Name(0, 2);
        press(PhysicalKey.X, Cmd);
        Click(window, pump, At(0, 1));
        press(PhysicalKey.V, Cmd);
        check(!Filled(0, 0) && Name(0, 1) == a && Name(0, 2) == b, "a cut block moves, also onto its own place");
        press(PhysicalKey.Z, Cmd);
        check(All() == before && Name(0, 2) == c, "⌘Z undoes the move in one step");

        Click(window, pump, At(0, 0));
        Click(window, pump, At(1, 1), RawInputModifiers.Shift);
        Drag(window, pump, At(0, 0), At(0, 6));
        check(!Filled(0, 0) && !Filled(1, 1) && Name(0, 6) == a && Name(1, 7).Length > 0 && view.HasBlock, "dragging one of its clips moves the whole block");
        press(PhysicalKey.Z, Cmd);
        check(All() == before, "⌘Z puts the block back");
        Click(window, pump, At(0, 0));
        Click(window, pump, At(1, 1), RawInputModifiers.Shift);
        Drag(window, pump, At(1, 0), At(4, 0));
        check(All() == before, "a block never lands half: MIDI clips do not go onto an audio track");
        Click(window, pump, At(1, 1));
        check(!view.HasBlock, "a click on one of its clips picks that clip");
    }
}
