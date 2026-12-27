// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Zooming with a trackpad and the wheel in the Live-style workspace (docs/LIVE-WORKSPACE.md), in the
// real window: the pinch goes in where the macOS backend puts it, so hit testing and routing are real.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;
using Nota.App;

internal static class TrackpadZoomChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static readonly RawInputModifiers Cmd = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static object? Get(object of, string name)
    {
        for (var t = of.GetType(); t is not null; t = t.BaseType)   // a window's PlatformImpl hides its base's
        {
            if (t.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field) return field.GetValue(of);
            if (t.GetProperty(name, Any | BindingFlags.DeclaredOnly) is { } property) return property.GetValue(of);
        }
        return null;
    }

    /// <summary>A pinch as a trackpad reports it: a run of small steps. Spreading is positive.</summary>
    internal static void Pinch(Window window, Action pump, Point at, double amount, RawInputModifiers mods = RawInputModifiers.None)
    {
        var impl = Get(window, "PlatformImpl")!;
        var input = (Action<RawInputEventArgs>)Get(impl, "Input")!;
        window.MouseMove(at, mods);
        for (int i = 0; i < 10; i++)
            input((RawInputEventArgs)Activator.CreateInstance(typeof(RawPointerGestureEventArgs), Any, null,   // its constructor is Avalonia's own
                [Get(impl, "MouseDevice"), (ulong)Environment.TickCount64, Get(impl, "InputRoot"), RawPointerEventType.Magnify, at, new Vector(amount / 10, amount / 10), mods], null)!);
        pump();
    }

    // Track heights move over 120 ms on a timer, which only a running message loop fires: step it here.
    private static void Settle(ArrangementView view, Action pump)
    {
        for (int i = 0; i < 100 && Get(view, "_trackZoomTimer") is not null; i++)
        {
            typeof(ArrangementView).GetMethod("AnimateTrackZoom", Any)!.Invoke(view, null);
            pump();
        }
    }

    internal static void Arrangement(Action<bool, string> check, Action pump, Action<PhysicalKey, RawInputModifiers> press, Window window, ArrangementView view)
    {
        object? Call(string name, params object[] args) => typeof(ArrangementView).GetMethod(name, Any)!.Invoke(view, args);
        var lanes = (Control)Get(view, "_lanes")!;
        double Ppb() => (double)Get(Get(view, "_viewport")!, "PixelsPerBeat")!;
        double Beat(Point p) => (double)Call("XToBeat", window.TranslatePoint(p, lanes)!.Value.X)!;
        double Row() => (double)Call("RowTop", 2)! - (double)Call("RowTop", 1)!;
        double start = Ppb();
        void Back() { Call("ApplyOverviewView", start, 0.0); pump(); }
        var at = lanes.TranslatePoint(new Point(lanes.Bounds.Width * 0.3, (double)Call("RowTop", 1)! + 25), window)!.Value;

        double beat = Beat(at);
        Pinch(window, pump, at, 0.5);
        check(Ppb() > start * 1.4, $"spreading two fingers over a track zooms in ({start:0.0} → {Ppb():0.0})");
        check(Math.Abs(Beat(at) - beat) < 0.05, $"around the pointer (beat {beat:0.00} → {Beat(at):0.00})");
        double near = Ppb();
        Pinch(window, pump, at, -0.4);
        check(Ppb() < near * 0.75, $"pinching them together zooms out ({near:0.0} → {Ppb():0.0})");
        Back();

        foreach (var (field, what) in new[] { ("_overview", "the overview"), ("_ruler", "the ruler"), ("_headers", "the track headers") })
        {
            var c = (Control)Get(view, field)!;
            Pinch(window, pump, c.TranslatePoint(new Point(c.Bounds.Width * 0.4, Math.Min(c.Bounds.Height / 2, 30)), window)!.Value, 0.5);
            check(Ppb() > start * 1.4, $"so does a pinch over {what} ({start:0.0} → {Ppb():0.0})");
            Back();
        }

        window.MouseWheel(at, new Vector(0, 1), Cmd);
        pump();
        check(Ppb() > start * 1.2, $"⌘ and a scroll zooms in ({start:0.0} → {Ppb():0.0})");
        Back();
        press(PhysicalKey.Equal, RawInputModifiers.Shift);
        check(Ppb() > start * 1.2, $"+ zooms in when it is typed with ⇧ ({start:0.0} → {Ppb():0.0})");
        Back();
        press(PhysicalKey.NumPadAdd, RawInputModifiers.None);
        check(Ppb() > start * 1.2, $"and on the number pad ({start:0.0} → {Ppb():0.0})");
        Back();

        double low = Row();
        Pinch(window, pump, at, 0.5, RawInputModifiers.Alt);
        Settle(view, pump);
        double high = Row();
        check(high > low * 1.3 && Math.Abs(Ppb() - start) < 1e-6, $"⌥ and a pinch makes the tracks higher, not the time wider ({low:0} → {high:0})");
        window.MouseWheel(at, new Vector(0, -2), RawInputModifiers.Alt);
        Settle(view, pump);
        check(Row() < high * 0.8, $"⌥ and a scroll makes them lower ({high:0} → {Row():0})");
        double kept = Row();
        window.MouseWheel(at, new Vector(0, -1), RawInputModifiers.None);
        Settle(view, pump);
        check(Math.Abs(Row() - kept) < 0.5 && Math.Abs(Ppb() - start) < 1e-6, "a plain scroll zooms nothing");
        Call("SetAllTrackHeights", low);
        pump();
    }

    internal static void Notes(Action<bool, string> check, Action pump, Window window)
    {
        var roll = window.GetVisualDescendants().OfType<PianoRollView>().First(r => r.IsEffectivelyVisible);
        var grid = (Control)Get(roll, "_gridControl")!;
        var body = (ScrollViewer)Get(roll, "_bodyScroll")!;
        var offset = body.Offset;
        double scroll = (double)Get(roll, "_scrollBeats")!;
        double Ppb() => (double)Get(roll, "PixelsPerBeat")!;
        double RowH() => (double)Get(roll, "RowH")!;
        var at = body.TranslatePoint(new Point(body.Bounds.Width * 0.4, body.Bounds.Height / 2), window)!.Value;
        double Beat() => (double)roll.GetType().GetMethod("XToBeat", Any)!.Invoke(roll, [window.TranslatePoint(at, grid)!.Value.X])!;
        double time = Ppb(), rows = RowH(), beat = Beat();
        Pinch(window, pump, at, 0.5);
        check(Ppb() > time * 1.4 && RowH() == rows && Math.Abs(Beat() - beat) < 0.05, $"a pinch over the notes zooms time around the pointer ({time:0.0} → {Ppb():0.0})");
        double plain = Ppb();
        roll.SetOverlay(new Border { Background = Avalonia.Media.Brushes.Transparent });   // where the envelopes lie
        pump();
        Pinch(window, pump, at, -0.4);
        check(Ppb() < plain * 0.75, "and over the envelopes drawn on top of them");
        roll.SetOverlay(null);
        pump();
        double wide = Ppb();
        Pinch(window, pump, at, 0.4, RawInputModifiers.Alt);
        check(RowH() > rows * 1.2 && Ppb() == wide, $"⌥ and a pinch still zooms the rows ({rows:0.0} → {RowH():0.0})");
        roll.GetType().GetMethod("SetRowHeightAt", Any)!.Invoke(roll, [rows, 0.0]);   // and back as it was
        roll.GetType().GetMethod("ZoomAt", Any)!.Invoke(roll, [time / Ppb(), 0.0]);
        roll.GetType().GetMethod("ScrollByBeats", Any)!.Invoke(roll, [scroll - (double)Get(roll, "_scrollBeats")!]);
        pump();
        body.Offset = offset;
        pump();
    }

    internal static void Audio(Action<bool, string> check, Action pump, Window window)
    {
        var editor = window.GetVisualDescendants().OfType<AudioClipEditorView>().First(r => r.IsEffectivelyVisible);
        var wave = editor.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "WaveformView");
        double Zoom() => (double)Get(wave, "_zoom")!;
        double before = Zoom();
        Pinch(window, pump, wave.TranslatePoint(new Point(wave.Bounds.Width * 0.4, wave.Bounds.Height / 2), window)!.Value, 0.5);
        check(Zoom() > before * 1.4, $"a pinch over the waveform zooms it ({before:0.0} → {Zoom():0.0})");
        Pinch(window, pump, wave.TranslatePoint(new Point(wave.Bounds.Width * 0.4, wave.Bounds.Height / 2), window)!.Value, -0.9);
        check(Zoom() < before * 1.1, "and back out");
    }
}
