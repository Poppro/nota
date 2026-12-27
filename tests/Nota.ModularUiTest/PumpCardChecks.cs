// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Nota.App;

// Nota Pump's card (specs/152): L and S fit the 260-high card, a curve is one click, a drag on the
// graph moves Slope, and the controls that only work with Audio are inactive in Beat.
internal static partial class DeviceTabsChecks
{
    private static void CheckPump(DeviceCardContext ctx, int index, List<Action> refreshers, Action<bool, string> check, Action pump, string theme)
    {
        const int mix = 0, curve = 1, slope = 2, length = 3, trigger = 4, lows = 7;
        var devices = ctx.Devices!;
        void Set(int slot, float value) => devices.SetAudioEffectParameter(index, slot, value);
        float Get(int slot) => devices.GetAudioEffectParameter(index, slot);
        foreach (bool mini in new[] { false, true })
        {
            string size = $"{theme} Pump {(mini ? "S" : "L")}";
            Set(mix, 100); Set(curve, 0); Set(slope, 0); Set(length, 1); Set(trigger, 0); Set(lows, 0);
            using var card = new CardProbe(new PumpDeviceBody(), ctx, index, mini, refreshers, pump);
            card.Capture($"{theme}-pump-{(mini ? "S" : "L")}");
            var graph = card.Find<PumpGraph>();
            var picker = card.Find<PumpCurvePicker>();
            check(graph is not null && picker is not null && card.Count("Slope") == 1 && card.Count("Dry/wet") == 1 && card.Count("1/4") == 1,
                $"{size} shows the graph, the curves, Slope, Length and Dry/wet once each");
            var cut = card.CutOff();
            check(cut.Count == 0, $"{size} fits the card{(cut.Count > 0 ? " (cut off: " + string.Join(", ", cut) + ")" : "")}");
            if (graph is null || picker is null) continue;

            check(graph.GainAt(0.01) < 0.05 && graph.GainAt(0.9) > 0.95, $"{size} draws the curve before anything plays");
            card.Click(picker, picker.Cell(13).Center);
            check(Get(curve) == 13 && picker.Selected == 13, $"{size} picks a curve with one click");
            card.Drag(graph, new Point(graph.Bounds.Width / 2, graph.Bounds.Height / 2), new Vector(0, -28));
            check(Get(slope) is > 30 and < 50, $"{size} dragging the graph up raises Slope ({Get(slope):0})");
            card.ClickText("1/2");
            check(Get(length) == 2, $"{size} picks a Length");
            if (mini) continue;

            bool Dim(string caption) => card.Texts().First(t => t.Text == caption).Foreground == NotaPalette.TextDisabled;
            check(Dim("Sensitivity") && Dim("Source") && Dim("Split"), $"{size} greys out Source, Sensitivity and Split in Beat with Lows only off");
            card.ClickText("Audio");
            Set(lows, 1);
            card.Refresh();
            check(Get(trigger) == 1 && !Dim("Sensitivity") && !Dim("Source") && !Dim("Split"), $"{size} Audio and Lows only bring them back");
            card.Capture($"{theme}-pump-L-audio");
        }
        ctx.SetEffectMini(index, false);
    }
}
