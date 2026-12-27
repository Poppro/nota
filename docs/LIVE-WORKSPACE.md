<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# The Live-style workspace

This fork starts Nota in a workspace for people who come from Ableton Live: a dark, flat look
with small type, the layout Live 12 and 13 use, and Live's keys. It is Nota underneath: the
engine, devices, projects and file formats are unchanged.

It copies no Ableton code, artwork, fonts or logos. Colours and sizes were chosen by eye and
measurement from public screenshots. Ableton and Live are trademarks of Ableton AG, which has
no connection with this project.

![Session view](live-workspace/session.png)
![Arrangement view](live-workspace/arrangement.png)
![Clip editor](live-workspace/clip.png)

## Switching it

**Preferences → Appearance → Live-style workspace** switches all of it on or off. A first run
starts with it on. An existing Nota installation keeps its own workspace until you switch.

Switching it off restores the look, theme, layout and keys you had. A key you changed while it
was on stays as you set it. Every part is an ordinary setting, so you can also change one thing
and keep the rest: the look (**Look: Live**), the theme (**Live Dark** or **Live Light**), the
side of the track headers, or any key in **Preferences → Shortcuts**.

`NOTA_WORKSPACE=nota` in the environment makes a first run start in Nota's own workspace. The
upstream UI checks use it.

## What is where

- **Control bar**: browser key, tap, tempo, signature, metronome, launch quantum, key · follow,
  position, play, stop, record, automation, session record, loop · draw mode, computer keyboard,
  MIDI map, load · Session and Arrangement. What Live's bar has no place for (snap, grid, mixer,
  assistant, remote, main level) is in the **⋯** menu.
- **Browser**: places in a labelled list on the left, search across the top, filters under the list.
- **Session**: tracks as columns, scenes in the Main column at the right, stop row, device list,
  sends and mixer below. The strip shows volume, pan, the numbered track activator, solo and arm.
- **Arrangement**: headers on the right with the name block, input and output, and mixer
  controls. The triangle folds a track to one row. Overview and bar ruler on top, time ruler
  below, the grid size at the lower right.
- **Set, ◀, ▶** at the top right of the Arrangement mark a section and step between sections.
  In Live these are locators.
- **H** and **W** at the lower right fit the tracks to the height and the song to the width.

## Keys

On Windows and Linux, ⌘ is Ctrl and ⌥ is Alt.

| Key | Does |
|---|---|
| Tab | Session ↔ Arrangement |
| ⇧Tab | Clip ↔ devices in the lower panel |
| ⌥⌘B, ⌥⌘L, ⌥⌘M, ⌥⌘O | Browser, lower panel, mixer, overview |
| ⌘F | Search the browser |
| Space, Home | Play or stop, go to the start |
| F9 | Record |
| O | Metronome |
| ⌥⇧F | Follow |
| A | Automation |
| B | Draw mode |
| M | Computer MIDI keyboard on or off |
| ⌘M | MIDI map |
| +, − | Zoom in, out |
| Z, X | Zoom to the selection, back |
| W, H | Fit the width, the height |
| S, C | Solo, arm the selected tracks |
| F1 to F8 | Track 1 to 8 on or off |
| ⌘T, ⇧⌘T, ⌥⌘T | New audio, MIDI, return track |
| ⇧⌘M | Insert a MIDI clip over the selected time, on each selected MIDI track |
| ⌘R | Rename |
| ⌘D, ⌘E, ⌘J, ⌘G, ⌘L | Duplicate, split, join, group, loop |
| ⌘U | Quantize |
| F | Fold the note editor |
| ⇧⌘R | Export audio |

With the computer MIDI keyboard on, letters play notes and come before the shortcuts above.

## Zooming with the trackpad and the mouse

| | In the Arrangement | In the note editor |
|---|---|---|
| Pinch, or ⌘ and scroll | Zooms time around the pointer | The same |
| ⌥ and pinch | Zooms the track heights, over a header only that track | Zooms the rows |
| ⌥ and scroll | The same as ⌥ and pinch | Scrolls (⌥⌘ and scroll zooms the rows) |

A pinch works over the tracks, their headers, the overview and the rulers. It also zooms an audio
clip's waveform and the Modular view.

## Selecting with the mouse

| In the Arrangement | Does |
|---|---|
| Drag on an empty lane or in a clip's body | Selects time on the tracks it crosses, on the grid (⌥ leaves the grid) |
| ⇧-click | Extends the time selection to there |
| Drag a clip's title bar | Moves the clip |
| ⇧-drag | Selects the whole clips it crosses |
| Click in a clip, on an empty lane | Selects the clip, the track |

⌘C, ⌘X, ⌘D, ⌘L, Z and Delete act on the selected time. Play starts from its beginning. **Insert MIDI
clip** (⇧⌘M, or a right-click in the selection) fills it and replaces what was there. With nothing
selected it adds one bar.

