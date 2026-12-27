// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The styles only the Live look wears (LiveLook.axaml), put on top of NotaTheme.axaml while it is
// worn and taken off with it, so the other looks never see them.

using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Nota.App;

public sealed partial class LiveLook : Styles
{
    private static LiveLook? _worn;

    public LiveLook() => AvaloniaXamlLoader.Load(this);

    internal static void Wear(Avalonia.Application app, bool on)
    {
        if (on == (_worn is not null && app.Styles.Contains(_worn))) return;
        if (on) { LivePaint.Publish(app.Resources); app.Styles.Add(_worn = new LiveLook()); }
        else { app.Styles.Remove(_worn!); _worn = null; }
    }
}
