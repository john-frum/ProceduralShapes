# Changelog

## 1.3.0 (not released yet)
**Handles**
- The side handle (orange diamond) of every selected point is always shown. Before, it disappeared when you looked
  straight at the point, or when its tip was outside the screen.

**Matching**
- With "Same cross-section at both ends" on, a match now changes both ends. Before, it changed one end and switched
  that option off. Side handles are still matched only on the end that touches the other part.

**Points**
- Each end can have its own number of points. Switch "Same cross-section at both ends" off, and + and - change only the
  edited end. Switching it on again gives both ends the higher number.
- Right-click on a match button also changes only the edited end then.
- Changing from 8 to 16 points could put points in the middle of the part.

**Nose cone**
- Both ends keep their curves. The wide end is not changed any more, so it still fits the part it was matched to, and
  the points of the tip keep the outline they had, down to the tip.

**Look**
- Where a sharp edge begins along the part, it now fades in. Before, the shading jumped from smooth to sharp and left a
  notch. Only the look changes, not the shape.

**Experimental (new section at the bottom of the panel, closed at first)**
- Match size, curvature or both by closest position: each point goes to the nearest place on the attached part's edge,
  but only if that is within the threshold you set.
- Collapse points vertically (one straight line along Z) or horizontally (along X): the selected points, or the
  whole end.

Craft with different numbers of points on the two ends need this version. In older ones such a part falls back to a plain
cylinder.

## 1.2.0 (2026-12-30)
**Turning the ends**
- Each end can lean towards X or Z and twist around the part's axis, with sliders, with rings in the 3D view, or by
  pulling its points along the part. Rotation is locked until you unlock it (key U).
  The side walls bend along, and parts stacked on a leaning end lean with it.

**Side handles**
- They now stay at a right angle to the end face when a point or an end is moved. Before, they leaned towards the
  other end. "Straight" still gives straight walls. Parts from older craft keep their look.

**Cutting parts**
- New cut panel (key J). Cutting parts take holes out of a part. Pick parts of the craft, or let it make a new one.
- They have the same shape editor as any part, and can be moved and turned with arrows, rings or numbers.
- Mirrored copies, copies in a row and copies in a circle. The copies follow the original until you make them separate.
- The cuts are only cosmetic and have no physics. Mass, fuel, price, drag and collisions stay those of the part without
  holes.

**Panel**
- New settings page: UI scale, full or compact panel, opacity of the handles, open on right-click. The panels are a
  bit smaller by default (85%).
- Right-click on a match button also takes over the other part's number of points.
- The cut panel warns that many holes at once take a lot of CPU time.
- New guide that explains every function, in `docs/guide.md`.

**Colours**
- Three looks without Textures Unlimited: plain gray, white, and dark gray with orange. Choose with "Paint" in the
  part's right-click menu. More can be added in a config file, see `Paint.cfg`.

**Fixes**
- With the panel open, Alt+click exactly on a point, handle or arrow did nothing. Now it copies the part, as it does
  everywhere else on it.
- An error in the panel when KSP's undo brought back a shape with fewer points.
- Detaching and reattaching a group of parts with symmetry could mix up shapes: parts with a counterpart inside the
  group got a shape mirrored the wrong way, and stacked parts could come loose.
- With mirror symmetry, a counterpart could end up slightly different while its part was changing length or position.

**Structural part (new)**
- A part without fuel, like the structural part of Procedural Parts, with the same mass, price and tooling rates in RP-1.
- Experiment: its RP-1 tooling follows the area and outline of the cross-section instead of the widest measure, so
  wings and lifting bodies no longer cost a fortune. A round part costs the same as before. Tanks are unchanged.

Craft that use turned ends, shifted ends or cutting parts need this version once saved with it. In 1.1.0 a part with
turned or shifted ends falls back to a plain cylinder, and holes are not shown.

## 1.1.0 (2026-12-30)
**Editor**
- Calmer view: only the point you are editing shows its handles. Every kind of handle has its own shape and colour,
  points at the back are faint, and the outline of the edited end is drawn.
- While dragging, everything else is hidden and the value is shown beside the mouse. Hold Ctrl for round values.
- New button and key (H) to hide or show all handles.
- One-click outlines: round, oval, box and flat side.
- The panel shows volume, mass and price. It is sorted into sections that fold away.
- New buttons that restore X or Z symmetry after free-hand editing.
- Curve handles reach 4 instead of 2, and angles 85 degrees instead of 75.
- Matching never changes your number of points. New: match size and curvature in one click.

**Stock KSP**
- Works in stock career and science games: tech nodes, prices, size limits by technology, and stock fuels.
- Without RealFuels, tanks now hold fuel and weigh about as much as stock tanks. Craft from 1.0.0 get heavier: their
  tanks are filled when you open them in the editor. Set Contents to "Empty (structural)" for a tank without fuel.

**Fixes**
- Handles no longer get stuck on points that lie on a mirror line (all 4 points with X + Z symmetry).
- Handles can no longer vanish under their point.
- In games without RP-1, the mod made ModuleManager believe that RP-1 and Realism Overhaul were installed.
  This put the parts in a missing tech node and could affect other mods too.
