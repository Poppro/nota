// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — built-in Nota Pump body (device kind 32), a build of the specs/152 mockup on
// the #531 card frame (CardLayout). L: one bar of the sound with the volume over it, Slope beside
// it and the sixteen curves under it; the right panel says what starts the curve (the song or the
// hits of a source), over Deepest · Dry/wet. S: the graph, the curves, Slope · Length · Dry/wet.
// Every control is a device param in raw units; the source is the device's sidechain routing.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application.Displays;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;
using static Nota.App.EffectControls;

namespace Nota.App;

internal sealed class PumpDeviceBody : IDeviceBody
{
    // ── Parameter indices (PumpParams.h, contracts/parameters.md) ───────────────
    private const int DryWet = 0, Curve = 1, Slope = 2, Length = 3, Trigger = 4, Sensitivity = 5, Repeat = 6, LowsOnly = 7, Split = 8;
    // Scope telemetry (Pump.h): the scalars, then one bar as output peak, lowest gain and hits.
    private const int S_Gain = 0, S_BarPos = 6, S_BarBeats = 7, S_Playing = 8, kScope = 10, Bins = 512, ScopeLen = kScope + 3 * Bins;

    public double Width => 700;
    public double WidthFor(DeviceCardContext ctx, int deviceIndex) => CardLayout.WidthFor(ctx, deviceIndex, Width);
    public Control? HeaderAccessory(DeviceCardContext ctx, int deviceIndex) => CardLayout.SizeToggle(ctx, deviceIndex);
    public bool FullBleed => true;
    public string? Subtitle => Loc.T("device.pump.subtitle");

    private static string CurveName(int i) => i switch
    {
        0 => Loc.T("device.pump.curve_classic"),
        1 => Loc.T("device.pump.curve_tight"),
        2 => Loc.T("device.pump.curve_round"),
        3 => Loc.T("device.pump.curve_late"),
        4 => Loc.T("device.pump.curve_ramp"),
        5 => Loc.T("device.pump.curve_hold"),
        6 => Loc.T("device.pump.curve_snap"),
        7 => Loc.T("device.pump.curve_half"),
        8 => Loc.T("device.pump.curve_shallow"),
        9 => Loc.T("device.pump.curve_dip"),
        10 => Loc.T("device.pump.curve_valley"),
        11 => Loc.T("device.pump.curve_double"),
        12 => Loc.T("device.pump.curve_triplet"),
        13 => Loc.T("device.pump.curve_stairs"),
        14 => Loc.T("device.pump.curve_bounce"),
        _ => Loc.T("device.pump.curve_swell"),
    };

