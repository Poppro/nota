// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Nota.App;

// Nota Attic's card (specs/153): L and S fit the 260-high card, a press on a stage opens its panel,
// a stage that is off is greyed but still editable, and the tape stops only while the button is held.
internal static partial class DeviceTabsChecks
{
    private static void CheckAttic(DeviceCardContext ctx, int index, List<Action> refreshers, Action<bool, string> check, Action pump, string theme)
    {
        const int age = 0, warble = 4, wow = 5, dropouts = 19, stop = 23;
        var devices = ctx.Devices!;
        void Set(int slot, float value) => devices.SetAudioEffectParameter(index, slot, value);
        float Get(int slot) => devices.GetAudioEffectParameter(index, slot);
        string[] stages = ["Warble", "Dust", "Sampler", "Dropouts", "Room", "Tone"];
        string[][] panels = [["Flutter", "Speed", "Uneven", "Stereo"], ["Hiss", "Hum", "Duck"], ["Bits", "Rate"], ["Often", "Length", "Tape Stop"], ["Size", "Dark"], ["Highs", "Lows", "Bump"]];
        foreach (bool mini in new[] { false, true })
        {
            string size = $"{theme} Attic {(mini ? "S" : "L")}";
            Set(age, 100); Set(warble, 1); Set(wow, 45); Set(dropouts, 0);
            using var card = new CardProbe(new AtticDeviceBody(), ctx, index, mini, refreshers, pump);
            card.Capture($"{theme}-attic-{(mini ? "S" : "L")}");
            var graph = card.Find<AtticGraph>();
            check(graph is not null && stages.All(s => card.Count(s) >= 1) && card.Count("Age") == 1 && card.Count("Wow") == 1 && card.Count("Close") == 1 && card.Count("Dry/wet") == 1,
                $"{size} shows the tape, the six stages, Age, Wow, Close and Dry/wet");
            var cut = card.CutOff();
            check(cut.Count == 0, $"{size} fits the card{(cut.Count > 0 ? " (cut off: " + string.Join(", ", cut) + ")" : "")}");
            if (graph is null) continue;

            double before = Enumerable.Range(0, 200).Max(i => Math.Abs(graph.CentsAt(i / 199.0)));
            Set(age, 200);
            card.Refresh();
            double after = Enumerable.Range(0, 200).Max(i => Math.Abs(graph.CentsAt(i / 199.0)));
            check(before > 5 && after > before * 1.8, $"{size} the pitch line follows Age ({before:0} to {after:0} cents)");
            card.Flip("Warble");
            check(Get(warble) == 0 && graph.CentsAt(0.3) == 0, $"{size} the Warble switch flattens the line");
            card.Flip("Warble");
            if (mini) continue;

            var wrong = new List<string>();
            for (int i = 0; i < stages.Length; i++)
            {
                var name = card.SwitchText(stages[i]);
                card.Click(name, new Point(name.Bounds.Width / 2, name.Bounds.Height + 20)); // the stage's body, not its switch
                if (panels[i].Any(p => card.Count(p) != 1) || panels.Where((_, k) => k != i).SelectMany(p => p).Any(p => card.Count(p) > 0) || card.CutOff().Count > 0)
                    wrong.Add(stages[i] + (card.CutOff() is { Count: > 0 } c ? " cut off " + string.Join(", ", c) : ""));
                card.Capture($"{theme}-attic-L-{stages[i]}");
            }
            check(wrong.Count == 0, $"{size} a press on a stage opens its panel ({string.Join(", ", wrong)})");

            var dropName = card.SwitchText("Dropouts");
            card.Click(dropName, new Point(dropName.Bounds.Width / 2, dropName.Bounds.Height + 20));
            var hold = card.Find<HoldButton>();
            check(hold is not null, $"{size} Dropouts has the tape stop");
            if (hold is null) continue;
            var at = hold.TranslatePoint(new Point(10, 8), card.Window)!.Value;
            card.Window.MouseDown(at, MouseButton.Left);
            card.Refresh();
            bool down = Get(stop) == 1;
            card.Window.MouseUp(at, MouseButton.Left);
            card.Refresh();
            check(down && Get(stop) == 0, $"{size} the tape stops only while the button is held");
        }
        ctx.SetEffectMini(index, false);
    }
}
