# Implementation plan

See [research.md](research.md) for the version-targeting and feasibility analysis this plan builds on.

## Architecture

```
src/
  AxonometryToolkit/             Single multi-targeted plug-in project (net48 / net7.0(-windows) / net8.0(-windows))
    Core/
      ProjectionMath.cs            Affine 4x4 projection matrix composition (angles + reduction coefficients)
      ProjectionPreset.cs          Named projections (isometric, dimetric, trimetric, DIN-5,
                                   cavalier, cabinet, military, Hejduk, custom)
      ProjectionController.cs      Per-viewport projection state, apply/clear orchestration, viewport renaming
      ProjectionCamera.cs          Camera placement for shear-free (pure axonometric) projections
      ProjectionConduit.cs         Visual-only display conduit: camera parking, virtual view transform,
                                   projected grid/axis drawing, visual-only warning chrome with exit button
      ProjectionNavigation.cs      Shared viewport orbit/pan input policy for camera and conduit projections
      ProjectionMake2D.cs          Hidden-line generation through the projection matrix
    Commands/                      Axo, AxoPanel, AxoMake2D
                                   (+ debug-only scene/report commands, compiled out in Release)
    UI/
      ProjectionPanel.cs           Eto docked side panel (scrollable, two-column preset sections)
      AxisEditorControl.cs         Interactive 2D axis editor (drag axes, numeric angles, coefficients, orthogonal lock)
tests/
  AxonometryToolkit.Tests/       Unit tests for matrix math and preset definitions (Rhino-free)
```

Design decisions:

- **One projection engine, two application mechanisms.** `ProjectionMath` produces a single affine 4×4 matrix from (axis angles, coefficients). If the matrix is shear-free within tolerance it is applied by positioning a parallel camera (fully modelable viewport); otherwise it is applied through the display conduit (visual-only). All presets in the orthographic family (including DIN-5) must use internally consistent angle/coefficient values that satisfy the shear-free invariant. Visual-only viewports carry persistent warning chrome because RhinoCommon provides no supported per-viewport editing lock. Camera-based viewports additionally enable the conduit in **grid-only mode**: no model transform is ever pushed (geometry, snapping and modeling stay accurate), the camera is never parked and navigation stays fully native, and no visual-only chrome is shown — the conduit only replaces the finite document grid/axes with the same viewport-covering adaptive decoration used by visual-only viewports, since the native grid patch ends when zooming out past its fixed extent.
- **Parked-camera rendering for visual-only viewports.** Sheared projections cannot be represented by any camera, so the conduit parks the real camera in a fixed top-down frame around the whole model (large enough that sheared geometry is never culled) and redirects user pan/zoom into a virtual view transform composed as `DisplayTransform = ViewTransform × ProjectionTransform`. This keeps navigation stable without ever reslicing the projection, and the parked camera direction/up stay locked so viewport input cannot rotate the projection.
- **Projection-aware viewport decoration.** Rhino draws the construction grid and world-axis icon outside the sheared object path, so in visual-only viewports the native decorations are suppressed and the conduit re-draws them through the display transform: grid lines in the document's configured thin/thick/X/Y/Z colors (with appearance-settings fallback) and a screen-space axis triad whose directions derive from the composed transform. The grid covers the visible viewport at any zoom: the frustum rectangle is inverse-mapped onto the construction plane and lines are generated over exactly that preimage, with spacing coarsened in thick-frequency steps when zooming out would densify lines below a few pixels (CAD-style thinning), and construction axes spanning the viewport like native. Grid depth is compressed into the object depth slab rather than clipped, because the projection depth row affects only z-buffer ordering, not screen position. Rhino re-fits the rendering near/far planes to the visible scene on every redraw (shrink-wrapping them around object depth regardless of the frustum values the viewport reports), so the only depth range guaranteed to survive is the one objects themselves occupy: endpoint depths beyond the display-transformed object depth extent are compressed toward its center, while endpoints inside the slab keep exact depths for correct occlusion ordering.
- **Orthogonal axis lock:** X/Y/Z checkboxes in the panel constrain locked axes to rotate rigidly together when any one is dragged or edited, keeping orthogonal sheet pairs exactly 90 degrees apart (the undistorted-plane condition of the oblique families). Rigid rotation is the coherent rule because three mutually orthogonal axes cannot exist on a 2D sheet; checking a box snaps that axis to the nearest exact 90-degree offset from the first locked reference. Applying a preset auto-configures the locks from its orthogonal pairs (cavalier/cabinet: X+Z; military: X+Y; Hejduk: all three, since X and Z are antiparallel; axonometrics: none). The math lives in the Rhino-free `AxisOrthogonalityLock` core type.
- **Centralized state:** `ProjectionController` owns one state object per viewport, data-driven presets; the panel, commands, and toolbar buttons all mutate/read this one object (no per-entry-point logic). Applying a preset renames the viewport to the projection name and clearing restores the original name exactly.
- **Centralized navigation policy:** projection orientation is fixed for both camera-based and conduit-based viewports. Explicit orbit gestures are handled by one shared input policy independent of the conduit, currently converted to pan as an experimental UX; changing that decision must not require conduit changes.
- **Rhino-free math core:** matrix composition is pure math over `Rhino.Geometry.Transform`, unit-testable without a running Rhino.

