// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — built-in Nota Basalt editor (instrument kind 21, specs/154): a wavetable synth
// built around modulation, 700 × 260.
//
//   Wheels 52   pitch bend and mod wheel.
//   Centre      Osc     three wavetable oscillators and the cross oscillator that bends, rings or
//                       moves one of them.
//               Filter  two filters, the path between them, noise and feedback.
//               Motion  the one source that is open: an envelope, or a mover (LFO, 16 steps, a phrase).
//               FX      two inserts, two spaces and the EQ.
//               Under every tab the eight sources: drag one onto a knob, click one to open it.
//   Rail 186    Poly / Mono, eight named macros, unison, detune, glide and the volume.
//
// The accent is the value itself, teal what moves it. BasaltRouteViews.cs holds the routing by hand,
// BasaltViews.cs the graphs, BasaltPatch.cs the parameters by id.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Displays;
using Nota.Application.Localization;
using Nota.Presentation.Devices;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class BasaltInstrumentCard : IInstrumentCard
{
    public bool BodyOnly => true;
    public string Subtitle => Loc.T("device.basalt.subtitle");
    public double CardWidth => 700;

    private const double WheelsW = 52, RailW = 186;
    private const int MotionTab = 2, ScopeSize = 66, ScopeSources = 4, ScopeTargets = 25;

    private static readonly string[] Tables = ["Edge", "Throat", "Glass", "Reed", "Grit"];
    private static readonly string[] Modes = ["Bend", "Sync", "Formant"];
    private static readonly string[] Filters = ["Low 24", "Low 12", "Band", "High", "Notch"];
    private static readonly string[] Inserts = ["Off", "Drive", "Crush", "Fold"];
    private static readonly string[] Spaces = ["Off", "Room", "Echo", "Chorus"];
    private static readonly string[] Kinds = ["LFO", "Steps", "Phrase"];
    private static readonly string[] Rates = ["1/16", "1/8", "1/4", "1/2", "1/1"];
    private static readonly string[] Voices = ["Poly", "Mono"];

    private sealed class ViewState { public int Tab, Source = 4; }
    private static readonly CardState<ViewState> Views = new();

    // ---- read-outs -------------------------------------------------------------------------
    private static string Pct(float v) => NotaNum.Pct(v);
    private static string Hz(float v) => NotaNum.Hz(BasaltShapes.CutoffHz(v));
    private static string Time(float v) => NotaNum.Time(BasaltShapes.Seconds(v));
    private static string Db(float v) => NotaNum.Db(BasaltShapes.EqDb(v), signed: true);
    private static string Cents(float v) => NotaNum.Unit(v * 50, "0", "ct");
    private static string Into(float v) => v < 0.03f ? "Series" : v > 0.97f ? "Side" : Pct(v);
    private static string Out(float v) => v < 0.03f ? "1" : v > 0.97f ? "2" : Pct(v);
    private static string Cross(float v) => BasaltShapes.CrossRatio(v) is var r and >= 1 ? NotaNum.F($"×{r:0}") : "×½";
    private static double Semi(float v) => Math.Round(v * 48) - 24;

    public Control Build(DeviceCardContext ctx)
    {
        var edit = ctx.EditInstrument();
        var patch = new BasaltPatch(edit);
        var view = Views.At(edit.Place);
        var follow = new List<Action>();
        var targets = new List<BasaltTarget>();
        var scope = new float[ScopeSize];
        Action showSource = () => { };
        int shown = 0;

        void Refresh()
        {
            patch.ReadRoutes();
            foreach (var f in follow) f();
            if (shown == patch.RoutesVersion) return;
            shown = patch.RoutesVersion;
            foreach (var t in targets) t.Refresh();
        }

        // ---- builders ----------------------------------------------------------------------
        static T At<T>(T c, int column, int row = 0) where T : Control { Grid.SetColumn(c, column); Grid.SetRow(c, row); return c; }
        static TextBlock Title(string text) => new()
        {
            Text = NotaText.Label(text), FontSize = NotaType.DeviceSection, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        T Bound<T>(T control, string id) where T : Control { edit.BindLearn(control, patch.Index(id), patch.Name(id)); return control; }

        // What a source can be dropped on, when the parameter is one of the engine's targets.
        BasaltTarget? Target(string id, Control control)
        {
            if (BasaltRouting.TargetOf(id) == 0) return null;
            var target = new BasaltTarget(patch, id, control, Refresh);
            targets.Add(target);
            return target;
        }

        Control PKnob(string id, string label, Func<float, string> fmt, double cellW, double size = 34, bool bipolar = false, bool inline = false)
        {
            int pi = patch.Index(id);
            var value = new TextBlock { Text = fmt(patch.Get(id)), Foreground = TextPrimary };
            var knob = new Knob(patch.Get(id), 1.0) { Accent = true, Bipolar = bipolar, Inline = inline, Default = patch.Default(id), Width = size, Height = size };
            knob.Format = v => fmt((float)v);
            knob.ValueChanged += v => { patch.Set(id, v); value.Text = fmt((float)v); Refresh(); };
            knob.GestureBegin += () => patch.Begin(id);
            knob.GestureEnd += () => patch.End(id);
            ctx.AddInstFader(pi, knob, value, fmt);
            Bound(knob, id);
            var target = Target(id, knob);
            var cell = KnobCell(label, knob, value, cellW);
            if (target is null) return cell;
            int slot = ScopeTargets + target.Target;
            follow.Add(() => knob.SoundingValue = scope[1] > 0 && patch.To(target.Target).Any() ? Math.Round(scope[slot] * 200) / 200 : double.NaN);
            return target.Around(cell);
        }

        Border Pick(string id, string[] names, bool fill = true, double padX = 2)
        {
            var seg = Segments(names, () => patch.Pick(id, names.Length), i => { patch.Once(id, i / (names.Length - 1.0)); Refresh(); }, out var sync,
                fill: fill, padX: padX, fontSize: NotaType.KnobLabel);
            follow.Add(sync);
            return Bound(seg, id);
        }

        Border Menu(string id, string[] names, string tip)
        {
            var (box, sync) = Dropdown(names, () => patch.Pick(id, names.Length), i => { patch.Once(id, i / (names.Length - 1.0)); Refresh(); }, tip, height: 16);
            follow.Add(sync);
            return Bound(box, id);
        }

        T Graph<T>(T graph) where T : BasaltGraph { follow.Add(() => { if (graph.IsEffectivelyVisible) graph.Refresh(); }); return graph; }

        static Grid Row(params Control[] cells)
        {
            var row = new Grid();
            for (int i = 0; i < cells.Length; i++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
                cells[i].HorizontalAlignment = HorizontalAlignment.Center;
                row.Children.Add(At(cells[i], i));
            }
            return row;
        }

        // A column of a page: rows on top of each other, the graph taking what is left.
        static Border Column(double gap, params Control[] rows)
        {
            var grid = new Grid { RowSpacing = gap };
            for (int i = 0; i < rows.Length; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition(rows[i] is BasaltGraph ? new GridLength(1, GridUnitType.Star) : GridLength.Auto));
                grid.Children.Add(At(rows[i], 0, i));
            }
            return new Border { Padding = new Thickness(5), Child = grid };
        }

        static Grid Page(double[] widths, params Border[] columns)
        {
            var page = new Grid();
            for (int i = 0; i < columns.Length; i++)
            {
                page.ColumnDefinitions.Add(new ColumnDefinition(widths[i], GridUnitType.Star));
                if (i > 0) { columns[i].BorderBrush = BorderDef; columns[i].BorderThickness = new Thickness(1, 0, 0, 0); }
                page.Children.Add(At(columns[i], i));
            }
            return page;
        }

        static Grid Ends(Control left, Control right)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 12 };
            g.Children.Add(left); g.Children.Add(At(right, 1));
            return g;
        }

        // ---- Osc ---------------------------------------------------------------------------
        Border Osc(int i)
        {
            string o = NotaNum.F($"o{i + 1}");
            var semi = new DragNumber(Semi(patch.Get(o + "semi")), -24, 24, 0.2, "+0;−0;0", NotaType.RowLabel, dragSnap: 1) { Width = 22, Height = 12 };
            semi.ValueChanged += v => { patch.Set(o + "semi", (v + 24) / 48); Refresh(); };
            semi.GestureBegin += () => patch.Begin(o + "semi");
            semi.GestureEnd += () => patch.End(o + "semi");
            follow.Add(() => { if (Semi(patch.Get(o + "semi")) is var now && !now.Equals(semi.Value)) semi.Value = now; });
            Bound(semi, o + "semi");
            var pitch = Target(o + "semi", semi)!;
            pitch.Around(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(2, 0, 4, 0), Children = { semi, new TextBlock { Text = "st", FontSize = NotaType.RowLabel, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center } } });
            return Column(4, Ends(Title(Loc.F("device.basalt.osc_number", i + 1)), pitch), Menu(o + "table", Tables, Loc.T("device.basalt.table_tip")),
                Graph(new BasaltWaveView(patch, i)), Pick(o + "mode", Modes, padX: 0.5),
                Row(PKnob(o + "pos", Loc.T("device.basalt.position"), Pct, 34), PKnob(o + "shape", Loc.T("device.basalt.shape"), Pct, 34), PKnob(o + "level", Loc.T("device.basalt.level"), Pct, 34)));
        }
        var cross = Column(4, Title(Loc.T("device.basalt.cross_into")), Pick("xinto", ["1", "2", "3"]),
            Row(PKnob("xbend", Loc.T("device.basalt.bend"), Pct, 42), PKnob("xring", Loc.T("device.basalt.ring"), Pct, 42)),
            Row(PKnob("xmove", Loc.T("device.basalt.move"), Pct, 42), PKnob("xpitch", Loc.T("device.basalt.pitch"), Cross, 42)));
        ToolTip.SetTip(cross, Loc.T("device.basalt.cross_tip"));

        // ---- Filter ------------------------------------------------------------------------
        Border Filter(int i)
        {
            string f = NotaNum.F($"f{i + 1}");
            return Column(4, Title(Loc.F("device.basalt.filter_number", i + 1)), Menu(f + "type", Filters, Loc.T("device.basalt.filter_tip")), Graph(new BasaltFilterView(patch, i)),
                Row(PKnob(f + "cut", Loc.T("device.basalt.cutoff"), Hz, 46), PKnob(f + "reso", Loc.T("device.basalt.reso"), Pct, 46), PKnob(f + "drive", Loc.T("device.basalt.drive"), Pct, 46)));
        }
        var path = Column(4, Title(Loc.T("device.basalt.path")),
            Row(PKnob("in2", Loc.T("device.basalt.in_2"), Into, 46), PKnob("out", Loc.T("device.basalt.out"), Out, 46)),
            Title(Loc.T("device.basalt.noise_and_feedback")),
            Row(PKnob("noise", Loc.T("device.basalt.noise"), Pct, 40), PKnob("colour", Loc.T("device.basalt.colour"), Pct, 40), PKnob("feedback", Loc.T("device.basalt.feedback"), Pct, 40)));
        ToolTip.SetTip(path, Loc.T("device.basalt.path_tip"));

        // ---- Motion ------------------------------------------------------------------------
        TextBlock SourceTitle(int source)
        {
            var title = Title("");
            follow.Add(() =>
            {
                int n = patch.From(source);
                string to = n switch { 0 => Loc.T("device.basalt.no_targets"), 1 => Loc.T("device.basalt.one_target"), _ => Loc.F("device.basalt.targets", n) };
                // The first envelope is always the volume's.
                if (source == BasaltRouting.Env) to = n == 0 ? Loc.T("device.basalt.the_volume") : Loc.F("device.basalt.and_volume", to);
                string text = patch.SourceName(source) + " · " + to;
                if (title.Text != text) title.Text = text;
            });
            return title;
        }
        Border Envelope(int i)
        {
            string e = NotaNum.F($"e{i + 1}"), loop = e + "loop";
            var turn = Switch(Loc.T("device.basalt.loop"), () => patch.Get(loop) >= 0.5f, () => { patch.Once(loop, patch.Get(loop) >= 0.5f ? 0 : 1); Refresh(); }, out var sync);
            follow.Add(sync);
            return Column(5, Ends(SourceTitle(BasaltRouting.Env + i), Bound(turn, loop)), Graph(new BasaltEnvView(patch, i)),
                Row(PKnob(e + "a", Loc.T("common.attack"), Time, 52), PKnob(e + "d", Loc.T("common.decay"), Time, 52), PKnob(e + "s", Loc.T("common.sustain"), Pct, 52), PKnob(e + "r", Loc.T("common.release"), Time, 52)));
        }
        Border Mover(int i)
        {
            string m = NotaNum.F($"m{i + 1}");
            var graph = Graph(new BasaltMoverView(patch, i));
            follow.Add(() => { if (graph.IsEffectivelyVisible) graph.SetBeat(scope[3] > 0 || scope[1] > 0 ? scope[0] : double.NaN); });
            var kind = Pick(m + "kind", Kinds);
            kind.Width = 150;
            var rate = Pick(m + "rate", Rates);
            rate.Width = 190;
            Control blend = PKnob(m + "blend", Loc.T("device.basalt.sine_to_saw"), Pct, 56), glide = PKnob(m + "glide", Loc.T("device.basalt.glide"), Pct, 56), hint = Hint(Loc.T("device.basalt.phrase_hint"));
            hint.VerticalAlignment = VerticalAlignment.Center;
            follow.Add(() =>
            {
                int k = patch.Pick(m + "kind", 3);
                (blend.IsVisible, glide.IsVisible, hint.IsVisible) = (k == 0, k == 1, k == 2);
            });
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Height = 53, Children = { Title(Loc.T("device.basalt.rate")), rate, blend, glide, hint } };
            return Column(5, Ends(SourceTitle(BasaltRouting.Move + i), kind), graph, row);
        }
        var sources = new Control[8];
        var motion = new Panel();
        for (int i = 0; i < 8; i++) motion.Children.Add(sources[i] = i < 4 ? Envelope(i) : Mover(i - 4));

        // ---- FX ----------------------------------------------------------------------------
        Border Effect(string id, string name, string[] kinds, string second, string secondName, string tip)
        {
            var knobs = new StackPanel { Spacing = 4, Children = { Row(PKnob(id + "amt", Loc.T("device.basalt.amount"), Pct, 56, 44)), Row(PKnob(id + second, secondName, Pct, 56)) } };
            bool? shown = null;
            follow.Add(() =>
            {
                bool off = patch.Pick(id + "type", 4) == 0;
                if (shown == off) return;
                shown = off;
                Inactive.Set(knobs, off, interactive: true);
            });
            return Column(6, Title(name), Menu(id + "type", kinds, tip), knobs);
        }
        var eq = Column(6, Title(Loc.T("device.basalt.eq")), Row(PKnob("eqhigh", Loc.T("device.basalt.high"), Db, 56, 24, true, true)),
            Row(PKnob("eqmid", Loc.T("device.basalt.mid"), Db, 56, 24, true, true)), Row(PKnob("eqlow", Loc.T("device.basalt.low"), Db, 56, 24, true, true)));

        string tone = Loc.T("device.basalt.tone"), room = Loc.T("device.basalt.size");
        Control[] pages =
        [
            Page([1.12, 1.12, 1.12, 1], Osc(0), Osc(1), Osc(2), cross),
            Page([1, 1, 0.86], Filter(0), Filter(1), path),
            motion,
            Page([1, 1, 1, 1, 1], Effect("i1", Loc.F("device.basalt.insert_number", 1), Inserts, "tone", tone, Loc.T("device.basalt.insert_tip")),
                Effect("i2", Loc.F("device.basalt.insert_number", 2), Inserts, "tone", tone, Loc.T("device.basalt.insert_tip")),
                Effect("s1", Loc.F("device.basalt.space_number", 1), Spaces, "size", room, Loc.T("device.basalt.space_tip")),
                Effect("s2", Loc.F("device.basalt.space_number", 2), Spaces, "size", room, Loc.T("device.basalt.space_tip")), eq),
        ];

        // ---- tabs and sources --------------------------------------------------------------
        var overlay = new Canvas { IsHitTestVisible = false };
        var strip = new BasaltSourceStrip(patch, overlay, Refresh);
        var tabs = new DeviceTabs(["Osc", "Filter", "Motion", "FX"], view.Tab);
        var used = new TextBlock
        {
            FontSize = NotaType.Axis, Foreground = TextTertiary, FontFamily = NotaFonts.ValuesFamily, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0),
        };
        follow.Add(() => { if (Loc.F("device.basalt.connections", patch.Routes.Count, BasaltRouting.Slots) is var text && used.Text != text) used.Text = text; });
        showSource = () =>
        {
            for (int i = 0; i < 8; i++) sources[i].IsVisible = i == view.Source;
            strip.Open = tabs.Selected == MotionTab ? view.Source : -1;
        };
        tabs.Changed += t => { view.Tab = t; showSource(); };
        strip.Picked += s => { view.Source = s; tabs.Select(MotionTab); };
        follow.Add(() => strip.SetLevels(scope[1] > 0 ? scope.AsSpan(ScopeSources + 1, 8) : default));
        var book = new Panel();
        foreach (var page in pages) book.Children.Add(page);
        var centre = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        centre.Children.Add(new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Child = InstrumentTabStrip.Build(tabs, pages, used, 20, Refresh) });
        centre.Children.Add(At(book, 0, 1));
        centre.Children.Add(At(strip, 0, 2));

        // ---- wheels ------------------------------------------------------------------------
        Control Wheel(string id, double rest, bool spring, Func<string> text)
        {
            var wheel = new PerformWheel { Default = rest, Spring = spring, Norm = patch.Get(id), HorizontalAlignment = HorizontalAlignment.Center };
            wheel.ValueChanged += v => { patch.Set(id, v); Refresh(); };
            wheel.GestureBegin += () => patch.Begin(id);
            wheel.GestureEnd += () => patch.End(id);
            if (!spring) ValueEntry.Attach(wheel, wheel.EntryField(patch.Name(id), NotaNum.Pct));
            var value = new TextBlock { FontSize = NotaType.KnobValue, FontFamily = NotaFonts.ValuesFamily, Foreground = TextSecondary, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            follow.Add(() =>
            {
                if (!wheel.Dragging) wheel.Norm = patch.Get(id);
                if (text() is var now && value.Text != now) value.Text = now;
            });
            var column = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
            column.Children.Add(Bound(wheel, id));
            column.Children.Add(At(value, 0, 1));
            return column;
        }
        int range() => patch.Pick("bendrange", 24) + 1;
        var wheels = Section(new Border
        {
            Padding = new Thickness(3, 8, 3, 6),
            Child = Row(Wheel("bend", 0.5, true, () => (patch.Get("bend") - 0.5) * 2 * range() is var st && Math.Abs(st) < 0.05 ? "±" + NotaNum.Str(range(), "0") : NotaNum.Str(st, "+0.0;−0.0")),
                Wheel("modwheel", 0, false, () => NotaNum.Pct(patch.Get("modwheel")))),
        });
        wheels.Width = WheelsW;

        // ---- the rail ----------------------------------------------------------------------
        var macros = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 3, Margin = new Thickness(3, 5, 3, 3) };
        for (int i = 0; i < 8; i++) macros.Children.Add(At(Macro(i), i % 4, i / 4));

        Control Macro(int i)
        {
            string id = NotaNum.F($"k{i + 1}"), names = BasaltPatch.MacroNameId(i);
            var cell = (StackPanel)PKnob(id, patch.MacroName(i), Pct, 44);
            var knob = (Knob)cell.Children[0];
            var label = (TextBlock)cell.Children[2];
            var menu = new MenuFlyout();
            var own = new List<Control>();
            void Fill()
            {
                foreach (var old in own) menu.Items.Remove(old);
                own.Clear();
                own.AddRange(ValueEntry.MenuItems(knob));
                own.Add(new Separator());
                var name = MenuKit.ValueItem(Loc.T("device.basalt.name"), null, patch.MacroName(i));
                for (int w = 0; w < BasaltPatch.Words.Length; w++)
                {
                    int word = w;
                    var item = MenuKit.Item(w == 0 ? Loc.F("device.basalt.macro_number", i + 1) : BasaltPatch.Words[w], null, () => { patch.Once(names, word / (BasaltPatch.Words.Length - 1.0)); Refresh(); });
                    (item.ToggleType, item.IsChecked) = (MenuItemToggleType.Radio, word == patch.Pick(names, BasaltPatch.Words.Length));
                    name.Items.Add(item);
                }
                own.Add(name);
                foreach (var route in patch.Routes.Where(r => r.Source == BasaltRouting.Macro + i))
                    own.Add(BasaltTarget.RouteItem(patch, route, patch.Name(BasaltRouting.Targets[route.Target]), Refresh));
                foreach (var item in own) menu.Items.Add(item);
            }
            menu.Opening += (_, _) => Fill();
            knob.AttachedToVisualTree += (_, _) => Fill();
            knob.ContextFlyout = menu;
            follow.Add(() =>
            {
                if (patch.MacroName(i) is var now && label.Text != now) label.Text = now;
            });
            return cell;
        }

        Control Bar(string id, string name, Func<float, string> fmt)
        {
            BasaltTarget? target = null;
            var row = SliderRow(name, () => patch.Get(id), v => { patch.Set(id, v); Refresh(); }, () => fmt(patch.Get(id)), out var sync,
                begin: () => patch.Begin(id), end: () => patch.End(id), reset: () => { patch.Set(id, patch.Default(id)); Refresh(); },
                labelWidth: 36, valueWidth: 28, textAt: n => fmt((float)n), withTrack: track => target = Target(id, track));
            follow.Add(sync);
            row.ColumnSpacing = 5;
            Bound(row, id);
            if (target is null) return row;
            return target.Around(row);
        }

        var low = new Grid { ColumnDefinitions = new ColumnDefinitions("*,48"), ColumnSpacing = 6 };
        low.Children.Add(new StackPanel
        {
            Spacing = 7, VerticalAlignment = VerticalAlignment.Center,
            Children = { Bar("unison", Loc.T("device.basalt.unison"), v => NotaNum.Str(BasaltShapes.Unison(v), "0")), Bar("detune", Loc.T("device.basalt.detune"), Cents), Bar("glide", Loc.T("device.basalt.glide"), Pct) },
        });
        var volume = PKnob("volume", Loc.T("device.basalt.volume"), Pct, 48, 36);
        volume.VerticalAlignment = VerticalAlignment.Center;
        low.Children.Add(At(volume, 1));

        var mono = Pick("mono", Voices, fill: false, padX: 5);
        var railGrid = new Grid { RowDefinitions = new RowDefinitions("20,Auto,*") };
        railGrid.Children.Add(new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(7, 0, 4, 0), Child = Ends(Title(Loc.T("device.basalt.macros")), mono) });
        railGrid.Children.Add(At(macros, 0, 1));
        railGrid.Children.Add(At(new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(7, 0, 4, 0), Child = low }, 0, 2));
        var rail = Section(railGrid);
        rail.Width = RailW;

        // ---- assembly ----------------------------------------------------------------------
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = NotaSpace.DeviceGap, Margin = new Thickness(NotaSpace.DeviceGap) };
        body.Children.Add(wheels);
        body.Children.Add(At(Section(centre), 1));
        body.Children.Add(At(rail, 2));

        // The scope is read once for everything that follows the sound.
        follow.Insert(0, () => { if (edit.ReadScope(scope) < ScopeSize) Array.Clear(scope); });
        ctx.SetInstLiveViz(Refresh);
        tabs.Select(view.Tab);
        Refresh();
        return new Border { Background = NotaPalette.SurfaceCard, Child = new Panel { Children = { body, overlay } } };
    }
}
