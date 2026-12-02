# Customising the BOOK > Mods menu (SHRINE)

Every entry on the mod's page is a `public static` field in `src/` with ThunderRoad `ModOption` attributes.
The game scans the DLL for them; no JSON is involved. Change a field, rebuild, and the page changes.

## Anatomy of one option

```csharp
[ModOptionCategory("Shrine's Appearance", 2)]   // section title, and its position on the page (0 = top)
[ModOption("Yuji Visuals", "Tooltip text shown when the option is hovered.")]
[ModOptionOrder(2)]                              // position inside the section
public static bool YujiVisuals = false;          // the initial value is the default
```

| You want | Field type | Extra attributes |
|---|---|---|
| On/off toggle | `bool` | none |
| Slider | `int` / `float` | `[ModOptionIntValues(min,max,step)]` or `[ModOptionFloatValues(...)]` + `[ModOptionSlider]` |
| Named choices (arrows) | `int` | 3rd `ModOption` argument `nameof(Values)` pointing at a `public static ModOptionInt[] Values()` |
| Plain text line | any | `[ModOptionTextDisplay("text", "")]` |
| Not remembered between sessions | any | `[ModOptionDontSave]` |

Other attributes in this game version: `ModOptionTooltip`, `ModOptionArrows`, `ModOptionButton`,
`ModOptionColor` / `ModOptionString` value lists, `ModOptionApplyOnLoad`, `ModOptionApplyOnPress`, `ModOptionSaveValue`.

Notes:
- Values are saved by option **name**: renaming an option resets it to its default once.
- Use the **same category name and order number** everywhere a category appears.
- The code reads these fields live, so a change applies the moment it is made in the book.
- SHRINE's categories: `ShrineFingerSettings.cs` (The Fallen's Incarnation), `ShrineAttackSettings.cs` (Shrine),
  `ShrineAppearanceSettings.cs` (Shrine's Appearance), `ShrineDismantleVisibility.cs` (Visuals),
  `ShrineFurnaceSettings.cs` (Furnace Functionality), `ShrineOutputSettings.cs` (CE Reinforcement & Output),
  `ShrineBindingVows.cs`, `ShrineDomainSettings.cs`, `ShrineVoiceSettings.cs`.

## Images and GIFs

The mod page can show exactly one picture: the `Thumbnail` named in `manifest.json` (`Thumbnail.jpg`).
The game decodes it as a still JPG/PNG, so a GIF will not play there (at best you get no image), and options
themselves can hold no images - only text, toggles, sliders, arrows, buttons and colours.

For something animated, convert the GIF to a sprite-sheet JPG and play it from code on a quad, the way
`ShrineFeedVideo.cs` plays the finger-feed clip. It can't be placed inside the BOOK's own option list, though.

## Building

Install the .NET SDK (6 or later), then run `build.ps1` (Windows) or `build.sh`. It compiles `ShrineNomad.dll`
and copies it into `../ShrineBeta/`. Copy the `ShrineBeta` folder into the game's Mods folder.