| In the Session | Does |
|---|---|
| Drag from an empty slot | Selects a block of slots |
| ⇧-click, ⇧ and an arrow key | Extends the block |
| Drag a clip in the block | Moves every clip in it (⌥ copies) |

⌘C, ⌘X, ⌘V, ⌘D and Delete act on the whole block. Clips only move to a block of slots that takes
all of them. The square at the left of an empty slot stops the track, so start the drag right of it.

## Right-click menus

Nota's own menus, plus what Live has in the same place:

| On | Added |
|---|---|
| The selected time | Split at its edges, crop, reverse, deactivate, loop, zoom, delete, **Delete time** (on every track, what follows moves up) |
| A clip | Quantize notes, export as a MIDI file, zoom |
| An empty lane | Select all clips, automation, show the whole song |
| The ruler | Follow playhead, show the whole song |
| A Session clip | Colour, quantize notes, export as a MIDI file |
| A Session slot, the empty part | Insert scene, capture the playing clips |
| A Session track's title | The Arrangement's track menu: input, freeze, group, copy, cut, paste, duplicate |
| A scene | Colour |
| A note | Quantize, copy, cut, paste, duplicate, delete |
| The empty note grid | Paste, select all, quantize all, fold, fit |
| A device's title bar | Turn on or off |
| A browser row | Load |

The Arrangement's and the note editor's menus also hold the **Grid** settings and **Add track**
where Live has them. Quantize uses the note editor's Quantize step. ⌘U quantizes the selected
notes, or the whole clip when none is selected.

## Where it differs from Live

- An Arrangement clip wears its track's colour. Only Session clips and scenes have their own.
- A click in a clip's body selects the clip. In Live it only sets the insert marker.
- Devices are Nota's own. Live's instruments, effects, racks, packs and Max for Live are not
  here, and `.als` sets do not open.
- Device cards keep Nota's layout, with Live's title bar, switch and colours.
- The typeface is Nota's Geist, because Live's own is proprietary.
- **Set** marks a section with a length. Live's locators are single points.

## Getting Nota's updates

| Branch | Holds |
|---|---|
| `develop` | Nota's own code, untouched. Never commit here. |
| `live-look` | Nota plus this workspace. The app is built from here. |

`scripts/update-from-upstream.sh` brings `develop` up to date with Nota and merges it into
`live-look`. It needs a clean working tree and pushes nothing. If a file changed on both sides, it
lists the conflicts and stops: fix them, `git add` them and `git commit`, or go back with
`git merge --abort`. Git remembers each fix (`rerere`) and reuses it if the same conflict returns.

Then run `scripts/build.sh`, which includes the `--live-workspace` checks, and build the app with
`scripts/bundle-mac.sh`. Updating often keeps each merge small.

This fork's own devices have numbers that songs are saved with: Nota Basalt is instrument 21, which Nota
has retired; Nota Pump and Nota Attic are effects 32 and 33, the next free ones. If an update brings
another effect 32 or 33, the merge stops in `DeviceIds.h`: give ours new numbers there and turn the old
ones into the new when a song or preset is loaded, or songs that use them open with the wrong device.

To keep merges easy, put new work in the `*.Live*.cs` files and leave only a call or a
`LiveDraw.On` check in Nota's own files.

## For developers

| Part | Where |
|---|---|
| The switch, its settings and keys | `Nota.Application/LiveWorkspace.cs` |
| Colours | `Theme/Themes/live-dark.json`, `live-light.json`, `Theme/LivePaint.cs` |
| Shared styles and controls | `Theme/LiveLook.axaml`, `Controls/LiveControls.cs` |
| Control bar, window frame, key commands | `MainWindow.LiveTransport.cs`, `.LiveFrame.cs`, `.LiveKeys.cs` |
| Views | `SessionView.Live.cs`, `ArrangementView.LiveHeaders.cs`, `.LiveKeys.cs`, `BrowserView.Live.cs` |
| Right-click menus | `LiveMenus.cs`, `ArrangementView.LiveMenus.cs`, `SessionView.LiveMenus.cs`, `PianoRollView.LiveMenus.cs` |
| Selecting a block of slots | `SessionView.Block.cs` |
| The Mac app's dock icon | `assets/icons/macos/DockLive.icon` (macOS 26), `assets/icons/svg/dock-live.svg` and `assets/icons/dock-live.png` (older), `scripts/mac-icon.sh` |

Code asks `LiveDraw.On` (the worn look is Live), never a theme's id. Tests: `LiveWorkspaceTests`
(settings and keys) and `--live-workspace` in `tests/Nota.ModularUiTest` (the window itself; add
`--shots <folder>` for pictures).
