---
"axonometrytoolkit": patch
---

Cover the viewport with the adaptive grid in camera-based axonometric views. Isometric, dimetric, trimetric, and DIN-5 projections apply through a real parallel camera, which previously left Rhino's finite document grid in place — zooming out past its fixed extent left the viewport fringes empty. These viewports now enable the display conduit in a grid-only mode that draws the same viewport-covering adaptive grid and spanning construction axes used by visual-only projections, without pushing any model transform, parking the camera, or showing visual-only chrome, so snapping, modeling, navigation, and the native world-axis icon all remain accurate and native.
