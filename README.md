# ProceduralShapes

Procedural tanks and other parts for Kerbal Space Program whose shape you edit in the VAB: move points, bend the
sides, skew the ends or make them hollow.

![An orange Bell X-1 in the KSP hangar](docs/images/bell-x-1.jpg)

> **Early version: expect bugs.** This mod has not been tested extensively yet. Back up your saves and craft files
> before you install it. If something goes wrong, please [open an issue](../../issues) and say what you did, your KSP
> version and your other mods. Attach `KSP.log` if you can.

## Screenshots
A Bell X-1 (above) and a Bell X-1B, both built using this mod.

![A white Bell X-1B in the KSP hangar](docs/images/bell-x-1b.jpg)

The editor's Full panel, with a plain cylinder and a hollow, flared shape:

![Full panel next to a cylinder with its handles](docs/images/panel-full.jpg)
![Full panel next to a hollow, flared shape](docs/images/panel-full-hollow.jpg)

The Compact panel, which uses icons:

![Compact panel next to a curved shape with its handles](docs/images/panel-compact.jpg)
![Compact panel next to a shape with one end offset](docs/images/panel-compact-offset.jpg)

These panel pictures were taken before the opacity slider was added.

## Install (players)
1. Download the ProceduralShapes zip from the Releases page, not from the green "Code" button.
2. Install ModuleManager, and RealFuels for propellant. Target: KSP 1.12 with RO/RP-1.
   Textures Unlimited is optional, for recolouring.
3. Copy `GameData/ProceduralShapes` from the zip into the game's `GameData` folder.

## Build and install
1. Install the .NET SDK.
2. Create `Source/Directory.Build.props` with your own folders. `KSPRoot` is the game to compile against, and
   `DeployRoot` is the game to copy the mod into (they can be the same):
   ```xml
   <Project>
     <PropertyGroup>
       <KSPRoot>/path/to/Kerbal Space Program</KSPRoot>
       <DeployRoot>/path/to/Kerbal Space Program</DeployRoot>
     </PropertyGroup>
   </Project>
   ```
3. `cd Source` then `dotnet build -c Release`. This also copies the mod into `DeployRoot/GameData/ProceduralShapes`.

Needs ModuleManager, and RealFuels for propellant. Target: KSP 1.12 with RO/RP-1.
Geometry tests: `mcs Source/ShapeGeometry.cs Tests/Tests.cs -out:t.exe && mono t.exe`

## Using it
Right-click a part, **Edit shape**. Drag the dots, or use the sliders and type a value + Enter.
- Large dot: end centre (skew). Medium: node radius. Small: curve handles.
- Cross-section handles are easiest to drag looking down on the end, side handles looking from the side.
- With more than 4 points, only selected points show handles. Handles you could not drag from the current
  camera angle are hidden. "Show all nodes and handles" (N) shows everything.
- The opacity slider fades the nodes and handles, from 0 to 100% (50% at first). At 0% they cannot be clicked.
- Click away from the points and the panel to deselect all points.
- Shift or Ctrl+click points to select several. Sliders give them all the same value; dragging moves them.
- Point symmetry: Off, Radial (2x, 4x, ... for one point) or Mirror (X, Z or both).
- KSP symmetry: radial and mirrored copies of a part follow its shape.
- Match size / curvature: shown when another procedural shape part is on the selected end.
- Move gimbal: X and Z move points, Y changes the length.
- Right-click the arrows beside a slider to step 0.5 (Shift 1, Ctrl 0.1, Alt 0.01). Left clicks do nothing there.
- Hollow: wall thickness per end. Fuel volume is the wall only.
- Handle modes: Mirrored, Aligned (same direction, separate lengths), Broken (a sharp corner).

## Known limits
- Surface-attached parts do not follow a shape change.
- Colliders are convex slices, so dents are filled in for physics.
- Recolouring needs Textures Unlimited: one colour for the sides, one for the ends.
  With Procedural Parts installed its texture sets are offered; without it, one plain metal set.
- 4 to 16 points per end (even numbers).
- Reducing the point count loses detail.
- Nose cone puts the tip on the selected end. If the other end is already a point, the tip moves over.
- RP-1 tooling uses the widest width and the length, so odd shapes are not charged extra.
- Tech nodes, entry costs and decoupler balance are starting values. There are no size limits by tech.

## In-game test list
1. No errors in KSP.log at load; parts appear in the tech tree.
2. Tank volume in the RealFuels window follows the shape.
3. Stack attachments stay joined while resizing; save and reload keeps the shape.
4. Tooling button and cost react to diameter, length and tank type.
5. Launch: no physics jitter; decoupler fires.

## Opening the editor
Right-click a part (can be switched off), press P with the mouse over it, or use "Edit shape".
The panel has a Full and a Compact tab; hover a Compact icon to see what it does.

## Shortcuts (while the panel is open; P works any time)
| Key | Action | Key | Action |
|---|---|---|---|
| P | open / close | Y | Full / Compact |
| G | move gimbal | N | show all nodes and handles |
| M | symmetry mode | O | link ends |
| I | switch end | [ ] | previous / next point |
| \ | select all / one | - = | fewer / more points |
| , | copy to X opposite | . | copy to Z opposite |
| / | copy radially | ; ' | match size / curvature |

Undo and redo are KSP's Ctrl+Z and Ctrl+Y. Keys can be changed in
`GameData/ProceduralShapes/PluginData/settings.cfg`.

## License
Public domain, under the [Unlicense](LICENSE): use, change or share it freely, with no credit needed.

One exception: `GameData/ProceduralShapes/Recolor.cfg` contains settings adapted from
[Procedural Parts](https://github.com/KSP-RO/ProceduralParts) by its contributors (KSP-RO), so that file is under
[CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/). If you reuse it, keep the credit and the license.
Details are in [CREDITS.txt](GameData/ProceduralShapes/CREDITS.txt).