    public Control Build(DeviceCardContext ctx, int index)
    {
        var edit = ctx.EditEffect(index);
        var ui = new EffectControls(edit)
        {
            Labels =
            {
                [DryWet] = Loc.T("device.pump.dry_wet"), [LowsOnly] = Loc.T("device.pump.lows_only"), [Repeat] = Loc.T("device.pump.loop"),
            },
        };
        var scope = new float[ScopeLen];
        int got = 0;
        var output = new float[Bins];
        var gain = new float[Bins];
        var hits = new float[Bins];
        bool Beat() => !ui.On(Trigger);

        static string Signed(double v) => NotaNum.F($"{v:+0;−0;0}");
        static string Pct(double v) => NotaNum.F($"{v:0}\u2009%");
        static string Hz(double v) => NotaNum.F($"{v:0}\u2009Hz");
        static string Db(double lin) => lin < 0.001 ? "−∞\u2009dB" : NotaNum.F($"{20 * Math.Log10(lin):+0.0;−0.0;0.0}\u2009dB");

        PumpGraph Graph(bool compact)
        {
            var view = new PumpGraph { Compact = compact };
            ToolTip.SetTip(view, MenuKit.Keys(Loc.T("device.pump.graph_tip")));
            view.GestureBegin += () => ui.Begin(Slope);
            view.GestureEnd += () => ui.End(Slope);
            view.Changed += v => { ui.Raw(Slope, v); ui.Sync(); };
            view.Reset += () => { ui.Reset(Slope); ui.Sync(); };
            ValueEntry.AttachHandles(view, [ui.Field(Slope, ui.Lin(Slope), Signed)]);
            edit.Learn(view, Slope, edit.Name(Slope));
            ui.Follow(() =>
            {
                view.SetCurve(ui.Sel(Curve, PumpCurves.Count), ui.P(Slope), ui.P(DryWet) / 100, PumpCurves.LengthBeats(ui.Sel(Length, 4)), !Beat());
                bool has = got >= ScopeLen;
                view.SetBar(output, gain, hits, has ? Bins : 0, has ? scope[S_BarBeats] : 4, has ? scope[S_BarPos] : 0, has && scope[S_Playing] > 0.5f);
            });
            return view;
        }

        PumpCurvePicker Curves(double height)
        {
            var picker = new PumpCurvePicker(8) { Height = height, NameOf = CurveName, HorizontalAlignment = HorizontalAlignment.Stretch };
            picker.Picked += i => { ui.Pick(Curve, i); ui.Sync(); };
            edit.Learn(picker, Curve, edit.Name(Curve));
            ui.Follow(() => picker.Selected = ui.Sel(Curve, PumpCurves.Count));
            return picker;
        }

        Control SlopeKnob() => ui.Knob(Slope, Signed, ui.Lin(Slope), bipolar: true);
        Control LengthCells(double padX) => ui.Seg(Length, ["1/8", "1/4", "1/2", "1/1"], Loc.T("device.pump.length_tip"), padX: padX);
        Control MixKnob() => ui.Knob(DryWet, Pct, ui.Lin(DryWet), 58, 44);

        // The key source: this track, another track, or one pad / chain / voice of it (specs/050).
        Control Source()
        {
            var picker = new SidechainSourcePicker(ctx.Tracks!, ctx.TrackId, () => edit.CurrentSidechainKey,
                (src, part) => edit.SetSidechainKey(src, part));
            picker.Combo.HorizontalAlignment = HorizontalAlignment.Stretch;
            picker.Picked += _ => ctx.NotifyChanged();
            ToolTip.SetTip(picker.Combo, Loc.T("device.pump.source_tip"));
            var row = CardLayout.LabelRow(Loc.T("device.pump.source"), picker.Combo, 50, stretch: true);
            ui.Follow(() => { picker.Sync(); Inactive.Set(row, Beat()); });
            return row;
        }

        // How far the picked curve pulls the volume down.
        Control Deepest()
        {
            var value = Value("", 9, TextPrimary);
            value.HorizontalAlignment = HorizontalAlignment.Center;
            ui.Follow(() => value.Text = Db(1 - ui.P(DryWet) / 100 * (1 - PumpCurves.Lowest(ui.Sel(Curve, PumpCurves.Count)))));
            var box = new StackPanel
            {
                Spacing = 2, Margin = new Thickness(0, 0, 0, 2),
                Children = { value, new TextBlock { Text = Loc.T("device.pump.deepest"), FontSize = NotaType.KnobLabel, Foreground = TextTertiary, HorizontalAlignment = HorizontalAlignment.Center } },
            };
            ToolTip.SetTip(box, Loc.T("device.pump.deepest_tip"));
            return box;
        }

        Control Centre()
        {
            var body = new DockPanel { Margin = new Thickness(6, 6, 6, 5) };
            body.Children.Add(Docked(new Border { Margin = new Thickness(0, 6, 0, 0), Child = Curves(46) }, Dock.Bottom));
            body.Children.Add(Docked(new Border { Margin = new Thickness(6, 0, 0, 0), Child = CardLayout.KnobColumn(SlopeKnob()) }, Dock.Right));
            body.Children.Add(Graph(false));
            return body;
        }

        (Control, Control) TriggerPanel() => (
            CardLayout.Head(CardLayout.Title(Loc.T("device.pump.trigger")),
                ui.Seg(Trigger, [Loc.T("device.pump.beat"), Loc.T("device.pump.audio")], Loc.T("device.pump.trigger_tip"))),
            CardLayout.Rows(
                CardLayout.LabelRow(edit.Name(Length), LengthCells(6), 50),
                Source(),
                ui.Row(Sensitivity, Pct, ui.Lin(Sensitivity), Beat, 50),
                CardLayout.Ends(ui.Toggle(LowsOnly, Loc.T("device.pump.lows_only_tip")), ui.Toggle(Repeat, Loc.T("device.pump.loop_tip"), Beat)),
                ui.Row(Split, Hz, ui.Log(Split), () => !ui.On(LowsOnly), 50)));

        var live = Value("", 7, TextTertiary);
        ui.Follow(() => live.Text = Loc.F("device.pump.live", CurveName(ui.Sel(Curve, PumpCurves.Count)), Db(got > S_Gain ? scope[S_Gain] : 1)));

        Control Small()
        {
            var foot = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(0, 5, 0, 0),
                Children = { SlopeKnob(), Col(new Border { Child = LengthCells(6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, 1), Col(MixKnob(), 2) },
            };
            return new Border
            {
                Background = NotaPalette.SurfaceCard,
                Child = new RuleSection
                {
                    Margin = new Thickness(5),
                    Child = new DockPanel
                    {
                        Margin = new Thickness(6),
                        Children = { Docked(foot, Dock.Bottom), Docked(new Border { Margin = new Thickness(0, 5, 0, 0), Child = Curves(36) }, Dock.Bottom), Graph(true) },
                    },
                },
            };
        }

        Control root = CardLayout.IsMini(ctx, index)
            ? Small()
            : CardLayout.Large([edit.Name(Curve)], 0, _ => Centre(), _ => TriggerPanel(), live, CardLayout.Output(Deepest(), MixKnob(), null), _ => Refresh());

        void Refresh()
        {
            got = edit.ReadScope(scope, ScopeLen);
            if (got >= ScopeLen)
            {
                Array.Copy(scope, kScope, output, 0, Bins);
                Array.Copy(scope, kScope + Bins, gain, 0, Bins);
                Array.Copy(scope, kScope + 2 * Bins, hits, 0, Bins);
            }
            ui.Sync();
        }
        ctx.AddDeviceRefresher(Refresh);
        Refresh();
        return root;
    }
}
