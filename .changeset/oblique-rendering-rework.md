---
"rhino3d-viewparallelprojtoolkit": minor
---

Rework visual-only oblique viewport rendering around a parked-camera architecture: the real camera is parked around the whole model while pan/zoom input is redirected into a virtual view transform, so navigation no longer destabilizes the projection and geometry is no longer culled by an unsheared frustum. Oblique viewports now draw the construction-plane grid through the projection transform using the document's grid colors (thin/thick lines plus X/Y/Z axis colors, falling back to appearance settings) instead of Rhino's unsheared native grid, and the native world-axis icon is replaced by a projection-aware axis triad so all viewport decoration matches the projected geometry.
