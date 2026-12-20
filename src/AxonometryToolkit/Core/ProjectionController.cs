using System;
using System.Collections.Generic;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace AxonometryToolkit.Core
{
    /// <summary>
    /// Per-viewport projection state: which preset/spec is applied and through which mechanism.
    /// </summary>
    public sealed class ProjectionSettings
    {
        /// <summary>Viewport that owns these settings.</summary>
        public Guid ViewportId { get; set; } = Guid.Empty;

        /// <summary>Currently applied projection specification, or null when disabled.</summary>
        public ProjectionPreset Active { get; set; }

        /// <summary>Whether a projection is currently enabled for the viewport.</summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// True when the active projection is applied through the display conduit
        /// (visual-only; snapping/modeling inaccurate). False for camera-based axonometric.
        /// </summary>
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
        /// <summary>Shared projection controller instance.</summary>
        public static ProjectionController Instance { get; } = new ProjectionController();

        private readonly Dictionary<Guid, ProjectionSettings> _settings = new Dictionary<Guid, ProjectionSettings>();
        private readonly Dictionary<Guid, CameraSnapshot> _savedCamera = new Dictionary<Guid, CameraSnapshot>();
        private readonly Dictionary<Guid, string> _savedViewportNames = new Dictionary<Guid, string>();

        private ProjectionController() { }

        /// <summary>Raised after projection settings have been applied or cleared.</summary>
        public event EventHandler SettingsChanged;

        /// <summary>Gets or creates the projection settings object for a viewport.</summary>
        /// <param name="viewportId">Viewport identifier.</param>
        public ProjectionSettings ForViewport(Guid viewportId)
        {
            ProjectionSettings settings;
            if (!_settings.TryGetValue(viewportId, out settings))
            {
                settings = new ProjectionSettings { ViewportId = viewportId };
                _settings[viewportId] = settings;
            }
            return settings;
        }

        /// <summary>Attempts to read existing projection settings without creating a state entry.</summary>
        /// <param name="viewportId">Viewport identifier.</param>
        /// <param name="settings">Existing settings when present.</param>
        internal bool TryGetViewportSettings(Guid viewportId, out ProjectionSettings settings)
        {
            return _settings.TryGetValue(viewportId, out settings);
        }

        /// <summary>Applies (or re-applies) the given projection to the viewport.</summary>
        /// <param name="doc">Document that owns the view.</param>
        /// <param name="view">View whose active viewport receives the projection.</param>
        /// <param name="preset">Projection specification to apply.</param>
        public void Apply(RhinoDoc doc, RhinoView view, ProjectionPreset preset)
        {
            if (doc == null || view == null || preset == null)
                return;

            RhinoViewport vp = view.ActiveViewport;
            if (vp == null)
                return;

            ProjectionSettings settings = ForViewport(vp.Id);
            bool hadProjection = settings.Enabled && settings.Active != null;
            if (!hadProjection)
            {
                RememberCamera(vp);
                RememberViewportName(vp);
            }

            settings.Active = preset.Clone();
            settings.Enabled = true;
            vp.Name = ProjectionPresets.DisplayNameFor(preset);

            BoundingBox focusBox = doc.Objects.BoundingBoxVisible;
            if (preset.IsShearFree)
            {
                ApplyCamera(vp, preset, focusBox);

                // Camera-based projections are fully modelable, but the finite document grid
                // still ends when zooming out past its extent. The conduit in grid-only mode
                // covers the viewport adaptively without touching geometry or navigation.
                ProjectionConduit.Instance.SetGridOnly(doc, view);
            }
            else
            {
                bool hadConduitProjection = ProjectionConduit.Instance.HasProjection(vp.Id);
                ProjectionCamera.EnsureObliqueSheetCamera(vp, focusBox);
                ProjectionConduit.Instance.SetProjection(doc, view, preset, hadConduitProjection);
                if (!hadConduitProjection)
                    ProjectionConduit.Instance.ZoomProjectionExtents(doc, view);
            }

            view.Redraw();
            RaiseChanged();
        }

        /// <summary>Removes any projection from the viewport, restoring the camera if needed.</summary>
        /// <param name="doc">Document that owns the view.</param>
        /// <param name="view">View to clear.</param>
        public void Clear(RhinoDoc doc, RhinoView view)
        {
            if (view == null)
                return;

            RhinoViewport vp = view.ActiveViewport;
            if (vp == null)
                return;

            ProjectionConduit.Instance.ClearViewport(vp.Id, view);
            RestoreCameraIfSaved(vp);
            RestoreViewportNameIfSaved(vp);

            ProjectionSettings settings = ForViewport(vp.Id);
            settings.Enabled = false;
            settings.Active = null;
            view.Redraw();
            RaiseChanged();
        }

        private void ApplyCamera(RhinoViewport vp, ProjectionPreset preset, BoundingBox focusBox)
        {
            double[] cameraX;
            double[] cameraY;
            double[] cameraDirection;
            if (!ProjectionMath.TryGetAxonometricCamera(
                    preset.ThetaX, preset.ThetaY, preset.ThetaZ, preset.Kx, preset.Ky, preset.Kz,
                    out cameraX, out cameraY, out cameraDirection))
                return;

            Vector3d direction = new Vector3d(cameraDirection[0], cameraDirection[1], cameraDirection[2]);
            Vector3d up = new Vector3d(cameraY[0], cameraY[1], cameraY[2]);
            ProjectionCamera.ApplyOrientation(vp, direction, up, focusBox);
            vp.ZoomExtents();
            ProjectionCamera.AlignTargetWithViewDirection(vp, focusBox);
        }

        private void RememberCamera(RhinoViewport vp)
        {
            if (_savedCamera.ContainsKey(vp.Id))
                return;

            _savedCamera[vp.Id] = CameraSnapshot.Capture(vp);
        }

        private void RememberViewportName(RhinoViewport vp)
        {
            if (!_savedViewportNames.ContainsKey(vp.Id))
                _savedViewportNames[vp.Id] = vp.Name;
        }

        private void RestoreViewportNameIfSaved(RhinoViewport vp)
        {
            string name;
            if (!_savedViewportNames.TryGetValue(vp.Id, out name))
                return;

            _savedViewportNames.Remove(vp.Id);
            vp.Name = name;
        }

        private void RestoreCameraIfSaved(RhinoViewport vp)
        {
            CameraSnapshot snapshot;
            if (!_savedCamera.TryGetValue(vp.Id, out snapshot))
                return;

            _savedCamera.Remove(vp.Id);
            using (snapshot)
                snapshot.Restore(vp);
        }

        private void RaiseChanged()
        {
            EventHandler handler = SettingsChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        /// <summary>
        /// Full camera/frustum snapshot. Parking and projection-camera placement are internal
        /// implementation details; clearing a projection must return the user's viewport to
        /// the camera state it had before the first projection was applied.
        /// </summary>
        private sealed class CameraSnapshot : IDisposable
        {
            private ViewportInfo _projection;

            private CameraSnapshot(ViewportInfo projection, Point3d targetPoint)
            {
                _projection = projection;
                TargetPoint = targetPoint;
            }

            private Point3d TargetPoint { get; }

            internal static CameraSnapshot Capture(RhinoViewport vp)
            {
                return new CameraSnapshot(new ViewportInfo(vp), vp.CameraTarget);
            }

            internal void Restore(RhinoViewport vp)
            {
                if (_projection == null || _projection.Disposed)
                    return;

                vp.SetViewProjection(_projection, false);
                vp.SetCameraTarget(TargetPoint, false);
            }

            /// <inheritdoc />
            public void Dispose()
            {
                if (_projection == null)
                    return;

                _projection.Dispose();
                _projection = null;
            }
        }
    }
}
