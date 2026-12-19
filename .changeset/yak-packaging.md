---
"rhino3d-viewparallelprojtoolkit": minor
---

Yak packaging and release automation: manifest template with plug-in metadata and icon, plus a manual release-yak workflow modeled on SmartHopper's pipeline that builds all Rhino generations (rh6/7 net48, rh8 net7.0, rh9 net8.0) for Windows and macOS, produces per-distribution .yak packages, uploads them as artifacts, and optionally pushes to the test or production yak server (requires a YAK_AUTH_TOKEN repository secret).
