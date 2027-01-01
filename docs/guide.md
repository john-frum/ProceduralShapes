# Guide: what every function does

[Back to the readme](../README.md)

**Video:** [Building the Bell X-1 with this mod](https://youtu.be/5ZaNQhxVrHk).

- [Opening the editor](#opening-the-editor)
- [Points and handles in the 3D view](#points-and-handles-in-the-3d-view)
- [The panel, section by section](#the-panel-section-by-section)
- [Settings](#settings)
- [Cutting parts](#cutting-parts)
- [KSP's own tools: copying, symmetry, undo](#ksps-own-tools-copying-symmetry-undo)
- [The parts](#the-parts)
- [Shortcuts](#shortcuts)
- [Settings file](#settings-file)

## Opening the editor
Right-click a part of this mod (this can be switched off), press **P** with the mouse over it, or click **Edit shape** in
its right-click menu. The panel can be dragged by any empty spot. P or **Close** closes it.

## Points and handles in the 3D view
Every part has a bottom end and a top end. Each end is an outline through 4 to 16 points, and the side walls connect the
two outlines.

![A curved part with one point selected, next to the Full panel](images/panel-full-curved.jpg)

| What you see | What it does |
|---|---|
| White dot | A point of the outline. Click to select it, drag to move it |
| Green dot | The selected point |
| Yellow dot | Moves along with the selected point, because of symmetry or because both ends are linked |
| Blue handles | Bend the outline on each side of the point |
| Orange diamond | Bends the side wall |
| Pink square | The whole end. Drag it to shift the end sideways. Click it for the rings that turn the end |
| Red, green and blue arrows | The move gimbal, if it is on: red and blue move sideways, green goes along the part |
| Red, green and blue rings | Turn the end. Only there while rotation is unlocked and the pink square was clicked last |

- Hover anything to see what it is. While you drag, the rest is hidden and the value is shown beside the mouse.
- Hold **Ctrl** while dragging for round values, or for steps of 5 degrees when turning.
- Shift or Ctrl+click selects several points. They move together, and sliders give them all the same value.
- Click away from the points to deselect them.
- Only the selected point shows its blue handles, and they are hidden while the camera angle is too flat to drag them.
  The orange side handle is always there, for every selected point. If its tip is outside the screen, it is drawn at
  the edge. Points on the far side are faint.
- Look down on the end to drag blue handles, and from the side for the orange one.

## The panel, section by section
Full (with names) and Compact (with icons) have the same functions in the same order. Hover a Compact icon to see its
name. Click a heading to fold its section away.

![The Full panel next to a plain cylinder](images/panel-full.jpg)
![The Compact panel next to KSP's menu for the part](images/panel-compact.jpg)

**Every value** has a slider and a text box. Type a number and press Enter; it may go beyond the slider's range. Right-click
the arrows beside a slider to step by 0.5 (Shift 1, Ctrl 0.1, Alt 0.01). Left clicks do nothing there.

### Top of the panel
| Button | What it does |
|---|---|
| Undo, Redo | One step per finished change to this part |
| Copy, Paste | Copies the whole shape, and puts it on another part |
| Reset | Back to a plain cylinder |
| Close | Closes the panel |
| Cut panel | Opens the panel for [cutting parts](#cutting-parts) |
| Settings | Opens the [settings](#settings) |

The line below the buttons shows the part's volume, mass and price.

### View
| Button | What it does |
|---|---|
| Hide handles | Hides all points and handles, to look at the shape |
| Move gimbal | Adds arrows that move the selected point, handle or end along one direction |
| All handles | Shows the handles of every point, from every angle |

### Size
| Value | What it does |
|---|---|
| Hollow | Makes the part a tube. The fuel volume is that of the wall only |
| Length | Length of the part |
| Diameter | Makes the end round in this size: every point goes to the same distance. With several points selected, only those. 0 makes a tip |
| Wall thickness | Of the edited end, for hollow parts |

![A hollow, flared part next to the Full panel](images/panel-full-hollow.jpg)

### Symmetry
| Button | What it does |
|---|---|
| Off | Only the selected points move |
| Radial | The same change is made around the centre: 2x, 3x, 4x and so on, as far as the number of points allows |
| Mirror | The same change is made on the opposite side: across X, across Z, or both |
| Restore X, Z symmetry | Makes a lopsided part the same on both sides again. The side of the selected point is kept. With no point selected, or one on the mirror line, both sides meet halfway |

![A star shape made with radial symmetry](images/panel-full-star.jpg)

### End shape
| Button | What it does |
|---|---|
| Bottom end, Top end | Which end you are editing |
| Same cross-section at both ends | Changes to the outline go to both ends. Needs the same number of points on both: switching it on gives both ends the higher number |
| Outline: Round, Oval, Box, Flat side | Ready-made outlines. The width and the number of points stay the same |
| Side walls: Straight | Straight lines between the two ends |
| Side walls: Square | Side handles at a right angle to the end faces, which gives smooth curves |
| Nose at top or bottom | Makes a nose cone with its tip on the edited end. If the other end is already a tip, the tip moves over. The wide end stays as it is, and the outline of the tip end lives on close to the tip |
| Match: Size, Curvature, Both | Only if another part of this mod is attached to the edited end. Takes over its outline, the direction of its walls, or both |

Matching keeps your number of points, so with fewer points than the other part it can be slightly off. **Right-click** a
match button to take over the other part's number of points as well.

With **Same cross-section at both ends** on, the match goes to both ends. Switch it off first to change only the edited
end. Side handles are matched only where the parts touch.

### Position and rotation
| Control | What it does |
|---|---|
| Offset X, Z | Shifts the end sideways |
| Unlock rotation, Lock rotation | While locked, the ends keep their direction and pulling a point along the part changes the length. While unlocked, pulling it tilts the end |
| Tilt X, Tilt Z | Leans the end |
| Twist | Turns the end around its own axis |
| Straighten the end up | Offset, tilt and twist of this end back to 0 |

Parts stacked on the end follow it. The rings follow the turned face.

![A bent part with the rings and arrows on its turned end](images/turned-end.jpg)

### Points
| Button | What it does |
|---|---|
| 1, 2, 3 ... | Selects that point. Shift or Ctrl+click selects several |
| All, One | All points of the end, or back to one |
| - and + | Fewer or more points, 4 to 16, always an even number. Fewer points lose detail. Changes both ends while "Same cross-section at both ends" is on, otherwise only the edited end |
| Copy point to: X opposite, Z opposite | Gives the opposite point the same values, mirrored |
| Copy point to: All radially | Gives every point of the end the same values |

### Point values
| Control | What it does |
|---|---|
| Mirrored | Both blue handles have the same direction and length |
| Aligned | Same direction, each its own length |
| Broken | Independent, for a sharp corner |
| Node radius | Distance from the centre |
| Sideways | Moves the point along the outline |
| In length, In angle | The blue handle towards the previous point |
| Out length, Out angle | The blue handle towards the next point |
| Side tilt | Leans the side wall in or out at this point |
| Side handle | How far that lean reaches along the part |

### Experimental
New functions that may still change. The section is closed at first: click its heading.

| Control | What it does |
|---|---|
| Match closest: Size | Moves each point to the nearest place on the attached part's edge |
| Match closest: Curvature | Gives each point the curve of the nearest place on that edge. The points stay where they are |
| Match closest: Both | Size first, then curvature |
| Threshold | In metres, 0.25 at first. Points further from the edge than this do not change |
| Collapse points: Vertically (Z) | Puts the points on one straight line along the Z axis |
| Collapse points: Horizontally (X) | Puts the points on one straight line along the X axis |

- The normal match looks from the centre outwards and moves every point. Matching by the closest position moves a point
  the shortest way, measured where the two parts really are.
- Right-click takes over the other part's number of points here too, and "Same cross-section at both ends" works the same.
- Collapse needs two or more selected points. With fewer, it flattens the whole edited end, for example into the sharp
  edge of a wing, and switches "Same cross-section at both ends" off. The line lies halfway between the points.
- An end that is turned has its own X and Z. The line follows them.

## Settings
| Setting | What it does |
|---|---|
| Panel | Full or Compact |
| UI scale | Size of the panels, 60% to 150%. 85% at first |
| Opacity | Of the points and handles, 50% at first. At 0% they are hidden and cannot be clicked |
| Open on right-click | Whether a right-click on a part opens the panel |

## Cutting parts
Cutting parts take holes out of a part. **Cut panel** in the main panel, or **J**, opens their panel.

![Four round holes in a row through a part, next to the cut panel](images/cut-panel.jpg)

> **Cuts are only cosmetic. They have no physics.** A hole changes how the part looks and nothing else: nothing can
> pass through it, and mass, fuel, price, drag and collisions stay those of the part without holes. For an
> opening with physics, make the part hollow instead.

> **Careful: cutting uses the CPU.** Too many cutting parts or copies at once can freeze the game for a while and lower
> the frame rate while you edit. See [Performance](#performance).

1. Click **Add cutting parts**, click the parts of this mod that should cut, and press Enter. They leave the craft and
   become cutting parts in the same place. Or press Enter right away for a new one.
2. Select a cutting part in the list, or click its orange dot. The main panel now edits its shape, with all the functions
   above.
3. Place it with the arrows, the rings or the numbers.

| Control | What it does |
|---|---|
| Add cutting parts | Picks parts of the craft, or makes a new cutting part |
| The part itself | Lets the main panel edit the part again, instead of a cutting part |
| Cut 1, Cut 2 ... | Selects that cutting part |
| On | Switches a cut off without deleting it |
| Delete | Removes the cutting part |
| In the 3D view: Move, Rotate, Shape | Shows its arrows, its rings, or its points and handles |
| Duplicate | A second, independent cutting part like this one |
| Cut through | Makes it long enough to go all the way through |
| Centre | Moves it to the middle of the part |
| Position X, Y, Z and Rotate X, Y, Z | Its place and direction. Y is along the part |
| Point it along: X, Y, Z | Turns it to one of the three directions |
| Mirror across the part's middle: X, Y, Z | The same cut on the other side of the part |
| Copies in a row | How many, and the step from one to the next |
| Copies in a circle | How many, over how many degrees, and around which axis |
| Make the copies separate | Turns mirrored and repeated copies into cutting parts of their own |

- Mirror, row and circle can be combined. The copies follow the original until you make them separate.
- Cutting parts are only visible while the cut panel is open. They are saved with the part they cut.
- The decoupler, parts with other parts attached, the first part of a craft and parts of other mods cannot become cutting
  parts.
- Undo in the panel does not bring back a part that became a cutting part. KSP's Ctrl+Z does, if it was attached.

### Performance
- **In the editor** the holes are calculated again with every change, and also for the symmetry copies of the part. In a
  test outside the game, one part took about 0.02 seconds with 8 holes, 0.05 with 32, 0.2 with 64, 1 with 128 and 7 with
  256. Your computer will differ, but the time grows faster than the number of holes.
- Copies in a row, a circle or a mirror count as holes too: 4 in a row and 6 around are 24.
- Finish the shape first and cut last. Switch cuts off with **On** while you edit the shape.
- **In flight** the holes are calculated once, each time the vessel is loaded, which can make loading longer. After that
  they need no more calculation. They only add triangles to draw: a part with 32 holes had about 2.5 times as many as
  one without. Physics and drag use the part without holes.

## KSP's own tools: copying, symmetry, undo
- **Alt+click** copies a part with its shape and holes, also when you click on a point or a handle.
  KSP never copies the first (root) part of a craft this way.
- Radial and mirrored counterparts of a part follow its shape and its holes.
- **Ctrl+Z** and **Ctrl+Y** undo and redo changes to the shape as well.

## The parts
| Part | For |
|---|---|
| Conventional, Isogrid, Balloon and Service Module tanks | Fuel. Choose the contents in the right-click menu |
| Structure | Hulls, fairings and wing-like bodies. Holds no fuel |
| Decoupler | Separating stages, in any shape. Its force grows with the diameter |

**Paint** in the right-click menu sets the colours: plain gray, white, or dark gray with orange. Symmetry counterparts
follow. With Textures Unlimited installed, its recolouring menu takes the place of this one. To add your own, see
`GameData/ProceduralShapes/Paint.cfg`.

In RP-1, tooling of the tanks goes by the widest width and the length. The structural part goes by the area and outline of
its cross-section instead, so wide, thin shapes cost much less. **Tooled as** in its right-click menu shows the size that
counts.

What each technology allows in stock career games is in the [readme](../README.md#stock-career-and-science).

## Shortcuts
They work while the panel is open; P works any time.

| Key | Action | Key | Action |
|---|---|---|---|
| P | open / close | Y | Full / Compact |
| G | move gimbal | N | show the handles of all points |
| H | hide / show all handles | J | cut panel |
| U | lock / unlock the rotation of the ends | I | switch end |
| M | symmetry mode | O | link ends |
| [ ] | previous / next point | \ | select all / one |
| - = | fewer / more points | / | copy radially |
| , | copy to X opposite | . | copy to Z opposite |
| ; | match size | ' | match curvature |

## Settings file
`GameData/ProceduralShapes/PluginData/settings.cfg` holds the settings and the keys. Change it while the game is closed.
`careerLimits = False` switches the size limits of career games off.
