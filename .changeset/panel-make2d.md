---
"rhino3d-viewparallelprojtoolkit": minor
---

Panel-driven hidden-line drawing (Make2D) for arbitrary parallel projections: uses Rhino's exact HiddenLineDrawing engine on geometry pre-transformed by the projection matrix, so occlusion ordering is geometrically correct for any axonometric or oblique spec. Output goes to ParallelProjMake2D::Visible / ::Hidden layers (dashed hidden lines when the linetype exists). Available via the ParallelProjectionMake2D command and a panel button; requires Rhino 8+ (HiddenLineDrawing does not exist in the Rhino 6/7 SDK).
