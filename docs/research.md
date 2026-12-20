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

- **Axonometric family (isometric, dimetric, trimetric, DIN-5):** pure rotations of a parallel camera — fully supported natively by positioning the camera. These views remain completely accurate for modeling, snapping, and picking.

DIN-5 requires special mention because it is often taught beside oblique construction methods. Formally it is a **specific orthogonal dimetric axonometric projection**: its exact coefficients are `Kx = Kz = 2√2/3` and `Ky = √2/3`, paired with the exact DIN axis angles. Those values satisfy the shear-free condition, so DIN-5 is camera-realizable even though an arbitrary choice of axis angles and coefficients is generally oblique (Pohlke's theorem). It must not be grouped with the visual-only oblique presets merely because its manual construction is sometimes presented in that context.

**Normalized DIN-5 coefficients.** Because the exact coefficients are in the ratio exactly `2:1`, the standard drafting convention — documented in the DIN 5 / ISO 5456-3 literature and the derived national standards (GOST 2.317-69, UNE 1-031-75) — normalizes them to `Kx = Kz = 1`, `Ky = 0.5`. This is a uniform rescale of the *same* orthographic projection enlarged by the factor `1/(2√2/3) ≈ 1.06`, not an approximation: uniform scaling preserves row orthogonality and equal row norm, so the shear-free invariant and the derived camera frame are unchanged, and viewport zoom absorbs the scale. What drafting literature approximates are the axis *angles* (`7°10′ ≈ atan(1/8)`, `41°25′ ≈ atan(7/8)` for ruler construction); the plug-in keeps the exact angles `acos(−1/8)` and `acos(−√7/4)` regardless. The normalized form is what the plug-in uses: it is the standard measuring convention (X/Z measure true length, Y measures half), and it lands exactly on the axis editor snap rings.

For every orthogonal axonometric preset, axis angles and coefficients are dependent rather than independent. With Z vertical and coefficients normalized so `Kz = 1`, the shear-free constraints are:

```text
Kx²·sin(θx)·cos(θx) + Ky²·sin(θy)·cos(θy) = 0
Kx²·(sin²θx - cos²θx) + Ky²·(sin²θy - cos²θy) = 1
```

The plug-in therefore uses these camera-realizable named values:

- **Dimetric:** the common 2:1 axonometric/illustration geometry, `θx = 243.43494882292201°`, `θy = 116.56505117707799°`, `Kx = Ky = √(5/6)`, `Kz = 1`. This is intentionally distinct from the DIN-5 standardized dimetric projection. On rounded values: because axis angles and coefficients are jointly constrained, every exact orthographic axonometric can round *either* its coefficients *or* its angles, never both. The classic architecture/drafting texts (e.g. the CMU axonometric tables) do publish round-ratio dimetrics — `1:1:¾` with axes at `36°50′`, `1:1:½` at `41°25′` (the DIN-5 family), `¾:¾:1` at `13°38′` — but their exact angles are irrational minutes. The plug-in's 2:1 dimetric instead keeps the exact digital-illustration angle geometry (`atan(1/2)` receding axes, the pixel-art standard) at the price of the irrational coefficient ratio `√(5/6)`; no uniform rescaling makes that ratio round.
- **Trimetric:** no single standardized trimetric exists — literature treats trimetric as the open everything-different family and constructs specimens graphically rather than tabulating standard values. The preset uses a canonical valid example with pairwise axis angles X/Z = 105°, Y/Z = 120°, X/Y = 135°: `θx = 255°`, `θy = 120°`, `Kx = √(√3/2)`, `Ky = √(1/2)`, `Kz = 1`. Rounded coefficients are therefore not a literature-backed option here either; round pairwise angles are the more meaningful spec-facing simplification.

Rounded values copied from drafting tables are often inconsistent because the tables round angles and coefficients independently. Even small independent rounding can fail the row-orthogonality or equal-row-norm invariant and silently reclassify the projection as oblique. Named orthographic presets must therefore use internally consistent exact values, and numeric UI needs enough decimal places not to destroy them.

True oblique projections (cavalier, cabinet, military, Hejduk, and any projection whose matrix includes shear) are **not** representable by any camera position. However, they are achievable through a documented RhinoCommon technique:

- **Display-pipeline transform injection:** a display conduit can push an arbitrary 4×4 transform onto the pipeline's model-transform stack, so any projection expressible as a 4×4 matrix — which includes every parallel projection — can be rendered. This is confirmed by McNeel forum answers and by two real implementations:
  - *AxonOblique* (Menno Deij-van Rijswijk, 2014, Rhino 5) — axonometric + oblique projections.
  - *obliq* (criticalsoftware-lab, MIT license, Rhino 8, distributed through the Rhino Package Manager) — non-destructive military/cabinet oblique projections via exactly this conduit-shear technique.

### Consequences and limitations (important, verified against real implementations)

1. **Visual-only distortion.** The shear is applied at render time; geometry is never modified (non-destructive, as desired). But because Rhino's picking/snapping math still uses the un-sheared camera, **users cannot model accurately inside a sheared viewport**. This is inherent to the technique — the obliq plug-in documents the same limitation. The intended workflow is: model in a normal viewport, use the projected viewport for visualization and output. This limitation does not apply to camera-realizable axonometric projections, including exact DIN-5.
2. **Editing cannot be robustly prohibited per viewport through public RhinoCommon APIs.** Rhino has document/read-only and object-locking concepts, but no supported per-viewport input read-only mode. Selectively cancelling mouse input would still be bypassed by typed coordinates, keyboard commands, scripting, and edits initiated from other viewports, so it would create false confidence. The correct interim UX is explicit visual warning chrome in sheared viewports; the correct root-cause improvement would be projection-aware inverse picking/input remapping if Rhino's architecture permits it.
3. **Make2D / line-drawing output** from a sheared projection requires a custom hidden-line computation applying the same affine map (implemented as `ParallelProjectionMake2D`). Because object picking is unreliable in visual-only viewports, the command must not interactively prompt there; it uses objects already selected in a normal viewport when present, otherwise all visible model objects.
4. **Viewport label menu integration** (the blue viewport title drop-down): RhinoCommon does **not** expose a public API for plug-ins to add entries to that menu. Decision (per product owner): no named-view registration — projections live as presets in the plug-in's side panel and toolbar buttons, plus a Rhino command (e.g. `ParallelProjection`).
5. **Interactive 2D axis editor panel:** fully feasible with Eto.Forms (cross-platform, the same UI stack SmartHopper uses) using a custom `Drawable` control with mouse drag handling, numeric angle inputs, and per-axis coefficient fields.
6. **Both Mac and Windows** can be supported since RhinoCommon + Eto are cross-platform; CI on GitHub `windows-latest`/`macos-latest` runners can compile both.

### Summary verdict

Everything requested is feasible, with two honest caveats: sheared (oblique) viewports are visualization-only (no accurate snapping/modeling inside them — inherent to Rhino's architecture, same as every existing implementation), and direct injection into the viewport label menu is not a public API, so integration is through our own panel, toolbar and command UI.

## Appendix: free-point picking investigation (phase 4 prototype outcome)

The phase-4 prototype investigated whether free-point input (e.g. clicking a point on the grid while running `Polyline`) can be inverse-mapped so the picked point matches the position the user visually sees in a sheared viewport. Findings:

1. **Why object snaps appear to work while free points do not.** Object snapping is evaluated in screen space against the positions at which geometry is actually drawn — and the display transform includes the pushed projection shear — so endpoint/midpoint snaps land on visually correct positions. Free points are different: Rhino resolves them as *camera ray ∩ construction plane* using the parked (unsheared) camera frustum, completely bypassing the display transform. Hence the asymmetry users observe.
2. **No input hook exists for native commands.** RhinoCommon exposes `MouseCallback` observe/cancel interception, but offers no API to rewrite pick results, mouse coordinates, or the ray/cplane math inside native commands such as `Polyline`. Inverse-mapping is therefore implementable only inside plug-in-owned point-input commands, never retrofitted onto Rhino's.
3. **Camera re-decomposition cannot fix it in general.** Because the pipeline composition `Camera · DisplayTransform` can be re-factored freely without changing the rendered image, one can ask whether a rigid parked camera exists for which Rhino's unsheared `ray ∩ cplane` coincides with the visually correct point. The exactness condition is that the shear displacement `(T−I)P` be parallel to the camera direction for every point `P` of the construction plane. For a pure shear this forces the camera direction onto the oblique projector direction, which over-determines the two screen rows of the decomposition (two independent row constraints, one free shear vector) — no exact solution exists for arbitrary oblique matrices. Rotating the construction plane cannot help either: correct pick positions fill the entire z=0 plane, so any plane producing them would have to be z=0 itself, which is the already-failing case.
4. **An affine cursor-position remap is theoretically exact but unsafe.** Both the correct map and Rhino's pick map are affine isomorphisms between the screen plane and the cplane, so a fixed per-frame affine correction of input coordinates would make native picking exact. However RhinoCommon does not expose coordinate rewriting in `MouseCallback`, and even injected at a lower level it would indiscriminately remap snapping, zoom/pan gestures, and selection, which rely on different coordinate semantics. Not recommended.
5. **Verdict:** visual-only viewports remain honestly preview-only. Users who need to model use the orthographic (camera-realizable) presets or a normal viewport; accurate output from oblique views is covered by `ParallelProjectionMake2D`. A numeric exploration of depth-row freedom in the decomposition remains open as a low-priority research experiment, with the additional caveat that object manipulation semantics (gumball, drag directions) would stay visually inconsistent even if point picking were solved.
