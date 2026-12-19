# Rhino3D View Parallel Projection Toolkit

A Rhino plug-in that renders viewports in customizable parallel projections: axonometric (isometric, dimetric, trimetric) and oblique (cavalier, cabinet, military, DIN-5, Egyptian, and fully user-defined).

- Preset buttons for common named projections applied to the active viewport.
- An interactive side panel with draggable 2D axis indicators (X red, Y green, Z blue), numeric angle input (measured from vertical, Z = 0° by default), and a per-axis reduction coefficient.
- Non-destructive: geometry is never modified; the projection is applied visually to the viewport.

## Status

Early development. See [docs/implementation-plan.md](docs/implementation-plan.md) and [docs/research.md](docs/research.md).

## Installation

Once published, the plug-in will be installable from Rhino's Package Manager (`_PackageManager` command, Rhino 6 SR7+).

## License

MIT — see [LICENSE](LICENSE).
