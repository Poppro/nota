// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Input;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>The Live-style workspace as data (docs/LIVE-WORKSPACE.md): what it writes, that its
/// keys fit together, and that switching it off gives everything back. The window wearing it is
/// checked headlessly in <c>--live-workspace</c>.</summary>
public class LiveWorkspaceTests
{
    private static KeyBindings Bindings(Settings s, bool mac) =>
        new(KeyActionCatalog.Create(mac), s, null, mac ? KeyPlatform.Mac : KeyPlatform.Windows);

    private static string Json(Settings s) => System.Text.Json.JsonSerializer.Serialize(s);

    [Fact]
    public void ItStartsDark_WithTheLightThemeReady()
    {
        var s = new Settings();
        LiveWorkspace.Apply(s);
        Assert.True(LiveWorkspace.IsOn(s));
        Assert.Equal(AppTheme.Dark, s.Theme);
        Assert.Equal(LiveWorkspace.DarkTheme, s.SystemDarkTheme);
        Assert.Equal(LiveWorkspace.LightTheme, s.SystemLightTheme);
        Assert.Equal(SessionGridNav.Down, s.SessionGrid);
        Assert.True(s.ArrangementHeadersRight);
        Assert.Equal(TypingKeyboard.Off, LiveWorkspace.KeyboardOf(s));
    }

    [Fact]
    public void SwitchedOff_EverySettingIsAsItWas()
    {
        var s = new Settings { ArrangementHeadersRight = false, SessionInspectorOpen = true, BrowserSide = BrowserSide.Right, ClipStyle = "tint" };
        s.KeyBindings["edit.split"] = new KeyBindingOverride { Primary = "⌘Y" };
        string before = Json(s);
        LiveWorkspace.Apply(s);
        LiveWorkspace.Apply(s);   // a second call must not take the workspace for the user's own settings
        Assert.NotEqual(before, Json(s));
        LiveWorkspace.Revert(s);
        Assert.Equal(before, Json(s));
    }

    [Fact]
    public void AKeyChangedSince_StaysAsTheUserMadeIt()
    {
        var s = new Settings();
        LiveWorkspace.Apply(s);
        s.KeyBindings["track.solo"] = new KeyBindingOverride { Primary = "⌘9" };
        LiveWorkspace.Revert(s);
        Assert.Equal("⌘9", s.KeyBindings["track.solo"].Primary);
        Assert.Single(s.KeyBindings);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void EveryKeyNamesARealAction_AndReachesIt(bool mac)
    {
        var s = new Settings();
        LiveWorkspace.Apply(s);
        var keys = Bindings(s, mac);
        foreach (var (id, key) in LiveWorkspace.Keys)
        {
            Assert.True(keys.Get(id) is not null, $"{id} is no key action");
            Assert.Equal(key, keys.Current(id));
        }
    }

    [Theory, InlineData(true), InlineData(false)]
    public void NoTwoOfItsKeysCollide(bool mac)
    {
        var s = new Settings();
        LiveWorkspace.Apply(s);
        var keys = Bindings(s, mac);
        var clashes = LiveWorkspace.Keys.Where(k => k.Key is not null)
            .SelectMany(k => keys.FindConflicts(k.Id, KeySlot.Primary, k.Key!.Value, exemptDefaults: false).Select(u => $"{k.Key} {k.Id} | {u.Action.Id}"))
            .ToList();
        Assert.True(clashes.Count == 0, string.Join("; ", clashes));
    }

    [Fact]
    public void TheLettersAreNotesOrCommands_NeverBoth()
    {
        var s = new Settings();
        Assert.Equal(TypingKeyboard.Always, LiveWorkspace.KeyboardOf(s));
        LiveWorkspace.Apply(s);
        Assert.Equal(TypingKeyboard.On, LiveWorkspace.ToggleKeyboard(s));
        Assert.Equal(TypingKeyboard.Off, LiveWorkspace.ToggleKeyboard(s));
    }

    // Two tracks, one Return, three scenes: the scenes stand last, in the Main column.
    [Fact]
    public void WithTheScenesLast_TheWalkGoesTracksReturnsScene()
    {
        GridPos Step(GridPos at, SessionStep step) => SessionGridNav.StepScenesLast(at, step, tracks: 2, returns: 1, scenes: 3);
        var at = new GridPos(GridSelKind.Slot, 0, 1);
        at = Step(at, SessionStep.NextTrack); Assert.Equal(new GridPos(GridSelKind.Slot, 1, 1), at);
        at = Step(at, SessionStep.NextTrack); Assert.Equal(new GridPos(GridSelKind.Bus, 0, 1), at);
        Assert.Equal(at, Step(at, SessionStep.NextScene));   // a Return has no slots to walk
        at = Step(at, SessionStep.NextTrack); Assert.Equal(new GridPos(GridSelKind.Scene, 0, 1), at);
        Assert.Equal(at, Step(at, SessionStep.NextTrack));   // the end of the line
        at = Step(at, SessionStep.NextScene); Assert.Equal(2, at.Scene);
        Assert.Equal(at, Step(at, SessionStep.NextScene));
        at = Step(at, SessionStep.PrevTrack); Assert.Equal(GridSelKind.Bus, at.Kind);
        at = Step(Step(at, SessionStep.PrevTrack), SessionStep.PrevTrack); Assert.Equal(new GridPos(GridSelKind.Slot, 0, 2), at);
        Assert.Equal(at, Step(at, SessionStep.PrevTrack));
    }
}
