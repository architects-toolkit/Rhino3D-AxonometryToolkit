# Research: Rhino versions, NuGet packages, and projection feasibility

## 1. RhinoCommon NuGet packages and version targeting

### Package manager availability

The Rhino Package Manager (Yak) was **introduced in Rhino 6 SR7** (mid-2018) in a limited capacity (`_TestPackageManager`), and became fully featured with the `_PackageManager` command in **Rhino 7**. Therefore **Rhino 6 SR7 is the lowest version at which a plug-in can be installed through the package manager**.

### RhinoCommon NuGet layout per Rhino version

| Rhino version | Runtime | RhinoCommon NuGet target frameworks |
|---|---|---|
| Rhino 6 SR7+ | .NET Framework 4.8 | `net48` (RhinoCommon 6.x) |
| Rhino 7 | .NET Framework 4.8 | `net48` (RhinoCommon 7.x) |
| Rhino 8 | .NET 7 (default) or .NET Framework 4.8 (`netfx` mode) | `net48` + `net7.0` (RhinoCommon 8.x, net7.0 added in 8.19) |
| Rhino 9 | .NET 8 | `net48` + `net8.0` (RhinoCommon 9.x, currently `-wip` packages) |

Key facts:

- Rhino 8 and 9 on Windows run on .NET Core runtimes by default; a plug-in compiled only for `net48` loads in Rhino 8/9 only if the user switches Rhino into the legacy .NET Framework runtime, which we cannot rely on.
- Rhino plug-ins are forward-compatible within a major version but **not across major versions** in general; the safe, battle-tested pattern is one build per major Rhino version, compiled against that version's RhinoCommon NuGet.
- Rhino 9 NuGet packages are published as `-wip` pre-release packages (e.g. `9.0.25091.12305-wip`); targeting them is possible today and keeps Rhino 9 compatibility verified as Rhino 9 stabilizes.

### Recommendation

Multi-target one plug-in codebase with per-major builds:

| Build | Target framework | RhinoCommon reference | Rhino compatibility |
|---|---|---|---|
| Rhino 6/7 | `net48` | RhinoCommon 6.x | Rhino 6 SR7 – Rhino 7 |
| Rhino 8 | `net7.0-windows` | RhinoCommon 8.x | Rhino 8 |
| Rhino 9 | `net8.0-windows` | RhinoCommon 9.x (-wip until release) | Rhino 9 |

The code surface we need (display conduits, Eto panels, viewport camera control) is stable across these versions, so a single shared source project with conditional compilation only where APIs differ should cover all three. The Yak package carries the per-major binaries; Rhino loads the matching one. If maintaining the Rhino 6/7 `net48` build proves costly, the practical floor can be raised to Rhino 7 with no loss of package-manager installability (the full package manager UI is Rhino 7+ anyway).

## 2. Feasibility of the projection features

### The mathematics

Every parallel projection (axonometric *and* oblique) is an **affine transformation** expressible as a single 4×4 matrix mapping 3D world coordinates to 2D screen coordinates. Any combination of:

- three axis directions on the 2D sheet (angles measured from vertical/horizontal), and
- a reduction coefficient per axis,

is realizable by such a matrix. This matches the Grasshopper definition provided (rotation of axis vectors in the plane, per-axis scale, dot-product composition), which computes exactly this affine map. So **the general "any projection specified by axis angles + reduction coefficients" feature is mathematically sound**, with one caveat: coefficients must be positive, and for the shear-free (true axonometric) subset coefficients above 1 are geometrically impossible; with shear allowed (general parallel projection) any positive coefficient is realizable.

### How Rhino can render it

Rhino viewports natively support only perspective and (orthographic) parallel **pinhole-camera** projections. That covers:

- **Axonometric family (isometric, dimetric, trimetric):** pure rotations of a parallel camera — fully supported natively by positioning the camera. These views remain completely accurate for modeling, snapping, and picking.

Oblique projections (cavalier, cabinet, military, DIN-5, Egyptian, and any projection whose matrix includes shear) are **not** representable by any camera position. However, they are achievable through a documented RhinoCommon technique:

- **Display-pipeline transform injection:** a display conduit can push an arbitrary 4×4 transform onto the pipeline's model-transform stack, so any projection expressible as a 4×4 matrix — which includes every parallel projection — can be rendered. This is confirmed by McNeel forum answers and by two real implementations:
  - *AxonOblique* (Menno Deij-van Rijswijk, 2014, Rhino 5) — axonometric + oblique projections.
  - *obliq* (criticalsoftware-lab, MIT license, Rhino 8, distributed through the Rhino Package Manager) — non-destructive military/cabinet oblique projections via exactly this conduit-shear technique.

### Consequences and limitations (important, verified against real implementations)

1. **Visual-only distortion.** The shear is applied at render time; geometry is never modified (non-destructive, as desired). But because Rhino's picking/snapping math still uses the un-sheared camera, **users cannot model accurately inside a sheared viewport**. This is inherent to the technique — the obliq plug-in documents the same limitation. The intended workflow is: model in a normal viewport, use the projected viewport for visualization and output. This limitation does not apply to the pure axonometric (rotation-only) projections, which are fully modelable.
2. **Make2D / line-drawing output** from a sheared projection requires a custom hidden-line computation applying the same affine map (obliq implements `ObliqueMake2D`). Plan this as a follow-up feature, not v1.
3. **Viewport label menu integration** (the blue viewport title drop-down): RhinoCommon does **not** expose a public API for plug-ins to add entries to that menu. Entries in the "Set View" section of that menu are built-in named views and display modes. Feasible alternatives, in order of preference:
   - Register projections as **named views** — these *do* appear in the viewport label menu automatically. Axonometric presets can be true named views (camera-based).
   - Provide a plug-in **toolbar/panel with buttons** plus a Rhino command (e.g. `ParallelProjection`) — always possible.
   - Investigate undocumented UI hooks (used by some plug-ins via `Rhino.UI` internals) as a stretch goal; do not depend on it.
4. **Interactive 2D axis editor panel:** fully feasible with Eto.Forms (cross-platform, the same UI stack SmartHopper uses) using a custom `Drawable` control with mouse drag handling, numeric angle inputs, and per-axis coefficient fields.
5. **Both Mac and Windows** can be supported since RhinoCommon + Eto are cross-platform; CI on GitHub `windows-latest`/`macos-latest` runners can compile both.

### Summary verdict

Everything requested is feasible, with two honest caveats: sheared (oblique) viewports are visualization-only (no accurate snapping/modeling inside them — inherent to Rhino's architecture, same as every existing implementation), and direct injection into the viewport label menu is not a public API, so integration there will go through named views plus our own panel/command UI.
