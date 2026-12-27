// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application.Instruments;

// Nota Delay's time knobs when synced: they turn over every note value from 1/64 to 1/2, show the
// value a saved project holds, and the graph's handle reaches the fast values too.
internal static partial class DeviceTabsChecks
{
    private static void CheckDelay(DeviceCardContext ctx, int index, List<Action> refreshers, Action<bool, string> check, Action pump, string theme)
    {
        const int sync = 0, divL = 3, divR = 4, link = 5;
        var devices = ctx.Devices!;
        void Set(int slot, float value) => devices.SetAudioEffectParameter(index, slot, value);
        string Note(int slot) => DelayDivisions.Names[DelayDivisions.Index(devices.GetAudioEffectParameter(index, slot))];
        foreach (bool mini in new[] { false, true })
        {
            string size = $"{theme} Delay {(mini ? "S" : "L")}";
            Set(sync, 1); Set(link, 0); Set(divL, 2f / 7); Set(divR, 0.714f);
            using var card = new CardProbe(new DelayDeviceBody(), ctx, index, mini, refreshers, pump);
            check(card.Count("1/8") >= 1 && card.Count("1/4") >= 1, $"{size} shows the values an older project saved (1/8 and 1/4)");

            Knob Time(string note) => card.Body.GetVisualDescendants().OfType<Knob>()
                .First(k => k.IsEffectivelyVisible && k.Format?.Invoke(k.Value) == note);
            var cutBefore = card.CutOff();
            // One long drag: down to the end, then all the way up, a pixel at a time.
            var left = Time("1/8");
            var at = left.TranslatePoint(new Point(left.Bounds.Width / 2, left.Bounds.Height / 2), card.Window)!.Value;
            var reach = new List<string>();
            card.Window.MouseDown(at, MouseButton.Left);
            for (int y = 0; y <= 200; y++) card.Window.MouseMove(at + new Vector(0, y));
            string low = Note(divL);
            for (int y = 200; y >= -200; y--) { card.Window.MouseMove(at + new Vector(0, y)); if (reach.LastOrDefault() != Note(divL)) reach.Add(Note(divL)); }
            card.Window.MouseUp(at + new Vector(0, -200), MouseButton.Left);
            card.Refresh();
            check(low == "1/64" && reach.SequenceEqual(DelayDivisions.Names) && Note(divR) == "1/4",
                $"{size} L time turns through every value from 1/64 to 1/2 and leaves R ({string.Join(" ", reach)}; R {Note(divR)})");

            Set(divL, DelayDivisions.Value(2)); Set(divR, DelayDivisions.Value(2));
            card.Refresh();
            var cut = card.CutOff();
            check(card.Count("1/32") == 2 && cut.SequenceEqual(cutBefore), $"{size} shows 1/32 on both knobs in the same layout{(cut.SequenceEqual(cutBefore) ? "" : " (cut off: " + string.Join(", ", cut) + ")")}");
            card.Capture($"{theme}-delay-{(mini ? "S" : "L")}-32");

            // The first echo's handle: 1/32 sits an eighth of a beat into a half-bar window.
            Set(divL, DelayDivisions.Value(2)); Set(link, 1);
            card.Refresh();
            var taps = card.Find<DelayTaps>()!;
            double span = taps.Bounds.Width - 32;
            card.Drag(taps, new Point(22 + span * 0.125 / 2, taps.Bounds.Height / 2 - 12), new Vector(span * (0.25 - 0.125) / 2, 0));
            check(Note(divL) == "1/16", $"{size} dragging the first echo out from 1/32 reaches 1/16 ({Note(divL)})");
        }
        Set(link, 0);
        ctx.SetEffectMini(index, false);
    }
}
