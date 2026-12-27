// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the Live-style workspace's right-click menus share (docs/LIVE-WORKSPACE.md): commands by
// their id, the grid as a submenu, quantizing a clip's notes and saving them as a MIDI file.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Application.Midi;
using Nota.Engine;

namespace Nota.App;

internal static class LiveMenus
{
    /// <summary>An item that runs a command, with the command's key beside it.</summary>
    public static MenuItem Command(Control anchor, string label, GlyphKind? icon, string id)
        => MenuKit.Item(label, icon, () => (TopLevel.GetTopLevel(anchor) as MainWindow)?.CommandsRegistry.Run(id), MenuKit.Bound(id));

    public static MenuItem Grid(EditorKind kind)
    {
        var grid = MenuKit.Item(Loc.T("common.grid"), GlyphKind.Grid);
        foreach (var item in SnapChip.MenuItems(kind)) grid.Items.Add(item);
        return grid;
    }

    /// <summary>Puts groups above the menu's last one, which holds Delete.</summary>
    public static void AddAboveLast(MenuFlyout menu, params IEnumerable<Control>?[] groups)
    {
        var last = new List<Control>();
        while (menu.Items.Count > 0 && menu.Items[^1] is Control item and not Separator)
        {
            last.Insert(0, item);
            menu.Items.RemoveAt(menu.Items.Count - 1);
        }
        if (menu.Items.Count > 0 && menu.Items[^1] is Separator) menu.Items.RemoveAt(menu.Items.Count - 1);
        MenuKit.AddGroups(menu.Items, [.. groups, last]);
    }

    /// <summary>The notes with their starts on the note editor's Quantize grid; null when they are
    /// there already. A note stays inside the clip, and one a trim left outside keeps its place.</summary>
    public static MidiNote[]? Quantized(MidiNote[] notes, double length, double beatsPerBar)
    {
        double step = EditorGrids.Shared.Quantize.Beats(beatsPerBar);
        bool changed = false;
        var result = notes.Select(n =>
        {
            double last = length - n.LengthBeats;
            if (n.StartBeat < 0 || n.StartBeat > last) return n;
            double start = SnapGrid.SnapBeat(n.StartBeat, step, beatsPerBar);
            if (start > last) start = n.StartBeat;
            if (Math.Abs(start - n.StartBeat) < 1e-9) return n;
            changed = true;
            return n with { StartBeat = start };
        }).ToArray();
        return changed ? result : null;
    }

    public static async Task SaveMidi(Control anchor, string name, MidiNote[] notes, double length, double bpm, Action<string>? say)
    {
        if (TopLevel.GetTopLevel(anchor) is not { } top) return;
        string safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        var file = await top.PickSaveFileAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("live_menu.export_midi_title"),
            DefaultExtension = "mid",
            SuggestedFileName = $"{(safe.Length > 0 ? safe : Loc.T("common.clip"))}.mid",
            FileTypeChoices = [new FilePickerFileType(Loc.T("browser.midi_file")) { Patterns = ["*.mid"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            await File.WriteAllBytesAsync(path, MidiFileWriter.Write(notes, length, bpm, name));
            say?.Invoke(Loc.F("live_menu.exported", Path.GetFileName(path)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            say?.Invoke(Loc.F("live_menu.export_failed", e.Message));
        }
    }
}
