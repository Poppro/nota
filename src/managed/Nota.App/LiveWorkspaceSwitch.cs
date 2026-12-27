// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Switches the Live-style workspace (docs/LIVE-WORKSPACE.md) in a running app: LiveWorkspace
// writes the settings, this makes the open windows follow them.

using System;
using Nota.Application;
using Nota.Application.Input;

namespace Nota.App;

internal static class LiveWorkspaceSwitch
{
    /// <summary>A first run starts in this workspace unless NOTA_WORKSPACE=nota — for the upstream
    /// UI checks, which start with no settings and expect Nota's own layout and keys.</summary>
    public static bool StartsInLive => Environment.GetEnvironmentVariable("NOTA_WORKSPACE") != "nota";

    public static void Set(ISettingsService settings, bool on)
    {
        if (LiveWorkspace.IsOn(settings.Current) == on) return;
        if (on) LiveWorkspace.Apply(settings.Current);
        else LiveWorkspace.Revert(settings.Current);
        settings.Save();                       // the open views re-read their settings
        ClipPanelPrefs.SetSide(settings.Current.ClipPanelSide);
        KeyBindings.Instance.Reload();
        NotaThemeService.SetLook(Looks.Resolve(settings.Current));
        NotaThemeService.Set(Appearance.Resolve(settings.Current, NotaThemeService.KnownThemes));
    }
}
