// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application.Displays;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

// The Nota Basalt card (specs/154): every tab with every kind of source fits, a source is dropped on a
// knob, its depth is dragged, and the menus add, rename and remove.
internal static class BasaltCardChecks
{
    public static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument(InstrumentKind.Basalt);
        var catalog = new FactoryPresetCatalog();
        var refreshers = new List<Action>();
        DeviceCardContext Context() => new(track.Id, refreshers.Add, () => { }, (_, _, _, _) => { }, refreshers.Add, _ => { }, () => 0, _ => { },
            refreshers.Add, () => { }, () => { }, _ => { }, () => { }, targetTrack: track, tracks: engine.Tracks, midi: engine.Midi,
            transport: engine.Transport, audio: engine.Audio, mixer: engine.Mixer, history: engine.History);
        CardProbe Open()
        {
            refreshers.Clear();
            var ctx = Context();
            var card = new InstrumentCardFactory().Resolve(21, true);
            return new CardProbe(card.Build(ctx), card.CardWidth, refreshers, pump);
        }

        var cut = new List<string>();
        foreach (string sound in new[] { "Growl bass", "Wide pluck", "Stepped lead", "Slow pad" })
        {
            string failed = catalog.ApplyInPlace(track, engine.History, new SampleProvenance(engine.Tracks), "basalt/" + sound, -1);
            check(failed.Length == 0, $"Basalt loads {sound} ({failed})");
            using var card = Open();
            string slug = sound.Replace(' ', '-').ToLowerInvariant();
            foreach (string tab in new[] { "Osc", "Filter", "FX" })
            {
                card.ClickText(tab);
                cut.AddRange(card.CutOff().Select(c => $"{sound} {tab}: {c}"));
                card.Capture($"basalt-{slug}-{tab.ToLowerInvariant()}");
            }
            var strip = card.Find<BasaltSourceStrip>()!;
            for (int i = 0; i < 8; i++)
            {
                card.Click(strip, new Point((i + 0.5) * strip.Bounds.Width / 8, 12));
                cut.AddRange(card.CutOff().Select(c => $"{sound} source {i + 1}: {c}"));
                if (i is 0 or 4 or 5 or 6 or 7) card.Capture($"basalt-{slug}-motion-{i + 1}");
            }
        }
        check(cut.Count == 0, $"Nothing on Basalt's card is cut off ({string.Join("; ", cut.Distinct().Take(8))})");

