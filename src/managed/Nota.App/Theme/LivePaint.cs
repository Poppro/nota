// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Live look's own colours (docs/LIVE-WORKSPACE.md): the few parts Ableton Live paints in a
// tone no Nota token has — the window frame the panels sit on, the pale-blue selection, the
// near-black meter well, the cyan of a dialled-in value. Everything else is a palette token, so a
// colour theme still colours this look; these follow the theme's kind and re-tint like any slot.
// Views read the brushes; styles read the same objects under their Live.* keys.

using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.App;

internal static class LivePaint
{
    private static SolidColorBrush Of(string dark, string light)
    {
        Color d = Color.Parse(dark), l = Color.Parse(light);
        return NotaPalette.Derived(() => NotaPalette.Kind == NotaThemeKind.Dark ? d : l);
    }

    /// <summary>The window's frame: the title and control bars, and the gutters between panels.</summary>
    public static readonly SolidColorBrush Frame = Of("#2A2A2A", "#808080");
    /// <summary>The outline of the main view.</summary>
    public static readonly SolidColorBrush Outline = Of("#6E6E6E", "#3C3C3C");
    /// <summary>A line between two rows, columns or sections.</summary>
    public static readonly SolidColorBrush Line = Of("#1E1E1E", "#707070");
    /// <summary>A picked thing: a browser row, a scene, a device's title.</summary>
    public static readonly SolidColorBrush Selection = Of("#C8ECF8", "#AACBD3");
    /// <summary>Over what a time selection or a block of slots covers.</summary>
    public static readonly SolidColorBrush Range = NotaPalette.Wash(Selection, 0x80);
    /// <summary>A value box or key at rest.</summary>
    public static readonly SolidColorBrush Box = Of("#1E1E1E", "#DFDFDF");
    public static readonly SolidColorBrush BoxEdge = Of("#141414", "#5E5E5E");
    /// <summary>The empty slot's square and a control's quiet mark.</summary>
    public static readonly SolidColorBrush Mark = Of("#8E8E8E", "#5B5B5B");
    /// <summary>The selected track's strip and the selected scene's row.</summary>
    public static readonly SolidColorBrush Lit = Of("#464646", "#BCBCBC");
    public static readonly SolidColorBrush MeterWell = Of("#121212", "#242424");
    /// <summary>The fader's triangle and a knob's needle.</summary>
    public static readonly SolidColorBrush Handle = Of("#B4B4B4", "#222222");
    public static readonly SolidColorBrush Ring = Of("#6A6A6A", "#606060");
    /// <summary>How far a knob is turned.</summary>
    public static readonly SolidColorBrush Value = Of("#5CC4DA", "#6FD6EE");
    /// <summary>The filled part of a value box.</summary>
    public static readonly SolidColorBrush Fill = Of("#366E82", "#59C7D6");
    /// <summary>The cue and Master pan blue.</summary>
    public static readonly SolidColorBrush Cue = Of("#4E66B0", "#5B7FE0");
    /// <summary>The launch key and Play while they run.</summary>
    public static readonly SolidColorBrush Playing = Of("#74F29A", "#74F29A");
    public static readonly SolidColorBrush PlayingKey = Of("#161616", "#232323");
    /// <summary>The Main column's head.</summary>
    public static readonly SolidColorBrush Main = Of("#3C3C3C", "#3C3C3C");
    /// <summary>The project's scale, when it has one.</summary>
    public static readonly SolidColorBrush Scale = Of("#B197F2", "#B197F2");
    /// <summary>Follow and Back to Arrangement while they ask for attention.</summary>
    public static readonly SolidColorBrush Hot = Of("#E88A5A", "#E88A5A");

    private static readonly (string Key, SolidColorBrush Brush)[] Keys =
    [
        ("Live.Frame", Frame), ("Live.Outline", Outline), ("Live.Line", Line), ("Live.Selection", Selection),
        ("Live.SelectionInk", NotaPalette.InkOn(Selection)), ("Live.Box", Box), ("Live.BoxEdge", BoxEdge),
        ("Live.Lit", Lit), ("Live.Playing", Playing), ("Live.Fill", Fill), ("Live.Hot", Hot), ("Live.Scale", Scale),
        ("Live.AccentInk", NotaPalette.InkOn(NotaPalette.Accent)), ("Live.HotInk", NotaPalette.InkOn(Hot)), ("Live.ScaleInk", NotaPalette.InkOn(Scale)),
    ];

    /// <summary>Put the brushes where LiveLook.axaml finds them. They re-tint in place.</summary>
    public static void Publish(IResourceDictionary resources)
    {
        foreach (var (key, brush) in Keys) resources[key] = brush;
    }
}
