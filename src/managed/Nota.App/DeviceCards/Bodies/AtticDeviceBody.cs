// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — built-in Nota Attic body (device kind 33), a build of the specs/153 mockup on
// the #531 card frame (CardLayout). L: the tape with Age beside it over six stages, each a switch and
// its amount; the right panel holds the rest of the stage picked last, over Drive · Dry/wet · Gain.
// S: the tape, the six switches, Wow · Age · Close · Dry/wet. Every control is a device param in raw
// units, so automation, MIDI learn, presets and persistence come for free.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Displays;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;
using static Nota.App.EffectControls;

namespace Nota.App;

internal sealed class AtticDeviceBody : IDeviceBody
{
    // ── Parameter indices (AtticParams.h, contracts/parameters.md) ──────────────
    private const int Age = 0, DryWet = 1, Drive = 2, Gain = 3,
        WarbleOn = 4, Wow = 5, Flutter = 6, Speed = 7, Uneven = 8, Stereo = 9,
        DustOn = 10, Crackle = 11, Hiss = 12, Hum = 13, Duck = 14,
        SamplerOn = 15, Crush = 16, Bits = 17, Rate = 18,
        DropoutsOn = 19, Depth = 20, Often = 21, Length = 22, TapeStop = 23,
        RoomOn = 24, Room = 25, Size = 26, Dark = 27,
        ToneOn = 28, Close = 29, Highs = 30, Lows = 31, Bump = 32;
    // Scope telemetry (Attic.h): the scalars, then the output peaks of the last 6.4 s.
    private const int S_Cents = 2, S_Seconds = 4, S_Stopping = 6, kScope = 8, Points = 640, ScopeLen = kScope + Points;
    private const int Stages = 6;
    // The stage open in the right panel per device, so a size switch or a rebuild keeps it.
    private static readonly Dictionary<(int Track, long Device, ulong RackDevice), int> OpenStages = new();

    public double Width => 700;
    public double WidthFor(DeviceCardContext ctx, int deviceIndex) => CardLayout.WidthFor(ctx, deviceIndex, Width);
    public Control? HeaderAccessory(DeviceCardContext ctx, int deviceIndex) => CardLayout.SizeToggle(ctx, deviceIndex);
    public bool FullBleed => true;
    public string? Subtitle => Loc.T("device.attic.subtitle");

    private static readonly int[] Switches = [WarbleOn, DustOn, SamplerOn, DropoutsOn, RoomOn, ToneOn];
    private static readonly int[] Amounts = [Wow, Crackle, Crush, Depth, Room, Close];

    private static string StageTip(int stage) => stage switch
    {
        0 => Loc.T("device.attic.warble_tip"),
        1 => Loc.T("device.attic.dust_tip"),
        2 => Loc.T("device.attic.sampler_tip"),
        3 => Loc.T("device.attic.dropouts_tip"),
        4 => Loc.T("device.attic.room_tip"),
        _ => Loc.T("device.attic.tone_tip"),
    };

