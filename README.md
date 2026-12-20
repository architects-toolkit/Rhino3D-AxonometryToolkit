# Axonometry Toolkit

A Rhino plug-in that renders viewports in customizable parallel projections (the *paraline* drawing family): orthographic (isometric, dimetric, trimetric, DIN-5) and oblique (cavalier, cabinet, military, Hejduk, and fully user-defined).

- Preset buttons for common named projections applied to the active viewport.
- An interactive side panel with draggable 2D axis indicators (X red, Y green, Z blue), numeric angle input (measured from vertical, Z = 0° by default), a per-axis reduction coefficient, and orthogonal axis locking: locked axes rotate rigidly together so sheet-orthogonal pairs (the undistorted plane of cavalier/cabinet/military/Hejduk-style projections) stay exactly 90° apart while editing.
- Non-destructive: geometry is never modified; the projection is applied visually to the viewport.
- Orthographic presets use a real parallel camera, so the viewport stays fully modelable. True oblique projections cannot be represented by any camera: those viewports are visual-only previews (yellow border plus a warning bar with an exit button that restores the previous view) with projected grid and axes, and orbit input is converted to pan so the projection orientation stays fixed.
- The construction grid covers the viewport edge-to-edge at any zoom level in both families, with CAD-style density thinning when zooming far out and construction axes spanning the view like native Rhino.

## Status

Early development. See [docs/implementation-plan.md](docs/implementation-plan.md) and [docs/research.md](docs/research.md).

## Installation

Once published, the plug-in will be installable from Rhino's Package Manager (`_PackageManager` command, Rhino 6 SR7+).

## License

MIT — see [LICENSE](LICENSE).
