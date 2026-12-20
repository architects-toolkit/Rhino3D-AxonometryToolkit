using System;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// Camera invariants shared by the controller and display conduit. Projection cameras are
    /// free to pan, zoom, and change clipping depth, but their orientation is fixed while the
    /// projection is active.
    /// </summary>
    internal static class ProjectionCamera
    {
        private static readonly Vector3d ObliqueSheetDirection = new Vector3d(0.0, 0.0, -1.0);
        private static readonly Vector3d ObliqueSheetUp = new Vector3d(0.0, 1.0, 0.0);

        /// <summary>
        /// Places the viewport in the fixed top-view parallel sheet camera used by conduit
        /// projections, aligns the target with the view direction, and locks orientation.
        /// </summary>
        /// <param name="vp">Viewport to update.</param>
        /// <param name="focusBox">Scene box used to choose a coherent target depth.</param>
        internal static void EnsureObliqueSheetCamera(RhinoViewport vp, BoundingBox focusBox)
        {
            if (vp == null)
                return;

            vp.ChangeToParallelProjection(true);
            EnsureOrientation(vp, ObliqueSheetDirection, ObliqueSheetUp);
            AlignTargetWithViewDirection(vp, focusBox);
            LockOrientation(vp);
        }

        /// <summary>
        /// Applies an arbitrary parallel-camera orientation and locks it without locking pan
        /// or zoom. Existing user location/frustum state is otherwise preserved.
        /// </summary>
        /// <param name="vp">Viewport to update.</param>
        /// <param name="direction">Camera viewing direction.</param>
        /// <param name="up">Camera up direction.</param>
        /// <param name="focusBox">Scene box used to choose a coherent target depth.</param>
        internal static void ApplyOrientation(
            RhinoViewport vp,
            Vector3d direction,
            Vector3d up,
            BoundingBox focusBox)
        {
            if (vp == null)
                return;

            vp.ChangeToParallelProjection(true);
            EnsureOrientation(vp, direction, up);
            AlignTargetWithViewDirection(vp, focusBox);
            LockOrientation(vp);
        }

        /// <summary>
        /// Restores the fixed sheet orientation if a view-editing path bypasses Rhino's camera
        /// locks. Location and frustum are deliberately untouched so pan/zoom are preserved.
        /// </summary>
        /// <param name="vp">Viewport to correct.</param>
        internal static void EnforceObliqueSheetOrientation(RhinoViewport vp)
        {
            if (vp != null)
                EnsureOrientation(vp, ObliqueSheetDirection, ObliqueSheetUp);
        }

        /// <summary>
        /// Aligns the target exactly with the camera direction without moving the camera.
        /// Rhino's navigation code expects this invariant even though parallel views render
        /// correctly with a geometrically inconsistent target.
        /// </summary>
        /// <param name="vp">Viewport to update.</param>
        /// <param name="focusBox">Preferred scene box for target depth.</param>
        internal static void AlignTargetWithViewDirection(RhinoViewport vp, BoundingBox focusBox)
        {
            Vector3d direction = vp.CameraDirection;
            if (!direction.IsValid || direction.IsZero)
                return;

            direction.Unitize();
            Point3d location = vp.CameraLocation;
            double distance = 0.0;

            if (focusBox.IsValid)
            {
                Vector3d toCenter = focusBox.Center - location;
                distance = toCenter * direction;
            }

            if (!IsUsableDistance(distance))
            {
                Vector3d toTarget = vp.CameraTarget - location;
                distance = toTarget * direction;
            }

            if (!IsUsableDistance(distance) && focusBox.IsValid)
                distance = Math.Max(focusBox.Diagonal.Length, 1.0);

            if (!IsUsableDistance(distance))
                return;

            Point3d target = location + direction * distance;
            vp.SetCameraTarget(target, false);
        }

        private static void EnsureOrientation(RhinoViewport vp, Vector3d direction, Vector3d up)
        {
            if ((vp.CameraDirection - direction).Length > 1e-9)
                vp.SetCameraDirection(direction, false);
            if ((vp.CameraUp - up).Length > 1e-9)
                vp.CameraUp = up;
        }

        private static void LockOrientation(RhinoViewport vp)
        {
            using (ViewportInfo info = new ViewportInfo(vp))
            {
                if (info.IsCameraDirectionLocked && info.IsCameraUpLocked)
                    return;

                info.IsCameraDirectionLocked = true;
                info.IsCameraUpLocked = true;
                vp.SetViewProjection(info, false);
            }
        }

        private static bool IsUsableDistance(double distance)
        {
            return !double.IsNaN(distance)
                && !double.IsInfinity(distance)
                && distance > 1e-9;
        }
    }
}
