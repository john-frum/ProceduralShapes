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

Move points and bend the sides, with a panel that shows every value:

![A curved shape next to the Full panel](docs/images/panel-full-curved.jpg)

Tilt and twist the ends:

![A bent part with the rings and arrows on its turned end](docs/images/turned-end.jpg)

Cut holes, for looks only:

![Four round holes in a row through a part, next to the cut panel](docs/images/cut-panel.jpg)

The Compact panel uses icons:

![A star shape next to the Compact panel](docs/images/panel-compact.jpg)

More pictures are in the [guide](docs/guide.md).

## Install (players)
The mod works in stock KSP 1.12 (sandbox, science and career) and with RO/RP-1.

**With [CKAN](https://github.com/KSP-CKAN/CKAN/releases), the easiest way:** search for "Procedural Shapes" and install it.
CKAN installs ModuleManager along with it and tells you about updates.

**By hand:**
1. Download the ProceduralShapes zip from the [Releases page](https://github.com/john-frum/ProceduralShapes/releases), not from the green "Code" button.
2. Install ModuleManager.
3. Copy `GameData/ProceduralShapes` from the zip into the game's `GameData` folder.

**Optional mods:** RealFuels is used for propellant if it is installed; otherwise the tanks hold stock fuels.
Textures Unlimited is for recolouring in any colour.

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
**[The guide](docs/guide.md) explains every button, handle and value.** In short:

1. Right-click a part and the panel opens. You can also press P with the mouse over it, or click "Edit shape".
2. Click a white dot to select a point, and drag it. Blue handles bend the outline, the orange diamond bends the side
   wall, and the pink square shifts the whole end. Hold Ctrl for round values.
3. Or use the panel: sliders, exact numbers, ready-made outlines, symmetry, nose cones, and matching the part next to it.
4. "Unlock rotation" (U) lets you tilt and twist the ends.
5. "Cut panel" (J) takes holes out of a part, using other parts or new ones.
6. "Settings" has the size of the panels, Full or Compact, and the opacity of the handles.

Alt+click copies a part with its shape and holes, and KSP symmetry works as usual.

> **Cuts are only cosmetic. They have no physics.** Mass, fuel, price, drag and collisions stay those of the part without
> holes, and nothing can pass through them.

> **Cutting uses the CPU.** Too many cutting parts or copies at once can freeze the game for a while and lower the frame
> rate while you edit. In flight the holes are calculated once, when the vessel loads.
> [More about performance](docs/guide.md#performance)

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
- Without Textures Unlimited there are three looks: plain gray, white, and dark gray with orange ("Paint" in the
  right-click menu). With it, any colour: one for the sides, one for the ends.
  With Procedural Parts installed its texture sets are offered; without it, one plain metal set.
- A strong tilt on a short part can make its walls cross. More length helps.
- Many holes in one part make editing slow: about a second per change for 128, much longer beyond that.
- 4 to 16 points per end (even numbers). The two ends may differ.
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

## License
Public domain, under the [Unlicense](LICENSE): use, change or share it freely, with no credit needed.

One exception: `GameData/ProceduralShapes/Recolor.cfg` contains settings adapted from
[Procedural Parts](https://github.com/KSP-RO/ProceduralParts) by its contributors (KSP-RO), so that file is under
[CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/). If you reuse it, keep the credit and the license.
Details are in [CREDITS.txt](GameData/ProceduralShapes/CREDITS.txt).