## The projection math

Given per-axis screen angles `θx, θy, θz` (measured from vertical, Z = 0° by default) and reduction coefficients `kx, ky, kz`:

1. Each world axis unit vector `ê` maps to a 2D screen vector `v = k · (sin θ, cos θ)` — exactly what the reference Grasshopper definition computes with cos/sin multiplication and dot products.
2. The full parallel projection is the affine 4×4 matrix `M` whose upper rows encode this 3D→2D linear map, composed with the viewport's parallel-projection camera frame.
3. If `M` decomposes into rotation + per-axis scale with no shear term (within tolerance), prefer the camera path; otherwise use the conduit shear path.

## Phases

Each phase is an independent PR against `main`; dependent phases stack.

1. **Repo scaffolding** (this PR): README, license, research + plan docs, changesets release plumbing, CI workflow skeleton.
2. **Plug-in skeleton:** multi-targeted projects, plug-in loads in Rhino 8 (dev target), `Axo` command stub, Eto docked panel with static layout. CI builds all three TFMs on Windows + macOS.
3. **Axonometric core:** matrix math + camera-based application; preset buttons for isometric/dimetric/trimetric/DIN-5 in the side panel and a plug-in toolbar; unit tests for the math.
4. **Oblique core:** display-conduit shear path; cavalier/cabinet/military/Hejduk presets; visual-only warning chrome in the viewport and panel. Includes a prototyping pass on the open interaction questions below (clipping planes, snapping).
5. **Interactive axis editor:** draggable 2D axis widget, numeric inputs, per-axis coefficients, live preview; custom preset save/load.
6. **Panel-driven Make2D:** `AxoMake2D` hidden-line generation launched from the side panel, using the active viewport projection; output to visible/hidden layers. Because object picking is unreliable in sheared viewports, the command does not interactively prompt: it uses the current selection when one exists, otherwise all visible model objects. This replaces native Make2D for sheared views, since native Make2D only follows the viewport camera.
7. **Yak packaging + release automation:** yak manifest, package build in release CI, push to the Rhino package server, Rhino 6/7 `net48` build verification.
8. **Follow-ups (post-v1):** Rhino 9 WIP verification matrix; localization (Catalan/Spanish/English).

## Open interaction questions (to answer with prototypes in phase 4)

- **Clipping planes / section rendering in sheared viewports:** clipping is evaluated against the model before/independently of the display shear, so basic clipping-plane display will most likely keep working visually (the clipped result is sheared along with everything else). Section fill/hatch quality needs hands-on verification.
- **Snapping/modeling accuracy:** answered in phase 4 — see the picking-investigation appendix in [research.md](research.md). Object snaps land correctly because they are evaluated in screen space against displayed positions, but free points are resolved as unsheared camera-ray ∩ cplane and cannot be inverse-mapped for native commands through any supported API. The axonometric (shear-free) family has no such problem because it uses a real camera.
- **Editing prevention:** RhinoCommon has no per-viewport read-only/input-lock primitive. Cancelling mouse input would be incomplete because typed input, commands, scripts, and other viewports can still mutate the model. Therefore visual-only viewports should be honestly marked as preview-only rather than falsely presented as editing-disabled.

## Release engineering

- **Changesets-driven releases**, mirroring the `chat-ui` repo shape: `.changeset/` markdown files per PR, `changesets/action` select-mode → version PR → publish pipeline in `.github/workflows/release.yml`.
- The version source of truth is `package.json` (changesets requirement); a sync step in the version workflow propagates the version into `Directory.Build.props` and fails CI if they drift. The yak manifest (`yak-package/manifest.yml`) is not synced: it is a template whose `{{VERSION}}` placeholder is substituted at packaging time by the release-yak workflow using the release tag, and CI guards that the placeholder stays intact.
- Publishing produces: GitHub Release with `.rhi`/`.yak` artifacts per Rhino major version, and a `yak push` to the Rhino package server (token in org secrets).
- CHANGELOG.md follows Keep a Changelog, generated by changesets.

## Open questions for the user

1. License: initialized as MIT (matching chat-ui). SmartHopper is LGPL-3.0 and ghjson-dotnet is Apache-2.0 — confirm MIT is fine for this repo.
2. Rhino 6/7 support (`net48` build) adds real maintenance cost for very old versions. Keep it, or is Rhino 8+ acceptable for v1? (Plan currently keeps it since you asked for the lowest package-manager-compatible version.)
3. The *obliq* plug-in (MIT, Rhino 8) already implements part of the oblique use case. Worth studying/adopting code from (MIT-licensed, attribution required) — or do you prefer a clean-room implementation? The interactive axis editor, axonometric generality, coefficients, and preset system go well beyond its scope either way.
