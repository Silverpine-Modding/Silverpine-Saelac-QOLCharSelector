# QOLCharSelector

Silverpine 1.7.3 BepInEx plugin that adds a scrollable list of every built-in
and custom player character to the left of the start-screen character
selector. Each row shows the character's small world sprite and name. Clicking
a row selects the same character as the original arrow controls. A native
search field filters character names as you type.

Created by **Saelac and ChatGPT**.

**Current version** 1.0.3

The list opens with character creation and reuses a small set of row buttons
as you scroll. Search ignores case and leading or trailing spaces. Typing a
new filter starts at the first result. The native arrow controls reveal the
selected character whenever it matches the filter. Clicking the selected
row again preserves a player name you have typed.

Saving an edit keeps your search and scroll position, even when a replacement
has the same name or the roster stays the same size. While the list is open,
it processes additions, removals and reordering together at the end of the
frame. It also checks for in-place name and visible sprite changes every
quarter second. Custom characters without a small sprite use their downward
facing sprite when available.

## Requirements

- Silverpine 1.7.3
- BepInEx 5
- Modding Tools 1.9.3 or newer

## Installation

Place `QOLCharSelector.dll` under
`BepInEx/plugins/QOLCharSelector/`. Keep exactly one current copy of
`ModdingTools.dll` installed under `BepInEx/plugins/ModdingTools/`.

## Lifecycle

The Harmony attachment hook is installed once and intentionally remains active
for the process lifetime. Silverpine destroys the initial BepInEx plugin host
during its menu-to-game bootstrap transition, so that host's `OnDestroy` does
not unpatch Harmony. A scene-local controller watches the native selector's
children. It releases roster and sprite references while hidden and removes
the panel and its listeners when the controller is destroyed.

## Building

Build `QOLCharSelector.csproj` in Release. It targets
`netstandard2.1` and references the local Silverpine, BepInEx, Unity,
TextMeshPro, and Modding Tools assemblies.

## Runtime checks

The optional project in `Tests` is excluded from the plugin build. It exercises
the actual game menu using the example character and 100 temporary definitions.
Run `Tests/Run-RuntimeChecks.ps1` from a development checkout under
`Plugin Development`. It requires the sibling QuitToMainMenu test isolation
project. The script uses a separate game copy with redirected save storage
and writes a report to the game root's `artifacts` folder. Never install the
test DLL or isolation patcher in the live game.
