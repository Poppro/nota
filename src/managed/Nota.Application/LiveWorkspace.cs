// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Live-style workspace (docs/LIVE-WORKSPACE.md): one switch that gives Nota the look, the
// layout and the keys an Ableton Live user already has in their hands. It is data — it writes
// ordinary settings, so every part of it can be changed afterwards — and it remembers what it
// replaced, so switching it off gives the old workspace back.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Input;

namespace Nota.Application;

/// <summary>What <see cref="Settings.ComputerKeyboard"/> says about the letter keys.</summary>
public enum TypingKeyboard
{
    /// <summary>Nota's own way: a letter that is no command plays a note.</summary>
    Always,
    /// <summary>Switched, now on: the note keys play before any command on the same letter.</summary>
    On,
    /// <summary>Switched, now off: every letter is free for commands.</summary>
    Off,
}

/// <summary>The settings the workspace replaced, kept to put them back.</summary>
public sealed class WorkspaceBackup
{
    public string Look { get; set; } = "";
    public string ClipStyle { get; set; } = "";
    public string ColourTheme { get; set; } = "";
    public string SystemDarkTheme { get; set; } = Appearance.StudioDark;
    public string SystemLightTheme { get; set; } = Appearance.StudioLight;
    public AppTheme Theme { get; set; }
    public string SessionGrid { get; set; } = "";
    public bool SessionInspectorOpen { get; set; } = true;
    public bool ArrangementHeadersRight { get; set; }
    public bool ArrangementShowSections { get; set; } = true;
    public BrowserSide BrowserSide { get; set; }
    public DetailPlacement DetailPanelPlacement { get; set; }
    public ClipPanelSide ClipPanelSide { get; set; }
    public string ComputerKeyboard { get; set; } = "";
    public Dictionary<string, KeyBindingOverride> KeyBindings { get; set; } = new();
}

public static class LiveWorkspace
{
    public const string DarkTheme = "live-dark", LightTheme = "live-light";

    private const ShortcutModifiers P = ShortcutModifiers.Primary, S = ShortcutModifiers.Shift, A = ShortcutModifiers.Alt;

    /// <summary>The keys that differ from Nota's own (null = the action gives its key up). Keys
    /// both programs share — Space, ⌘D, ⌘E, ⌘J, ⌘G, ⌘L, ⌘1–⌘5, 0 — are not listed.</summary>
    public static readonly IReadOnlyList<(string Id, Shortcut? Key)> Keys = new (string, Shortcut?)[]
    {
        // Views
        ("view.toggleMain", Shortcut.None("Tab")),
        ("view.cycleDetailTab", Shortcut.Shift("Tab")),
        ("clip.tool.holdSecondary", null),
        ("view.toggleBrowser", Shortcut.CmdAlt("B")),
        ("view.toggleDetail", Shortcut.CmdAlt("L")),
        ("view.mixer", Shortcut.CmdAlt("M")),
        ("view.toggleOverview", Shortcut.CmdAlt("O")),
        ("view.searchBrowser", Shortcut.Cmd("F")),
        ("view.follow", new Shortcut(A | S, "F")),
        ("view.midiLearn", Shortcut.Cmd("M")),
        ("view.typingKeyboard", Shortcut.None("M")),
        ("view.automation", Shortcut.None("A")),
        ("view.zoomIn", Shortcut.None("=")),
        ("view.zoomOut", Shortcut.None("-")),
        ("view.zoomSelection", Shortcut.None("Z")),
        ("view.zoomBack", Shortcut.None("X")),
        ("view.fitWidth", Shortcut.None("W")),
        ("view.fitHeight", Shortcut.None("H")),
        // Transport
        ("transport.record", Shortcut.None("F9")),
        ("transport.metronome", Shortcut.None("O")),
        ("transport.goToStart", Shortcut.None("Home")),
        ("transport.stop", null),               // Return launches in the Session and types nothing elsewhere
        ("transport.loopRecordMode", null),     // ⌘⇧R exports
        // File, tracks, clips
        ("file.export", Shortcut.CmdShift("R")),
        ("track.newAudio", Shortcut.Cmd("T")),
        ("track.newInstrument", Shortcut.CmdShift("T")),
        ("track.newReturn", Shortcut.CmdAlt("T")),
        ("track.solo", Shortcut.None("S")),
        ("track.arm", Shortcut.None("C")),
        ("track.activate1", Shortcut.None("F1")),
        ("track.activate2", Shortcut.None("F2")),
        ("track.activate3", Shortcut.None("F3")),
        ("track.activate4", Shortcut.None("F4")),
        ("track.activate5", Shortcut.None("F5")),
        ("track.activate6", Shortcut.None("F6")),
        ("track.activate7", Shortcut.None("F7")),
        ("track.activate8", Shortcut.None("F8")),
        ("edit.rename", Shortcut.Cmd("R")),
        ("session.rename", null),               // ⌘R above names what is selected there too; F2 is a track key
        ("edit.insertMidiClip", Shortcut.CmdShift("M")),
        ("edit.drawMode", Shortcut.None("B")),
        ("roll.quantize", Shortcut.Cmd("U")),
        ("roll.fold", Shortcut.None("F")),
    };

