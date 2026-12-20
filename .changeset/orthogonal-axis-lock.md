---
"parallelprojtoolkit": minor
---

Add orthogonal axis locking to the custom-projection editor. X/Y/Z lock checkboxes constrain checked axes to rotate rigidly together when any of them is dragged or edited numerically, keeping orthogonal sheet pairs exactly 90 degrees apart — the undistorted-plane condition of the oblique families. Checking a box snaps that axis to the nearest exact 90-degree offset from the first locked reference axis. Applying a preset auto-configures the checkboxes from its orthogonal pairs: cavalier/cabinet lock X+Z, military locks X+Y, Hejduk locks all three (X and Z are antiparallel on the same line, so Y is orthogonal to both), and the axonometric presets lock nothing.
