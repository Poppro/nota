// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The note editor's right-click menus in the Live-style workspace (docs/LIVE-WORKSPACE.md).

using System.Linq;
using Avalonia.Controls;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PianoRollView
{
    // On a note, under Nota's own items: the clipboard, the grid and Delete.
    private void AddLiveNoteItems(MenuFlyout menu)
    {
        if (!LiveDraw.On) return;
        MenuKit.AddGroups(menu.Items,
            [MenuKit.Item(Loc.T("live_menu.quantize_notes"), GlyphKind.Snap, QuantizeSelection, MenuKit.Bound("roll.quantize"))],
            MenuKit.ClipboardGroup(() => CopySelection(), () => CutSelection(), () => PasteClipboard(), () => DuplicateSelection(), s_clipboard.Count > 0),
            [LiveMenus.Grid(EditorKind.PianoRoll)],
            [MenuKit.Danger(Loc.T("common.delete"), GlyphKind.Trash, () => DeleteSelection(), MenuKit.DeleteKey)]);
    }

    /// <summary>On the empty grid: the clip as a whole.</summary>
    internal MenuFlyout LiveGridMenu()
    {
        var menu = new MenuFlyout();
        bool notes = Enumerable.Range(0, _notes.Count).Any(i => !IsLocked(i));
        var fold = MenuKit.Item(Loc.T("commands.fold_the_piano_roll"), GlyphKind.List, () => SetFold(!Folded, user: true), MenuKit.Bound("roll.fold"));
        fold.ToggleType = MenuItemToggleType.CheckBox;
        fold.IsChecked = Folded;
        MenuKit.AddGroups(menu.Items,
            [
                MenuKit.Item(Loc.T("common.paste"), GlyphKind.Paste, () => PasteClipboard(), MenuKit.PasteKey, s_clipboard.Count > 0),
                MenuKit.Item(Loc.T("live_menu.select_all_notes"), GlyphKind.Select, () => SelectAllNotes(), enabled: notes),
            ],
            [MenuKit.Item(Loc.T("live_menu.quantize_all"), GlyphKind.Snap, () => { if (SelectAllNotes()) QuantizeSelection(); }, enabled: notes)],
            [LiveMenus.Grid(EditorKind.PianoRoll), fold, MenuKit.Item(Loc.T("commands.fit_to_notes"), GlyphKind.Search, FitToNotes, MenuKit.Bound("roll.fitNotes"), notes)]);
        return menu;
    }

    internal bool SelectAllNotes()
    {
        SettlePlacement();
        _selection.Clear();
        for (int i = 0; i < _notes.Count; i++) if (!IsLocked(i)) _selection.Add(i);
        Invalidate();
        Changed?.Invoke();
        return _selection.Count > 0;
    }
}
