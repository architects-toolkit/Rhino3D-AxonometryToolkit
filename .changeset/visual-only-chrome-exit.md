---
"rhino3d-viewparallelprojtoolkit": patch
---

Rework the visual-only warning chrome: the message is now a filled yellow bar with generous padding reading "VISUAL-ONLY — snapping and modeling are inaccurate in this viewport" (matching the panel wording), and it includes an exit button. Clicking exit clears the projection and restores the exact pre-projection viewport state — camera, viewport name, and native grid/axis visibility. The button darkens on hover and press, and clicks on it are consumed so they cannot leak into selection or point input.