        track.Devices.SetInstrument(21);
        var patch = new BasaltPatch(Context().EditInstrument());   // of the instrument that is there now
        int Routes() { patch.ReadRoutes(); return patch.Routes.Count; }
        using (var card = Open())
        {
            Knob KnobOf(string id) => card.Body.GetVisualDescendants().OfType<BasaltTarget>().Single(t => t.Id == id).GetVisualDescendants().OfType<Knob>().Single();
            Point In(Control c, double x, double y) => c.TranslatePoint(new Point(c.Bounds.Width * x, c.Bounds.Height * y), card.Window)!.Value;
            void Move(Point from, Point to, RawInputModifiers with = RawInputModifiers.None, bool esc = false)
            {
                Thread.Sleep(520);   // or it is a double-click
                card.Window.MouseDown(from, MouseButton.Left, with); pump();
                card.Window.MouseMove(from + (to - from) / 2, with | RawInputModifiers.LeftMouseButton); pump();
                card.Window.MouseMove(to, with | RawInputModifiers.LeftMouseButton); pump();
                if (esc) { card.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); card.Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None); pump(); }
                else card.Capture("basalt-dragging");
                card.Window.MouseUp(to, MouseButton.Left, with);
                card.Refresh();
            }

            card.ClickText("Osc");
            var strip = card.Find<BasaltSourceStrip>()!;
            var shape = KnobOf("o1shape");
            int before = Routes();
            engine.History.Clear();
            Move(In(strip, 4.5 / 8, 0.5), In(shape, 0.5, 0.5), esc: true);
            check(Routes() == before && !engine.History.CanUndo, "Esc drops a dragged source nowhere");
            Move(In(strip, 4.5 / 8, 0.5), In(shape, 0.5, 0.5));
            int target = BasaltRouting.TargetOf("o1shape");
            check(Routes() == before + 1 && patch.To(target).SingleOrDefault() is { Source: BasaltRouting.Move } made && Math.Abs(made.Amount - BasaltTarget.NewDepth) < 0.01
                && shape.Depths.Count == 1, "Move 1 dropped on Shape is connected at +35 % and drawn on the knob");
            card.Capture("basalt-connected");
            Move(In(shape, 0.5, 0.5), In(shape, 0.5, 0.5) - new Vector(0, 40), RawInputModifiers.Alt);
            patch.ReadRoutes();
            check(patch.To(target).Single().Amount > 0.6 && patch.Get("o1shape") == 0, $"Option-drag changes the depth, not the value ({patch.To(target).Single().Amount:0.00}, {patch.Get("o1shape")})");
            engine.History.Undo(); patch.ReadRoutes();
            check(Math.Abs(patch.To(target).Single().Amount - 0.35) < 0.01, "One Undo takes the depth back");
            engine.History.Undo();
            check(Routes() == before && !engine.History.CanUndo, $"and one more the connection ({Routes()}, {engine.History.CanUndo})");
            card.Refresh();
            Move(In(shape, 0.5, 0.5), In(shape, 0.5, 0.5) - new Vector(0, 40));
            check(patch.Get("o1shape") > 0.2 && Routes() == before, "A plain drag moves the value");

            MenuFlyout Menu(Control on)
            {
                var flyout = (MenuFlyout)on.ContextFlyout!;
                Thread.Sleep(520);
                card.Window.MouseDown(In(on, 0.5, 0.5), MouseButton.Right); pump();
                card.Window.MouseUp(In(on, 0.5, 0.5), MouseButton.Right); pump();
                check(flyout.IsOpen, $"A right-click opens the menu of {on.GetType().Name}");
                return flyout;
            }
            MenuItem Item(System.Collections.IEnumerable items, string header) => items.OfType<MenuItem>().Single(m => m.Header as string == header);
            void Choose(MenuFlyout menu, MenuItem item)
            {
                item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)); menu.Hide(); card.Refresh(); patch.ReadRoutes();
            }

            var menu = Menu(shape);
            Choose(menu, Item(Item(menu.Items, "Add source").Items, "Velocity"));
            check(patch.To(target).Count(r => r.Source == BasaltRouting.Velocity) == 1, "The knob's menu adds Velocity");
            menu = Menu(shape);
            Choose(menu, Item(Item(menu.Items, "Velocity").Items, "Remove"));
            check(!patch.To(target).Any(), "and takes it away again");
            check(menu.Items.OfType<MenuItem>().Count(m => m.Header as string == "Reset to default") == 1, "The menu has one Reset to default");

            var macro = card.Body.GetVisualDescendants().OfType<Knob>().First(k => k.FindAncestorOfType<StackPanel>()!.Children.OfType<TextBlock>().Any(t => t.Text == "Macro 1"));
            menu = Menu(macro);
            Choose(menu, Item(Item(menu.Items, "Name").Items, "Growl"));
            check(card.Count("Growl") == 1 && card.Count("Macro 1") == 0 && patch.MacroName(0) == "Growl", "A macro takes its name from the menu");

            card.ClickText("Mono");
            check(patch.Get("mono") == 1, "Mono is a click");
            card.Click(strip, new Point(5.5 / 8 * strip.Bounds.Width, 12));
            card.ClickText("Steps");
            var steps = card.Find<BasaltMoverView>()!;
            engine.History.Clear();
            Move(In(steps, 0.5 / 16, 0.9), In(steps, 3.5 / 16, 0.1));
            check(patch.Get("m2s1") < 0.2 && patch.Get("m2s4") > 0.8, $"Steps are drawn across ({patch.Get("m2s1"):0.00}, {patch.Get("m2s4"):0.00})");
            engine.History.Undo();
            check(!engine.History.CanUndo && patch.Get("m2s4") == patch.Default("m2s4"), "as one Undo step");
            card.ClickText("Phrase");
            int was = patch.Pick("m2p3", 7);
            card.Click(steps, new Point(2.5 / 16 * steps.Bounds.Width, 20));
            check(patch.Pick("m2p3", 7) == (was + 1) % 7, "A click on a phrase step takes the next shape");
            card.Click(strip, new Point(1.5 / 8 * strip.Bounds.Width, 12));
            var env = card.Find<BasaltEnvView>()!;
            float decay = patch.Get("e2d"), sustain = patch.Get("e2s");
            var t = (A: BasaltShapes.Seconds(patch.Get("e2a")), D: BasaltShapes.Seconds(decay), R: BasaltShapes.Seconds(patch.Get("e2r")));
            double x = (t.A + t.D) / (t.A + t.D * 1.2 + t.R + 0.15);
            Move(In(env, x, 0.94), In(env, x + 0.2, 0.5));
            check(patch.Get("e2d") > decay && patch.Get("e2s") > sustain + 0.3, $"The envelope's middle point sets decay and sustain ({patch.Get("e2d"):0.00}, {patch.Get("e2s"):0.00})");
        }
    }
}
