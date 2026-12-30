# Changelog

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
