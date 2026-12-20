---
"rhino3d-viewparallelprojtoolkit": patch
---

Normalize DIN-5 coefficients to the standard drafting values `Kx = Kz = 1`, `Ky = 0.5`. Because the exact DIN coefficients are in the ratio exactly 2:1, this is a uniform rescale of the same orthographic projection (the ~1.06 enlargement cited in the DIN 5 / ISO 5456-3 literature), not an approximation: the axis angles, shear-free invariant, and camera frame are unchanged, so DIN-5 remains fully camera-realizable and modelable while its coefficients now land exactly on the axis editor snap rings and measure true/half length on the sheet.
