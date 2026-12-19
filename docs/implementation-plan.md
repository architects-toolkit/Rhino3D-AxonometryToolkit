# Implementation plan

See [research.md](research.md) for the version-targeting and feasibility analysis this plan builds on.

## Architecture

```
src/
  ParallelProjToolkit.Core/        Shared multi-targeted plug-in logic (net48 / net7.0-windows / net8.0-windows)
    ProjectionMath.cs              Affine 4x4 projection matrix composition (angles + reduction coefficients)
    ProjectionPresets.cs           Named projections (isometric, dimetric, trimetric, cavalier, cabinet,
                                   military, DIN-5, Egyptian, custom)
    ProjectionConduit.cs           Display conduit pushing the projection shear onto the pipeline transform stack
    ProjectionCameraService.cs     Camera placement for shear-free (pure axonometric) projections
    ParallelProjectionCommand.cs   Rhino command entry point
    PanelHost.cs                   Eto panel registration (docked side panel)
    AxisEditorControl.cs           Interactive 2D axis editor (drag axes, numeric angles, coefficients)
  ParallelProjToolkit.Plugin/      Rhino plug-in class (PlugIn subclass), per-major build wrapper
tests/
  ParallelProjToolkit.Core.Tests/  Unit tests for matrix math and preset definitions (Rhino-free where possible)
```

Design decisions:

- **One projection engine, two application mechanisms.** `ProjectionMath` produces a single affine 4×4 matrix from (axis angles, coefficients). If the matrix is shear-free within tolerance it is applied by positioning a parallel camera (fully modelable viewport); otherwise it is applied through the display conduit (visual-only). The user does not need to know which path is taken, but the panel indicates when a projection is visual-only.
- **Centralized state:** a single `ProjectionSettings` object per viewport, owned by the plug-in, data-driven presets; the panel, commands, and toolbar buttons all mutate/read this one object (no per-entry-point logic).
- **Rhino-free math core:** matrix composition is pure math over `Rhino.Geometry.Transform`, unit-testable without a running Rhino.

## The projection math

Given per-axis screen angles `θx, θy, θz` (measured from vertical, Z = 0° by default) and reduction coefficients `kx, ky, kz`:

1. Each world axis unit vector `ê` maps to a 2D screen vector `v = k · (sin θ, cos θ)` — exactly what the reference Grasshopper definition computes with cos/sin multiplication and dot products.
2. The full parallel projection is the affine 4×4 matrix `M` whose upper rows encode this 3D→2D linear map, composed with the viewport's parallel-projection camera frame.
3. If `M` decomposes into rotation + per-axis scale with no shear term (within tolerance), prefer the camera path; otherwise use the conduit shear path.

## Phases

Each phase is an independent PR against `main`; dependent phases stack.

1. **Repo scaffolding** (this PR): README, license, research + plan docs, changesets release plumbing, CI workflow skeleton.
2. **Plug-in skeleton:** multi-targeted projects, plug-in loads in Rhino 8 (dev target), `ParallelProjection` command stub, Eto docked panel with static layout. CI builds all three TFMs on Windows + macOS.
3. **Axonometric core:** matrix math + camera-based application; preset buttons for isometric/dimetric/trimetric in the side panel and a plug-in toolbar; unit tests for the math.
4. **Oblique core:** display-conduit shear path; cavalier/cabinet/military/DIN-5/Egyptian presets; visual-only indicator in the panel. Includes a prototyping pass on the open interaction questions below (clipping planes, snapping).
5. **Interactive axis editor:** draggable 2D axis widget, numeric inputs, per-axis coefficients, live preview; custom preset save/load.
6. **Panel-driven Make2D:** `ObliqueMake2D` hidden-line generation launched from the side panel, using the panel's current projection settings (angles + coefficients); output to visible/hidden layers. This replaces native Make2D for sheared views, since native Make2D only follows the viewport camera.
7. **Yak packaging + release automation:** yak manifest, package build in release CI, push to the Rhino package server, Rhino 6/7 `net48` build verification.
8. **Follow-ups (post-v1):** Rhino 9 WIP verification matrix; localization (Catalan/Spanish/English).

## Open interaction questions (to answer with prototypes in phase 4)

- **Clipping planes / section rendering in sheared viewports:** clipping is evaluated against the model before/independently of the display shear, so basic clipping-plane display will most likely keep working visually (the clipped result is sheared along with everything else). Section fill/hatch quality needs hands-on verification.
- **Snapping/modeling accuracy:** Rhino's osnap and picking use the un-sheared camera, so out of the box endpoints will *not* be snappable at their displayed positions. RhinoCommon exposes `MouseCallback` interception, but there is no supported API to remap the coordinates Rhino's internal osnap/pick pipeline uses — so accurate snapping inside sheared views is unlikely to be fully achievable. A plugin-side snapping overlay is theoretically possible for our own commands but cannot retrofit Rhino's native commands. Verdict: prototype in phase 4 with low expectations; the axonometric (shear-free) family has no such problem because it uses a real camera.

## Release engineering

- **Changesets-driven releases**, mirroring the `chat-ui` repo shape: `.changeset/` markdown files per PR, `changesets/action` select-mode → version PR → publish pipeline in `.github/workflows/release.yml`.
- The version source of truth is `package.json` (changesets requirement); a sync step in the version workflow propagates the version into `Directory.Build.props` and `manifest.yml` and fails CI if they drift.
- Publishing produces: GitHub Release with `.rhi`/`.yak` artifacts per Rhino major version, and a `yak push` to the Rhino package server (token in org secrets).
- CHANGELOG.md follows Keep a Changelog, generated by changesets.

## Open questions for the user

1. License: initialized as MIT (matching chat-ui). SmartHopper is LGPL-3.0 and ghjson-dotnet is Apache-2.0 — confirm MIT is fine for this repo.
2. Rhino 6/7 support (`net48` build) adds real maintenance cost for very old versions. Keep it, or is Rhino 8+ acceptable for v1? (Plan currently keeps it since you asked for the lowest package-manager-compatible version.)
3. The *obliq* plug-in (MIT, Rhino 8) already implements part of the oblique use case. Worth studying/adopting code from (MIT-licensed, attribution required) — or do you prefer a clean-room implementation? The interactive axis editor, axonometric generality, coefficients, and preset system go well beyond its scope either way.