    public static bool IsOn(Settings s) => s.WorkspaceBackup is not null;

    /// <summary>Switch the workspace on: keep what it replaces, then write the look, the two
    /// themes (dark, with the light one ready if the system is followed), the layout and the keys. A second call changes nothing.</summary>
    public static void Apply(Settings s)
    {
        if (IsOn(s)) return;
        s.KeyBindings ??= new();
        s.WorkspaceBackup = new WorkspaceBackup
        {
            Look = s.Look, ClipStyle = s.ClipStyle,
            ColourTheme = s.ColourTheme, SystemDarkTheme = s.SystemDarkTheme, SystemLightTheme = s.SystemLightTheme, Theme = s.Theme,
            SessionGrid = s.SessionGrid, SessionInspectorOpen = s.SessionInspectorOpen,
            ArrangementHeadersRight = s.ArrangementHeadersRight, ArrangementShowSections = s.ArrangementShowSections,
            BrowserSide = s.BrowserSide, DetailPanelPlacement = s.DetailPanelPlacement, ClipPanelSide = s.ClipPanelSide,
            ComputerKeyboard = s.ComputerKeyboard, KeyBindings = Copy(s.KeyBindings),
        };

        Looks.Store(s, Look.Live);
        s.ClipStyle = "";   // the look's own: solid blocks
        Appearance.Store(s, new AppearanceChoice(false, DarkTheme, DarkTheme, LightTheme), singleIsDark: true);   // dark, whatever the system says; the light one stays a choice
        s.SessionGrid = Editing.SessionGridNav.Down;
        s.SessionInspectorOpen = false;
        s.ArrangementHeadersRight = true;
        s.ArrangementShowSections = false;
        s.BrowserSide = BrowserSide.Left;
        s.DetailPanelPlacement = DetailPlacement.Bottom;
        s.ClipPanelSide = ClipPanelSide.Left;
        s.ComputerKeyboard = Id(TypingKeyboard.Off);
        foreach (var (id, key) in Keys) s.KeyBindings[id] = Entry(key);
    }

    /// <summary>Switch it off: every setting it replaced comes back. A key the user changed since
    /// stays as they made it.</summary>
    public static void Revert(Settings s)
    {
        if (s.WorkspaceBackup is not { } b) return;
        s.WorkspaceBackup = null;
        s.Look = b.Look; s.ClipStyle = b.ClipStyle;
        s.ColourTheme = b.ColourTheme; s.SystemDarkTheme = b.SystemDarkTheme; s.SystemLightTheme = b.SystemLightTheme; s.Theme = b.Theme;
        s.SessionGrid = b.SessionGrid; s.SessionInspectorOpen = b.SessionInspectorOpen;
        s.ArrangementHeadersRight = b.ArrangementHeadersRight; s.ArrangementShowSections = b.ArrangementShowSections;
        s.BrowserSide = b.BrowserSide; s.DetailPanelPlacement = b.DetailPanelPlacement; s.ClipPanelSide = b.ClipPanelSide;
        s.ComputerKeyboard = b.ComputerKeyboard;

        s.KeyBindings ??= new();
        foreach (var (id, key) in Keys)
        {
            if (!s.KeyBindings.TryGetValue(id, out var now) || !Same(now, Entry(key))) continue;
            if (b.KeyBindings?.GetValueOrDefault(id) is { } was) s.KeyBindings[id] = was;
            else s.KeyBindings.Remove(id);
        }
    }

    // ---- the typing keyboard -----------------------------------------------------------

    public static string Id(TypingKeyboard k) => k switch { TypingKeyboard.On => "on", TypingKeyboard.Off => "off", _ => "" };

    public static TypingKeyboard KeyboardOf(Settings s) => s.ComputerKeyboard switch
    {
        "on" => TypingKeyboard.On,
        "off" => TypingKeyboard.Off,
        _ => TypingKeyboard.Always,
    };

    /// <summary>The M key: on and off. From Nota's own way the first press switches it off.</summary>
    public static TypingKeyboard ToggleKeyboard(Settings s)
    {
        var next = KeyboardOf(s) == TypingKeyboard.Off ? TypingKeyboard.On : TypingKeyboard.Off;
        s.ComputerKeyboard = Id(next);
        return next;
    }

    private static KeyBindingOverride Entry(Shortcut? key) => new() { Primary = key?.ToGlyphs() ?? "" };

    private static bool Same(KeyBindingOverride? a, KeyBindingOverride b) =>
        a is not null && a.Primary == b.Primary && a.Alternative == b.Alternative;

    private static Dictionary<string, KeyBindingOverride> Copy(Dictionary<string, KeyBindingOverride> from) =>
        from.Where(e => e.Value is not null).ToDictionary(e => e.Key,
            e => new KeyBindingOverride { Primary = e.Value.Primary, Alternative = e.Value.Alternative }, StringComparer.Ordinal);
}
