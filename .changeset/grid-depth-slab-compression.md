---
"axonometrytoolkit": patch
---

Fix grid coverage collapsing to a band around the model when zooming stops. Rhino re-fits the rendering near/far planes to the visible scene on every redraw, shrink-wrapping them around object depth regardless of the frustum values the viewport reports — so compressed grid endpoints targeting the reported frustum range were hard-clipped in the final render. Grid and axis endpoint depths are now compressed into the display-transformed object depth slab, the only range guaranteed to survive the re-fit, keeping full viewport coverage at any zoom level while endpoints near the model keep exact depths for correct occlusion.
