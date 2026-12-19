using System;
using System.Collections.Generic;
using Rhino;
using Rhino.Display;
using Rhino.Geometry;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// Display conduit that pushes the projection shear onto the pipeline model-transform
    /// stack so geometry is drawn in the oblique/parallel projection without being modified.
    ///
    /// The push/pop channel choreography and the calculate-bounding-box expansion follow the
    /// approach of the MIT-licensed "obliq" plug-in (criticalsoftware-lab/obliq), generalized
    /// here to arbitrary parallel-projection matrices and multiple viewports.
    ///
    /// Limitation (inherent to Rhino): the camera math used for picking/snapping is NOT
    /// sheared, so modeling inside a sheared viewport is inaccurate — visual output only.
    /// </summary>
    public sealed class ProjectionConduit : DisplayConduit
    {
        public static ProjectionConduit Instance { get; } = new ProjectionConduit();

        private readonly Dictionary<Guid, Transform> _transforms = new Dictionary<Guid, Transform>();
        private int _pushCount;

        private ProjectionConduit() { }

        /// <summary>Enables the conduit and binds a projection matrix to a viewport.</summary>
        public void SetProjection(Guid viewportId, ProjectionPreset preset)
        {
            Matrix4 m = ProjectionMath.BuildModelTransform(
                preset.ThetaX, preset.ThetaY, preset.ThetaZ, preset.Kx, preset.Ky, preset.Kz);
            _transforms[viewportId] = ToTransform(m);
            Enabled = true;
        }

        public void ClearViewport(Guid viewportId)
        {
            _transforms.Remove(viewportId);
            if (_transforms.Count == 0)
                Enabled = false;
        }

        public bool HasProjection(Guid viewportId) => _transforms.ContainsKey(viewportId);

        private bool TryGetTransform(RhinoViewport vp, out Transform xf)
        {
            xf = Transform.Identity;
            return vp != null && _transforms.TryGetValue(vp.Id, out xf);
        }

        protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e)
        {
            Transform xf;
            if (!TryGetTransform(e.Viewport, out xf))
                return;

            // RhinoCommon has no pipeline-closed notifier; unwind leftover pushes here.
            PopAll(e.Display);

            // Expand the scene bounding box for the shear so nothing is culled/clipped.
            BoundingBox bbox = e.BoundingBox;
            if (bbox.IsValid)
            {
                BoundingBox sheared = bbox;
                sheared.Transform(xf);
                e.IncludeBoundingBox(sheared);
            }
        }

        protected override void CalculateBoundingBoxZoomExtents(CalculateBoundingBoxEventArgs e)
        {
            Transform xf;
            if (!TryGetTransform(e.Viewport, out xf))
                return;
            BoundingBox bbox = e.BoundingBox;
            if (bbox.IsValid)
            {
                BoundingBox shown = bbox;
                shown.Transform(xf);
                e.IncludeBoundingBox(shown);
            }
        }

        protected override void PreDrawObjects(DrawEventArgs e)
        {
            Transform xf;
            if (!TryGetTransform(e.Viewport, out xf))
                return;
            PopAll(e.Display);
            Push(e.Display, xf);
        }

        protected override void PreDrawObject(DrawObjectEventArgs e)
        {
            Transform xf;
            if (!TryGetTransform(e.Viewport, out xf))
                return;
            if (_pushCount == 0)
                Push(e.Display, xf);
        }

        protected override void PostDrawObjects(DrawEventArgs e)
        {
            Transform xf;
            if (!TryGetTransform(e.Viewport, out xf))
                return;
            Pop(e.Display);
        }

        protected override void DrawForeground(DrawEventArgs e)
        {
            Transform xf;
            if (!TryGetTransform(e.Viewport, out xf))
                return;
            // Selection highlights and dots must follow the shear.
            Push(e.Display, xf);
        }

        protected override void DrawOverlay(DrawEventArgs e)
        {
            Transform xf;
            if (!TryGetTransform(e.Viewport, out xf))
                return;
            Pop(e.Display);
            Push(e.Display, xf);
        }

        private void Push(DisplayPipeline dp, Transform xf)
        {
            dp.PushModelTransform(xf);
            _pushCount++;
        }

        private void Pop(DisplayPipeline dp)
        {
            if (_pushCount <= 0)
                return;
            if (!dp.ModelTransformIsIdentity)
                dp.PopModelTransform();
            _pushCount--;
        }

        private void PopAll(DisplayPipeline dp)
        {
            while (_pushCount > 0)
                Pop(dp);
        }

        internal static Transform ToTransform(Matrix4 m)
        {
            Transform t = Transform.Identity;
            t.M00 = m.M00; t.M01 = m.M01; t.M02 = m.M02; t.M03 = m.M03;
            t.M10 = m.M10; t.M11 = m.M11; t.M12 = m.M12; t.M13 = m.M13;
            t.M20 = m.M20; t.M21 = m.M21; t.M22 = m.M22; t.M23 = m.M23;
            t.M30 = m.M30; t.M31 = m.M31; t.M32 = m.M32; t.M33 = m.M33;
            return t;
        }
    }
}