    public Control Build(DeviceCardContext ctx, int index)
    {
        var edit = ctx.EditEffect(index);
        var ui = new EffectControls(edit)
        {
            Labels =
            {
                [DryWet] = Loc.T("device.attic.dry_wet"), [WarbleOn] = Loc.T("device.attic.warble"), [DustOn] = Loc.T("device.attic.dust"),
                [SamplerOn] = Loc.T("device.attic.sampler"), [DropoutsOn] = Loc.T("device.attic.dropouts"), [RoomOn] = Loc.T("device.attic.room"),
                [ToneOn] = Loc.T("device.attic.tone"),
            },
        };
        var scope = new float[ScopeLen];
        int got = 0;

        static string Pct(double v) => NotaNum.F($"{v:0}\u2009%");
        static string Hz(double v) => v >= 1000 ? NotaNum.F($"{v / 1000:0.0}\u2009kHz") : v < 10 ? NotaNum.F($"{v:0.0}\u2009Hz") : NotaNum.F($"{v:0}\u2009Hz");
        static string Ms(double v) => NotaNum.F($"{v:0}\u2009ms");
        static string Db(double v) => NotaNum.F($"{v:+0.0;−0.0;0.0}\u2009dB");
        static string Whole(double v) => NotaNum.F($"{v:0}");
        static string Cents(double v) => NotaNum.F($"{v:+0;−0;0}\u2009ct");

        AtticGraph Graph(bool compact)
        {
            var view = new AtticGraph { Compact = compact };
            ToolTip.SetTip(view, Loc.T("device.attic.graph_tip"));
            ui.Follow(() =>
            {
                double age = ui.P(Age);
                bool on = ui.On(WarbleOn);
                view.SetMotion(new AtticMotion(AtticMotion.Amount(on, ui.P(Wow), age), AtticMotion.Amount(on, ui.P(Flutter), age), ui.P(Speed), ui.P(Uneven) / 100));
                view.SetSound(scope, kScope, got >= ScopeLen ? Points : 0, got > S_Seconds ? scope[S_Seconds] : 0);
            });
            return view;
        }

        Control PctKnob(int p, double cell = 52, double size = 34) => ui.Knob(p, Pct, ui.Lin(p), cell, size);
        Control PctRow(int p) => ui.Row(p, Pct, ui.Lin(p));

        // A control that only counts while its stage is on: greyed, still editable.
        Control While(int stage, Control c)
        {
            ui.Follow(() => Inactive.Set(c, !ui.On(Switches[stage]), interactive: true));
            return c;
        }

        // ======================================================================
        // The panel of one stage: everything but its amount, which is in the strip
        // ======================================================================
        Control[] Rows(int stage) => stage switch
        {
            0 => [PctRow(Flutter), ui.Row(Speed, Hz, ui.Log(Speed)), PctRow(Uneven), PctRow(Stereo)],
            1 => [PctRow(Hiss), PctRow(Hum), PctRow(Duck)],
            2 => [ui.Row(Bits, Whole, ui.Lin(Bits)), ui.Row(Rate, Hz, ui.Log(Rate))],
            3 => [PctRow(Often), ui.Row(Length, Ms, ui.Lin(Length))],
            4 => [PctRow(Size), PctRow(Dark)],
            _ => [ui.Row(Highs, Hz, ui.Log(Highs)), ui.Row(Lows, Hz, ui.Log(Lows)), PctRow(Bump)],
        };

        Control StopRow()
        {
            var hold = new HoldButton(Loc.T("device.attic.hold"));
            ToolTip.SetTip(hold, Loc.T("device.attic.hold_tip"));
            hold.Held += down =>
            {
                if (down) ui.Begin(TapeStop);
                ui.Raw(TapeStop, down ? 1 : 0);
                if (!down) ui.End(TapeStop);
            };
            edit.Learn(hold, TapeStop, edit.Name(TapeStop));
            ui.Follow(() => hold.Show(ui.On(TapeStop)));
            return CardLayout.LabelRow(edit.Name(TapeStop), hold, 46, stretch: true);
        }

        var stageKey = (ctx.TrackId, ctx.Devices?.GetAudioEffectId(index) ?? 0L, edit.RackEffectIdentity);
        int open = Math.Clamp(OpenStages.GetValueOrDefault(stageKey), 0, Stages - 1);
        var cells = new Border[Stages];
        var heads = new Control?[Stages];
        var bodies = new Control?[Stages];
        var headHost = new ContentControl();
        var bodyHost = new ContentControl();

        void Open(int stage)
        {
            OpenStages[stageKey] = open = stage;
            heads[stage] ??= CardLayout.Head(CardLayout.Title(ui.Label(Switches[stage])));
            if (bodies[stage] is null)
            {
                var rows = CardLayout.Rows(Rows(stage));
                While(stage, rows);
                bodies[stage] = stage == 3 ? new StackPanel { Children = { rows, new Border { Padding = new Thickness(8, 0), Child = new StackPanel { Spacing = 7, Children = { CardLayout.Rule(), StopRow() } } } } } : rows;
            }
            headHost.Content = heads[stage];
            bodyHost.Content = bodies[stage];
            // The open stage wears the underline a tab has.
            for (int i = 0; i < Stages; i++)
            {
                cells[i].Background = i == open ? NotaPalette.SurfaceInset : Brushes.Transparent;
                cells[i].BorderBrush = i == open ? Brass : Brushes.Transparent;
            }
        }

        Border StageCell(int stage)
        {
            var name = ui.Toggle(Switches[stage], StageTip(stage));
            name.HorizontalAlignment = HorizontalAlignment.Center;
            var cell = new Border
            {
                Width = 80, BorderThickness = new Thickness(0, 0, 0, 2), Padding = new Thickness(2, 5, 2, 2), Background = Brushes.Transparent,
                Child = new StackPanel { Spacing = 5, Children = { name, While(stage, PctKnob(Amounts[stage])) } },
            };
            // Any press in a stage opens it, the ones its knob and switch take too.
            cell.AddHandler(InputElement.PointerPressedEvent, (_, _) => { if (open != stage) { Open(stage); ui.Sync(); } }, RoutingStrategies.Tunnel);
            return cell;
        }

        Control Centre()
        {
            // Cells of one whole width: shared out, they would round up past the card's edge.
            var strip = new UniformGrid { Rows = 1, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 0; i < Stages; i++) strip.Children.Add(cells[i] = StageCell(i));
            var body = new DockPanel { Margin = new Thickness(6, 6, 6, 3) };
            body.Children.Add(Docked(strip, Dock.Bottom));
            body.Children.Add(Docked(new Border { Margin = new Thickness(6, 0, 0, 0), Child = CardLayout.KnobColumn(PctKnob(Age, 52, 44)) }, Dock.Right));
            body.Children.Add(Graph(false));
            Open(open);
            return body;
        }

        Control Small()
        {
            var switches = new UniformGrid { Columns = 3, Width = 232 };
            for (int i = 0; i < Stages; i++)
            {
                var s = ui.Toggle(Switches[i], StageTip(i));
                s.HorizontalAlignment = HorizontalAlignment.Left;
                s.Margin = new Thickness(6, 2, 0, 2);
                switches.Children.Add(s);
            }
            return CardLayout.Mini(Graph(true), switches, While(0, PctKnob(Wow, 56)), PctKnob(Age, 58, 44), While(5, PctKnob(Close, 56)), PctKnob(DryWet, 56));
        }

        var live = Value("", 7, TextTertiary);
        ui.Follow(() => live.Text = got > S_Stopping && scope[S_Stopping] > 0.5f ? Loc.T("device.attic.stopping") : Cents(got > S_Cents ? scope[S_Cents] : 0));

        Control root = CardLayout.IsMini(ctx, index)
            ? Small()
            : CardLayout.Large([Loc.T("device.attic.tape")], 0, _ => Centre(), _ => (headHost, bodyHost), live,
                CardLayout.Output(PctKnob(Drive), PctKnob(DryWet, 58, 44), ui.Knob(Gain, Db, ui.Lin(Gain), bipolar: true)), _ => Refresh());

        void Refresh()
        {
            got = edit.ReadScope(scope, ScopeLen);
            ui.Sync();
        }
        ctx.AddDeviceRefresher(Refresh);
        Refresh();
        return root;
    }
}
