# ProceduralShapes

Procedural tanks and other parts for Kerbal Space Program whose shape you edit in the VAB: move points, bend the
sides, skew, tilt and twist the ends, make them hollow or cut holes into them.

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

These pictures are from version 1.0.0. The handles are calmer now, and the panel is laid out differently.

## Install (players)
1. Download the ProceduralShapes zip from the Releases page, not from the green "Code" button.
2. Install ModuleManager. The mod works in stock KSP 1.12 (sandbox, science and career) and with RO/RP-1.
   RealFuels is used for propellant if it is installed; otherwise the tanks hold stock fuels.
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

Geometry tests: `mcs Source/ShapeGeometry.cs Source/ToolingSize.cs Source/CutPart.cs Source/MeshCut.cs Tests/Tests.cs -out:t.exe && mono t.exe`

## Using it
Right-click a part, **Edit shape**. Drag the dots, or use the sliders and type a value + Enter.
- White dots are the points of the outline; click one to select it (green) and see its handles. Yellow points move
  along with it. Blue handles bend the outline, the orange diamond bends the side wall, and the pink square shifts
  the whole end. Hover anything to see what it is.
- While you drag, everything else is hidden and the value is shown beside the mouse. Hold Ctrl for round values.
- Cross-section handles are easiest to drag looking down on the end, side handles looking from the side.
- Only the point you are editing shows its handles, and handles you could not drag from the current camera angle
  are hidden. "All handles" (N) shows everything. "Hide handles" (H) hides everything, to look at the shape.
- Curve handles go up to 4 times the length that makes a circle.
- The panel goes from the whole part down to one point: View, Size, Symmetry, End shape, Points and Point values.
  Click a heading to fold that section; the panel remembers it.
- Restore X or Z symmetry makes a lopsided part the same on both sides again. The side of the selected point is
  kept; with no point selected, or one on the mirror line, both sides meet halfway.
- Outline: round, oval, box or flat side in one click, for the selected end (or both, if they are linked).
- "Settings" in the panel: UI scale, Full or Compact, and the opacity of the points and handles (50% at first; at 0% they
  cannot be clicked).
- Click away from the points and the panel to deselect all points.
- Shift or Ctrl+click points to select several. Sliders give them all the same value; dragging moves them.
- Point symmetry: Off, Radial (2x, 4x, ... for one point) or Mirror (X, Z or both).
- KSP symmetry: radial and mirrored copies of a part follow its shape.
- Match size, curvature or both: shown when another procedural shape part is on the selected end. Your number of
  points stays, so with fewer points than the other part the match can be slightly off. Right-click the button to take
  over the other part's number of points as well.
- Move gimbal: X and Z move points, Y changes the length.
- Right-click the arrows beside a slider to step 0.5 (Shift 1, Ctrl 0.1, Alt 0.01). Left clicks do nothing there.
- Turning an end: click "Unlock rotation" (or U) first. Then pull a point along the part to tilt its end, or click the
  pink square and drag one of the three rings, or use Tilt X, Tilt Z and Twist. The rings follow the turned face. While
  rotation is locked, the ends keep their direction and pulling along the part changes the length. Parts stacked on
  the end follow its tilt. Ctrl gives steps of 5 degrees.
- Side handles stand at a right angle on the end face, wherever the point or the end is moved. "Straight" makes the
  walls straight lines between the ends instead, and "Square" puts the handles back.
- Hollow: wall thickness per end. Fuel volume is the wall only.
- Handle modes: Mirrored, Aligned (same direction, separate lengths), Broken (a sharp corner).

## Cutting parts
"Cut panel" in the main panel (or J) opens a second panel for holes in the part.
1. Click "Add cutting parts", click the procedural shape tanks that should cut, and press Enter. They leave the craft
   and become cutting parts, in the same place. Or press Enter right away for a new one.
2. Select a cutting part in the list, or click its orange dot. The main panel now edits its shape.
3. Place it with "Move" (arrows, or drag the dot) or "Turn" (rings). "Shape" shows its points and handles instead.

- Mirror: the same cut on the other side of the part's middle. Copies in a row, and in a circle around an axis. They
  can be combined, and follow the original; "Make the copies separate" ends that.
- Cutting parts can be hollow, bent or pointed like any other. "Cut through" makes one long enough.
- They are only visible while the cut panel is open, and are saved with the part they cut. Copies made with KSP
  symmetry or Alt+click have the same holes.
- The holes are only for show: mass, fuel, price, drag and collisions ignore them.
- Parts with other parts attached, the first part of a craft, decouplers and other mods' parts cannot become cutting
  parts. Undo in the panel does not bring back a part that became one; KSP's Ctrl+Z does, if it was attached.

## Stock career and science
- Choose the contents in the part's right-click menu: liquid fuel and oxidizer, either one alone, monopropellant,
  xenon, or empty. Fuel, mass and price follow the volume, in line with the stock FL-T tanks.
- Tanks: Conventional (Basic Rocketry), Service Module (Advanced Flight Control), Isogrid, 10% lighter (Fuel
  Systems), and Balloon, 20% lighter but fragile (Large Volume Containment). The decoupler is in Engineering 101.
- The structural part holds no fuel and is in General Construction.
- Your technology sets the largest size:

| Technology | Width | Length |
|---|---|---|
| from the start | 1.3 m | 4 m |
| Advanced Rocketry | 1.9 m | 8 m |
| Fuel Systems | 2.6 m | 12 m |
| Large Volume Containment | 3.8 m | 20 m |
| High-Performance Fuel Systems | 5.1 m | 30 m |
| Very Heavy Rocketry | 50 m | 50 m |

- For no size limits, set `careerLimits = False` in `PluginData/settings.cfg`. Everything else is in `Stock.cfg`.

## Known limits
- Stock size limits apply while editing. A larger craft made in sandbox still loads in a career.
- Surface-attached parts do not follow a shape change.
- Colliders are convex slices, so dents are filled in for physics.
- Recolouring needs Textures Unlimited: one colour for the sides, one for the ends.
  With Procedural Parts installed its texture sets are offered; without it, one plain metal set.
- A strong tilt on a short part can make its walls cross. More length helps.
- Hundreds of holes in one part make editing slower.
- 4 to 16 points per end (even numbers).
- Reducing the point count loses detail.
- Nose cone puts the tip on the selected end. If the other end is already a point, the tip moves over.
- RP-1 tooling of tanks uses the widest width and the length, so odd shapes are not charged extra, but wide, thin
  ones are expensive. The structural part goes by its cross-section instead; see "Tooled as" in its right-click menu.
- Tech nodes, entry costs and decoupler balance are starting values. RP-1 has no size limits by tech.

## In-game test list
1. No errors in KSP.log at load; parts appear in the tech tree.
2. Tank volume in the RealFuels window follows the shape.
3. Stack attachments stay joined while resizing; save and reload keeps the shape.
4. Tooling button and cost react to diameter, length and tank type.
5. Launch: no physics jitter; decoupler fires.
6. Tilt an end with a part stacked on it: the part follows, also after saving and loading.
7. Cutting parts: pick an attached part, press Enter; the holes are there after loading and in flight.

## Opening the editor
Right-click a part (can be switched off), press P with the mouse over it, or use "Edit shape".
The panel can be Full or Compact (Settings, or Y); hover a Compact icon to see what it does.

## Shortcuts (while the panel is open; P works any time)
| Key | Action | Key | Action |
|---|---|---|---|
| P | open / close | Y | Full / Compact |
| G | move gimbal | N | show the handles of all points |
| H | hide / show all handles | J | cut panel |
| U | lock / unlock the rotation of the ends | | |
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
