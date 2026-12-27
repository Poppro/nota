// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — the controls of an effect card bound to raw-unit parameters: a knob, a value
// bar, a switch, segments and a typed value over one engine parameter each, with its automation
// gesture, MIDI learn and live follow. The card owns the layout; this owns the wiring.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

/// <summary>A parameter's raw value ↔ 0..1 travel.</summary>
internal readonly record struct ValueMap(Func<double, double> N, Func<double, double> V);

internal sealed class EffectControls(EffectCardEditing edit)
{
    private readonly List<Action> _followers = [];

    /// <summary>The label of a parameter whose engine name isn't the card's (sentence case, shorter).</summary>
    public Dictionary<int, string> Labels { get; } = [];

    public EffectCardEditing Edit => edit;
    public double P(int p) => edit.Get(p);
    public bool On(int p) => P(p) >= 0.5;
    public int Sel(int p, int n) => Math.Clamp((int)Math.Round(P(p)), 0, n - 1);
    public string Label(int p) => Labels.TryGetValue(p, out var name) ? name : edit.Name(p);
    public void Begin(int p) => edit.Begin(p);
    public void End(int p) => edit.End(p);
    public void Raw(int p, double v) => edit.Set(p, (float)Math.Clamp(v, edit.Minimum(p), edit.Maximum(p)));

    /// <summary>A discrete edit (a click) is one automation gesture, so it records while the transport does.</summary>
    public void Pick(int p, double v) { Begin(p); Raw(p, v); End(p); }
    public void Reset(int p) => Pick(p, edit.Default(p));

    /// <summary>Runs after every refresh of the card.</summary>
    public void Follow(Action sync) => _followers.Add(sync);
    public void Sync() { for (int i = 0; i < _followers.Count; i++) _followers[i](); }

    public ValueMap Lin(int p)
    {
        double a = edit.Minimum(p), b = edit.Maximum(p);
        return new(v => (v - a) / (b - a), n => a + Math.Clamp(n, 0, 1) * (b - a));
    }

    public ValueMap Log(int p)
    {
        double a = edit.Minimum(p), b = edit.Maximum(p);
        return new(v => Math.Log(Math.Clamp(v, a, b) / a) / Math.Log(b / a), n => a * Math.Pow(b / a, Math.Clamp(n, 0, 1)));
    }

    /// <summary>A typeable value (⌥-click, specs/035).</summary>
    public ValueField Field(int p, ValueMap map, Func<double, string> fmt) =>
        new(edit.Name(p), () => map.N(P(p)), n => fmt(map.V(n)), n => Raw(p, map.V(n)), () => Begin(p), () => End(p), map.N(edit.Default(p))) { After = Sync };

    public static T Docked<T>(T c, Dock side) where T : Control { DockPanel.SetDock(c, side); return c; }
    public static T Col<T>(T c, int column) where T : Control { Grid.SetColumn(c, column); return c; }

    public static TextBlock Value(string text, double size, IBrush ink)
    {
        var tb = new TextBlock { Text = text, FontSize = size, Foreground = ink, VerticalAlignment = VerticalAlignment.Center };
        tb.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        return tb;
    }

    public Control Knob(int p, Func<double, string> fmt, ValueMap map, double cellW = 52, double size = 34, bool bipolar = false)
    {
        var val = Value(fmt(P(p)), 7, TextPrimary);
        var knob = new Knob(map.N(P(p)), 1.0) { Accent = true, Bipolar = bipolar, Default = map.N(edit.Default(p)), Width = size, Height = size };
        knob.Format = n => fmt(map.V(n));
        knob.ValueChanged += n => { Raw(p, map.V(n)); val.Text = fmt(P(p)); };
        knob.GestureBegin += () => Begin(p);
        knob.GestureEnd += () => End(p);
        edit.Learn(knob, p, edit.Name(p));
        Follow(() =>
        {
            if (!knob.Dragging) { double c = map.N(P(p)); if (Math.Abs(c - knob.Value) > 1e-4) knob.Value = c; }
            val.Text = fmt(P(p));
        });
        return KnobCell(Label(p), knob, val, cellW);
    }

    public Control Row(int p, Func<double, string> fmt, ValueMap map, Func<bool>? dim = null, double labelWidth = 46, double valueWidth = 44, bool bipolar = false)
    {
        var row = SliderRow(Label(p), () => map.N(P(p)), n => Raw(p, map.V(n)), () => fmt(P(p)), out var sync,
            begin: () => Begin(p), end: () => End(p), reset: () => Reset(p), dim: dim, labelWidth: labelWidth, valueWidth: valueWidth,
            bipolar: bipolar, textAt: n => fmt(map.V(n)));
        Follow(sync);
        edit.Learn(row, p, edit.Name(p));
        return row;
    }

    public Border Toggle(int p, string tip, Func<bool>? dim = null)
    {
        var wrap = Switch(Label(p), () => On(p), () => Pick(p, On(p) ? 0 : 1), out var sync, dim: dim);
        Follow(sync);
        ToolTip.SetTip(wrap, tip);
        // A setup switch (one that changes the latency) takes no MIDI Learn.
        if ((edit.Flags(p) & DeviceParamFlags.Config) == 0) edit.Learn(wrap, p, edit.Name(p));
        return wrap;
    }

    public Border Seg(int p, string[] names, string tip, Func<bool>? dim = null, double padX = 7)
    {
        var seg = Segments(names, () => Sel(p, names.Length), iv => Pick(p, iv), out var sync, padX: padX, dim: dim);
        Follow(sync);
        ToolTip.SetTip(seg, tip);
        edit.Learn(seg, p, edit.Name(p));
        return seg;
    }
}
