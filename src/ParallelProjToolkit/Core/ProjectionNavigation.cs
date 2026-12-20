using System;
using Rhino.Display;
using Rhino.Geometry;
using Rhino.UI;

namespace ParallelProjToolkit.Core
{
    /// <summary>How an explicit orbit/rotate gesture is handled in a fixed parallel projection.</summary>
    internal enum ProjectionOrbitInputPolicy
    {
        /// <summary>Consume the gesture without moving the camera.</summary>
        Block,

        /// <summary>Consume the rotation and apply the equivalent lateral pan instead.</summary>
        ConvertToPan,
    }

    /// <summary>
    /// Projection-wide mouse navigation policy. This is deliberately independent of the
    /// display conduit: camera-based axonometric projections and sheared conduit projections
    /// must obey the same rule that projection orientation cannot be changed by viewport input.
    /// </summary>
    internal static class ProjectionNavigation
    {
        private static readonly OrbitInputMouseCallback MouseCallback = new OrbitInputMouseCallback();

        /// <summary>
        /// Active orbit-input policy. Conversion is the current experimental UX; keeping the
        /// policy centralized makes it a one-line product decision rather than a conduit detail.
        /// </summary>
        internal static ProjectionOrbitInputPolicy OrbitInputPolicy { get; set; } = ProjectionOrbitInputPolicy.ConvertToPan;

        /// <summary>Starts observing viewport mouse input.</summary>
        internal static void Initialize()
        {
            MouseCallback.Enabled = true;
        }

        /// <summary>Stops observing viewport mouse input and forgets any in-progress gesture.</summary>
        internal static void Shutdown()
        {
            MouseCallback.Enabled = false;
            MouseCallback.Reset();
        }

