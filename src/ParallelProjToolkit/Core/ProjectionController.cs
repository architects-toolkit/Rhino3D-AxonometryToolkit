using System;
using System.Collections.Generic;
using Rhino;
using Rhino.Display;
using Rhino.Geometry;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// Per-viewport projection state: which preset/spec is applied and through which mechanism.
    /// </summary>
    public sealed class ProjectionSettings
    {
        public Guid ViewportId { get; set; } = Guid.Empty;
        public ProjectionPreset Active { get; set; }
        public bool Enabled { get; set; }

        /// <summary>True when the active projection is applied through the display conduit
        /// (visual-only; snapping/modeling inaccurate). False for camera-based axonometric.</summary>
        public bool IsVisualOnly => Enabled && Active != null && !Active.IsShearFree;
    }

    /// <summary>
    /// Central owner of all projection state. The panel, commands and toolbar buttons all
    /// mutate/read this single object — no per-entry-point logic. Applies the active
    /// projection to a viewport either by positioning a parallel camera (shear-free
    /// axonometric family, fully modelable) or through the display conduit (oblique family,
    /// visual-only).
    /// </summary>
    public sealed class ProjectionController
    {
        public static ProjectionController Instance { get; } = new ProjectionController();

        private readonly Dictionary<Guid, ProjectionSettings> _settings = new Dictionary<Guid, ProjectionSettings>();
        private readonly Dictionary<Guid, Transform> _savedCamera = new Dictionary<Guid, Transform>();

        private ProjectionController() { }

        public event EventHandler SettingsChanged;

        public ProjectionSettings ForViewport(Guid viewportId)
        {
            ProjectionSettings s;
            if (!_settings.TryGetValue(viewportId, out s))
            {
                s = new ProjectionSettings { ViewportId = viewportId };
                _settings[viewportId] = s;
            }
            return s;
        }

        /// <summary>Applies (or re-applies) the given projection to the viewport.</summary>
        public void Apply(RhinoDoc doc, RhinoView view, ProjectionPreset preset)
        {
            if (doc == null || view == null || preset == null)
                return;

            RhinoViewport vp = view.ActiveViewport;
            ProjectionSettings settings = ForViewport(vp.Id);
            settings.Active = preset.Clone();
            settings.Enabled = true;

            if (preset.IsShearFree)
            {
                ProjectionConduit.Instance.ClearViewport(vp.Id);
                ApplyCamera(vp, preset);
            }
            else
            {
                RestoreCameraIfSaved(vp);
                vp.ChangeToParallelProjection(true);
                // Oblique projections need a camera looking straight at the sheet plane.
                // The conduit shear is defined for a top-view camera looking down -Z.
                Point3d loc = vp.CameraLocation;
                vp.SetCameraDirection(new Vector3d(0.0, 0.0, -1.0), false);
                vp.SetCameraLocation(new Point3d(loc.X, loc.Y, loc.Z), false);
                vp.CameraUp = new Vector3d(0.0, 1.0, 0.0);
                ProjectionConduit.Instance.SetProjection(vp.Id, preset);
            }

            view.Redraw();
            RaiseChanged();
        }

        /// <summary>Removes any projection from the viewport, restoring the camera if needed.</summary>
        public void Clear(RhinoDoc doc, RhinoView view)
        {
            if (view == null)
                return;
            RhinoViewport vp = view.ActiveViewport;
            ProjectionConduit.Instance.ClearViewport(vp.Id);
            RestoreCameraIfSaved(vp);
            ProjectionSettings settings = ForViewport(vp.Id);
            settings.Enabled = false;
            settings.Active = null;
            view.Redraw();
            RaiseChanged();
        }

        private void ApplyCamera(RhinoViewport vp, ProjectionPreset preset)
        {
            double[] cx, cy, cd;
            if (!ProjectionMath.TryGetAxonometricCamera(
                    preset.ThetaX, preset.ThetaY, preset.ThetaZ, preset.Kx, preset.Ky, preset.Kz,
                    out cx, out cy, out cd))
                return;

            RememberCamera(vp);

            vp.ChangeToParallelProjection(true);
            Vector3d dir = new Vector3d(cd[0], cd[1], cd[2]);
            Vector3d up = new Vector3d(cy[0], cy[1], cy[2]);
            vp.SetCameraDirection(dir, false);
            vp.CameraUp = up;
            vp.ZoomExtents();
        }

        private void RememberCamera(RhinoViewport vp)
        {
            if (_savedCamera.ContainsKey(vp.Id))
                return;
            // Store the camera frame as a plane-to-plane restorable transform snapshot:
            // for v1 we only remember that a camera existed; restoration reverts to a
            // default top parallel view (refinement: full frustum persistence).
            _savedCamera[vp.Id] = Transform.Identity;
        }

        private void RestoreCameraIfSaved(RhinoViewport vp)
        {
            // v1: restoring means removing the conduit override; the viewport keeps a normal
            // parallel camera. Full camera restoration is a refinement tracked in the plan.
            _savedCamera.Remove(vp.Id);
        }

        private void RaiseChanged()
        {
            EventHandler h = SettingsChanged;
            if (h != null)
                h(this, EventArgs.Empty);
        }
    }
}
