---
"rhino3d-viewparallelprojtoolkit": patch
---

Rework the projected construction grid in visual-only viewports to cover the visible viewport at any zoom level instead of ending at the fixed document grid extent. The visible frustum rectangle is inverse-mapped onto the construction plane and grid lines are generated over exactly that preimage; when zooming out would densify lines below a few pixels the spacing is coarsened in thick-frequency steps (CAD-style thinning), and construction axes now span the full viewport like native Rhino. Grid line depths are compressed into the frustum rather than clipped, which removes the horizontal coverage band that appeared when zooming out — the projection's depth row affects only z-buffer ordering, not screen position, and endpoints near the model keep exact depths so occlusion against objects stays correct where it matters.