        /// <summary>Returns true when a Rhino view-rotation command is on the command stack.</summary>
        internal static bool IsRotationCommandRunning()
        {
            Guid[] commandStack = Rhino.Commands.Command.GetCommandStack();
            if (commandStack == null || commandStack.Length == 0)
                return false;

            for (int i = commandStack.Length - 1; i >= 0; i--)
            {
                string name = Rhino.Commands.Command.LookupCommandName(commandStack[i], true);
                if (string.IsNullOrEmpty(name))
                    continue;

                if (string.Equals(name, "RotateView", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "RotateCamera", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "TiltView", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

#if DEBUG
        private static void DebugLog(string message)
        {
            if (!string.Equals(
                Environment.GetEnvironmentVariable("PARALLELPROJ_INPUT_DEBUG"),
                "1",
                StringComparison.Ordinal))
                return;

            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ParallelProjToolkit-input-debug.txt"),
                    DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + " " + message + "\n");
            }
            catch (System.IO.IOException)
            {
            }
        }
#endif

        private static bool TryGetProjectedViewport(
            MouseCallbackEventArgs e,
            out RhinoView view,
            out RhinoViewport viewport)
        {
            view = e.View;
            viewport = view != null ? view.ActiveViewport : null;
            if (viewport == null)
                return false;

            ProjectionSettings settings;
            return ProjectionController.Instance.TryGetViewportSettings(viewport.Id, out settings)
                && settings.Enabled
                && settings.Active != null;
        }

        private static void PanParallelViewport(RhinoViewport viewport, System.Drawing.Point previous, System.Drawing.Point current)
        {
            if (viewport == null || viewport.Size.Width <= 0 || viewport.Size.Height <= 0)
                return;

            double left;
            double right;
            double bottom;
            double top;
            double near;
            double far;
            if (!viewport.GetFrustum(out left, out right, out bottom, out top, out near, out far))
                return;

            double dx = current.X - previous.X;
            double dy = current.Y - previous.Y;
            Vector3d pan = -viewport.CameraX * (dx * (right - left) / viewport.Size.Width)
                + viewport.CameraY * (dy * (top - bottom) / viewport.Size.Height);
            if (!pan.IsValid || pan.IsZero)
                return;

            Point3d location = viewport.CameraLocation + pan;
            Point3d target = viewport.CameraTarget + pan;
            viewport.SetCameraLocations(target, location);
        }

        /// <summary>
        /// Tracks viewport rotation gestures. Right-drag is consumed in projected viewports and
        /// remapped to one consistent pan behavior because Rhino otherwise treats it as rotation
        /// in non-standard parallel cameras but as pan in standard orthographic views.
        /// </summary>
        private sealed class OrbitInputMouseCallback : MouseCallback
        {
            private bool _tracking;
            private bool _rotationCommandGesture;
            private Guid _viewportId;
            private MouseButton _button;
            private System.Drawing.Point _previousPoint;
            private bool _hasPreviousPoint;
            private int _totalDragDistanceSquared;
            private const int DragThresholdSquared = 16;

            internal void Reset()
            {
                _tracking = false;
                _rotationCommandGesture = false;
                _viewportId = Guid.Empty;
                _button = MouseButton.None;
                _hasPreviousPoint = false;
                _totalDragDistanceSquared = 0;
            }

            /// <inheritdoc />
            protected override void OnMouseDown(MouseCallbackEventArgs e)
            {
                bool rotationCommandGesture = IsRotationCommandRunning()
                    && (e.MouseButton & MouseButton.Left) != MouseButton.None;
                bool potentialCtrlRightOrbit = (e.MouseButton & MouseButton.Right) != MouseButton.None;
                if (!rotationCommandGesture && !potentialCtrlRightOrbit)
                    return;

                RhinoView view;
                RhinoViewport viewport;
                if (!TryGetProjectedViewport(e, out view, out viewport))
                {
#if DEBUG
                    if ((e.MouseButton & MouseButton.Right) != MouseButton.None || rotationCommandGesture)
                        DebugLog("mouse-down not-projected button=" + e.MouseButton + " ctrl=" + e.CtrlKeyDown + " point=" + e.ViewportPoint);
#endif
                    return;
                }

#if DEBUG
                DebugLog("mouse-down projected button=" + e.MouseButton + " ctrl=" + e.CtrlKeyDown + " rotateCommand=" + rotationCommandGesture + " point=" + e.ViewportPoint);
#endif
                _tracking = true;
                _rotationCommandGesture = rotationCommandGesture;
                _viewportId = viewport.Id;
                _button = e.MouseButton;
                _previousPoint = e.ViewportPoint;
                _hasPreviousPoint = true;
                _totalDragDistanceSquared = 0;
            }

            /// <inheritdoc />
            protected override void OnMouseMove(MouseCallbackEventArgs e)
            {
                if (!_tracking)
                {
                    bool rotationCommandGesture = IsRotationCommandRunning()
                        && (e.MouseButton & MouseButton.Left) != MouseButton.None;
                    bool rightDragStart = (e.MouseButton & MouseButton.Right) != MouseButton.None;
                    if (!rotationCommandGesture && !rightDragStart)
                        return;

                    RhinoView startView;
                    RhinoViewport startViewport;
                    if (!TryGetProjectedViewport(e, out startView, out startViewport))
                        return;

                    // Some Rhino input paths do not surface a modifier+right mouse-down to
                    // MouseCallback even though the subsequent drag is reported. Treat the first
                    // pressed-button move as the beginning of the gesture so conversion does not
                    // depend on delivery ordering of the mouse-down event.
                    _tracking = true;
                    _rotationCommandGesture = rotationCommandGesture;
                    _viewportId = startViewport.Id;
                    _button = e.MouseButton;
                    _previousPoint = e.ViewportPoint;
                    _hasPreviousPoint = true;
                    _totalDragDistanceSquared = 0;
                }

                RhinoView view;
                RhinoViewport viewport;
                if (!TryGetProjectedViewport(e, out view, out viewport) || viewport.Id != _viewportId)
                {
                    Reset();
                    return;
                }

                bool rightDrag = (_button & MouseButton.Right) != MouseButton.None;
                if (!_rotationCommandGesture && !rightDrag)
                    return;

                // Cancel rotation at the beginning of Rhino's input pipeline. The actual pan is
                // applied in OnEndMouseMove because continuous rotation commands can rewrite the
                // camera after this early callback even when cancellation suppresses rotation itself.
                e.Cancel = true;
            }

            /// <inheritdoc />
            protected override void OnEndMouseMove(MouseCallbackEventArgs e)
            {
                if (!_tracking)
                    return;

                RhinoView view;
                RhinoViewport viewport;
                if (!TryGetProjectedViewport(e, out view, out viewport) || viewport.Id != _viewportId)
                {
                    Reset();
                    return;
                }

                System.Drawing.Point previous = _hasPreviousPoint ? _previousPoint : e.ViewportPoint;
                System.Drawing.Point current = e.ViewportPoint;
                int deltaX = current.X - previous.X;
                int deltaY = current.Y - previous.Y;
                if (deltaX != 0 || deltaY != 0)
                    _totalDragDistanceSquared += deltaX * deltaX + deltaY * deltaY;
                _previousPoint = current;
                _hasPreviousPoint = true;

                bool rightDrag = (_button & MouseButton.Right) != MouseButton.None;
                if (!_rotationCommandGesture && !rightDrag)
                    return;

                if (OrbitInputPolicy == ProjectionOrbitInputPolicy.ConvertToPan)
                {
                    if (!ProjectionConduit.Instance.TryPanVirtualView(viewport, previous, current))
                        PanParallelViewport(viewport, previous, current);
                    view.Redraw();
#if DEBUG
                    DebugLog("orbit-converted pan from=" + previous + " to=" + current + " buttons=" + e.MouseButton);
#endif
                }

                e.Cancel = true;
            }

            /// <inheritdoc />
            protected override void OnMouseUp(MouseCallbackEventArgs e)
            {
#if DEBUG
                DebugLog("mouse-up-begin button=" + e.MouseButton + " tracking=" + _tracking);
#endif
                EndGesture(e);
            }

            /// <inheritdoc />
            protected override void OnEndMouseUp(MouseCallbackEventArgs e)
            {
#if DEBUG
                DebugLog("mouse-up-end button=" + e.MouseButton + " tracking=" + _tracking);
#endif
                EndGesture(e);
            }

            private void EndGesture(MouseCallbackEventArgs e)
            {
                // Without this, consuming every mouse-move makes Rhino interpret the release of a
                // pan drag as a simple right-click and opens the viewport context menu.
                if (_tracking && _totalDragDistanceSquared >= DragThresholdSquared)
                    e.Cancel = true;

                Reset();
            }
        }
    }
}
