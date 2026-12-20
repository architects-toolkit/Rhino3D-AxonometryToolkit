using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using Rhino;
using Rhino.ApplicationSettings;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.UI;

namespace AxonometryToolkit.Core
{
    /// <summary>
    /// Debug-only per-frame pipeline diagnostics, enabled by setting the AXONOMETRY_FRAMELOG
    /// environment variable. Writes one line per conduit channel invocation with the viewport
    /// frustum values Rhino reports at that point in the frame, so the per-redraw near/far
    /// re-fit behavior can be observed empirically.
    /// </summary>
    internal static class FrameLog
    {
        private static readonly string Path = System.Environment.GetEnvironmentVariable("AXONOMETRY_FRAMELOG");
        private static int _frame;

        internal static bool Active
        {
            get { return !string.IsNullOrEmpty(Path); }
        }

        internal static void ResetFrame()
        {
            _frame++;
        }

        internal static void Write(string channel, RhinoViewport vp, string extra)
        {
            if (!Active || vp == null)
                return;

            try
            {
                double left;
                double right;
                double bottom;
                double top;
                double near;
                double far;
                if (!vp.GetFrustum(out left, out right, out bottom, out top, out near, out far))
                    return;

                string line = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:HH:mm:ss.fff} f{1} {2,-22} L={3:F3} R={4:F3} B={5:F3} T={6:F3} N={7:F5} F={8:F3} cam={9:F2},{10:F2},{11:F2} {12}",
                    DateTime.Now,
                    _frame,
                    channel,
                    left,
                    right,
                    bottom,
                    top,
                    near,
                    far,
                    vp.CameraLocation.X,
                    vp.CameraLocation.Y,
                    vp.CameraLocation.Z,
                    extra);
                File.AppendAllText(Path, line + "\n");
            }
            catch
            {
                // Diagnostics must never affect the pipeline.
            }
        }
    }

    /// <summary>
    /// Display conduit that pushes a generalized parallel-projection transform onto the
    /// pipeline model-transform stack so geometry is drawn projected without being modified.
    /// </summary>
    /// <remarks>
    /// The camera-parking and virtual-navigation architecture follows the MIT-licensed
    /// <c>obliq</c> plug-in (copyright Critical Software Lab), generalized here to arbitrary
    /// parallel-projection matrices, multiple viewports, construction-plane drawing, and the
    /// projected world-axis icon. Rhino still evaluates picking and snapping against the
    /// unsheared camera, so conduit-projected viewports are visualization output rather than
    /// accurate modeling views.
    /// </remarks>
    public sealed class ProjectionConduit : DisplayConduit
    {
        /// <summary>Shared conduit instance for all projected viewports.</summary>
        public static ProjectionConduit Instance { get; } = new ProjectionConduit();

        private readonly Dictionary<Guid, ProjectedViewportState> _states = new Dictionary<Guid, ProjectedViewportState>();
        private readonly NavigationMouseCallback _mouseCallback;

        private ProjectionConduit()
        {
            _mouseCallback = new NavigationMouseCallback(this);
        }

        /// <summary>
        /// Enables the conduit and binds a projection matrix to a viewport.
        /// </summary>
        /// <param name="doc">Document that owns the viewport.</param>
        /// <param name="view">View whose active viewport receives the projection.</param>
        /// <param name="preset">Projection specification to render.</param>
        /// <param name="preserveViewTransform">
        /// True to preserve the user's virtual zoom/pan when updating an already projected viewport.
        /// </param>
        public void SetProjection(RhinoDoc doc, RhinoView view, ProjectionPreset preset, bool preserveViewTransform)
        {
            if (doc == null || view == null || preset == null)
                return;

            RhinoViewport vp = view.ActiveViewport;
            if (vp == null)
                return;

            Matrix4 m = ProjectionMath.BuildModelTransform(
                preset.ThetaX, preset.ThetaY, preset.ThetaZ, preset.Kx, preset.Ky, preset.Kz);

            ProjectedViewportState state;
            bool isNew = !_states.TryGetValue(vp.Id, out state);
            if (isNew)
                state = new ProjectedViewportState(vp.Id);

            state.Active = true;
            state.Document = doc;
            state.GridOnly = false;
            state.CanonicalProjectionTransform = ToTransform(m);
            state.ProjectionTransform = state.CanonicalProjectionTransform;
            if (!preserveViewTransform)
                state.ViewTransform = Transform.Identity;

            // A changed projection changes the world-space extent and depth distribution of
            // the rendered scene, so the parked camera must be recalculated even when the
            // user's virtual zoom/pan is preserved.
            state.Parked = false;
            state.ParkBox = BoundingBox.Empty;
            state.UpdateDisplayTransform();

            CaptureAndSuppressNativeEnvironment(vp, state);

            _states[vp.Id] = state;
            Enabled = true;
            _mouseCallback.Enabled = true;
        }

        /// <summary>
        /// Enables the conduit in grid-only mode for a camera-based (shear-free) projection.
        /// The real camera already produces the projection, so no model transform is ever
        /// pushed and navigation stays fully native; the conduit only replaces the finite
        /// document grid and axes with viewport-covering adaptive equivalents. Because the
        /// rendered geometry is untransformed, snapping and modeling remain accurate and no
        /// visual-only chrome is shown.
        /// </summary>
        /// <param name="doc">Document that owns the viewport.</param>
        /// <param name="view">View whose active viewport receives the grid coverage.</param>
        public void SetGridOnly(RhinoDoc doc, RhinoView view)
        {
            if (doc == null || view == null)
                return;

            RhinoViewport vp = view.ActiveViewport;
            if (vp == null)
                return;

            ProjectedViewportState state;
            bool isNew = !_states.TryGetValue(vp.Id, out state);
            if (isNew)
                state = new ProjectedViewportState(vp.Id);

            state.Active = true;
            state.Document = doc;
            state.GridOnly = true;
            state.CanonicalProjectionTransform = Transform.Identity;
            state.ProjectionTransform = Transform.Identity;
            state.ViewTransform = Transform.Identity;
            state.Parked = false;
            state.ParkBox = BoundingBox.Empty;
            state.CameraIsVirtual = false;
            state.NavigationGestureActive = false;
            state.DisposeVirtualCamera();
            state.UpdateDisplayTransform();

            CaptureAndSuppressNativeEnvironment(vp, state);

            _states[vp.Id] = state;
            Enabled = true;
            _mouseCallback.Enabled = true;
        }

        /// <summary>Removes a projection binding from a viewport.</summary>
        /// <param name="viewportId">Viewport identifier.</param>
        /// <param name="view">Optional live view used to restore frame display attributes.</param>
        public void ClearViewport(Guid viewportId, RhinoView view)
        {
            ProjectedViewportState state;
            if (_states.TryGetValue(viewportId, out state))
            {
                state.Active = false;
                RestoreNativeEnvironment(view, state);
                _states.Remove(viewportId);
            }

            if (_states.Count == 0)
            {
                Enabled = false;
                _mouseCallback.Enabled = false;
            }
        }

        /// <summary>Returns true when a viewport currently has a conduit projection.</summary>
        /// <param name="viewportId">Viewport identifier.</param>
        public bool HasProjection(Guid viewportId) => _states.ContainsKey(viewportId);

        /// <summary>
        /// Applies a lateral pan directly to the virtual view transform of a conduit-projected
        /// viewport. This keeps the parked real camera stable instead of moving it and relying
        /// on a later re-park to fold the gesture back into virtual navigation state.
        /// </summary>
        /// <param name="viewport">Projected viewport.</param>
        /// <param name="previous">Previous viewport point.</param>
        /// <param name="current">Current viewport point.</param>
        /// <returns>True when the virtual view transform was updated.</returns>
        internal bool TryPanVirtualView(
            RhinoViewport viewport,
            System.Drawing.Point previous,
            System.Drawing.Point current)
        {
            ProjectedViewportState state;
            if (!TryGetState(viewport, out state) || viewport.Size.Width <= 0 || viewport.Size.Height <= 0)
                return false;

            // Grid-only viewports never push the view transform, so virtual panning would be
            // invisible; callers must fall back to panning the real camera instead.
            if (state.GridOnly)
                return false;

            double left;
            double right;
            double bottom;
            double top;
            double near;
            double far;
            if (!viewport.GetFrustum(out left, out right, out bottom, out top, out near, out far))
                return false;

            double dx = current.X - previous.X;
            double dy = current.Y - previous.Y;
            if (dx == 0.0 && dy == 0.0)
                return true;

            Transform viewTransform = state.ViewTransform;
            viewTransform.M03 += dx * (right - left) / viewport.Size.Width;
            viewTransform.M13 -= dy * (top - bottom) / viewport.Size.Height;
            state.ViewTransform = viewTransform;
            state.UpdateDisplayTransform();
            return true;
        }

#if DEBUG
        /// <summary>Returns compact internal state for debug diagnostics.</summary>
        /// <param name="viewportId">Viewport identifier.</param>
        internal string GetDebugStateDiagnostics(Guid viewportId)
        {
            ProjectedViewportState state;
            if (!_states.TryGetValue(viewportId, out state))
                return "<none>";

            Transform view = state.ViewTransform;
            return string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "SavedGrid={0} SavedAxes={1} SavedWorldAxes={2} FrameDrawGrid={3} FrameDrawAxes={4} FrameDrawZAxis={5} Parked={6} ViewTransform=[[{7:G6},{8:G6},{9:G6},{10:G6}],[{11:G6},{12:G6},{13:G6},{14:G6}],[{15:G6},{16:G6},{17:G6},{18:G6}]] GridOnly={19}",
                state.SavedConstructionGridVisible,
                state.SavedConstructionAxesVisible,
                state.SavedWorldAxesVisible,
                state.FrameDisplayDrawGrid,
                state.FrameDisplayDrawGridAxes,
                state.FrameDisplayDrawZAxis,
                state.Parked,
                view.M00, view.M01, view.M02, view.M03,
                view.M10, view.M11, view.M12, view.M13,
                view.M20, view.M21, view.M22, view.M23,
                state.GridOnly)
                + string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    " ParkBox=({0:G6},{1:G6},{2:G6})-({3:G6},{4:G6},{5:G6})",
                    state.ParkBox.Min.X, state.ParkBox.Min.Y, state.ParkBox.Min.Z,
                    state.ParkBox.Max.X, state.ParkBox.Max.Y, state.ParkBox.Max.Z)
                + string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    " AttrsWorldAxes={0} ForegroundWorldAxes={1}",
                    state.FrameDisplayDrawWorldAxes,
                    state.ForegroundDrawWorldAxes);
        }
#endif

        /// <summary>
        /// Frames the objects after projection. This is used when a projection is first applied;
        /// subsequent live edits preserve the user's virtual zoom and pan instead.
        /// </summary>
        /// <param name="doc">Document that owns the viewport.</param>
        /// <param name="view">View to zoom.</param>
        public void ZoomProjectionExtents(RhinoDoc doc, RhinoView view)
        {
            if (doc == null || view == null)
                return;

            RhinoViewport vp = view.ActiveViewport;
            ProjectedViewportState state;
            if (vp == null || !_states.TryGetValue(vp.Id, out state))
                return;

            BoundingBox box = doc.Objects.BoundingBoxVisible;
            if (!box.IsValid)
                return;

            NormalizeProjectionDepth(state, box);
            box.Transform(state.ProjectionTransform);
            vp.ZoomBoundingBox(box);
            ProjectionCamera.AlignTargetWithViewDirection(vp, box);
            state.Parked = false;
        }

        private bool TryGetState(RhinoViewport vp, out ProjectedViewportState state)
        {
            state = null;
            return vp != null && _states.TryGetValue(vp.Id, out state) && state.Active;
        }

        /// <summary>
        /// Rescales and recenters only the depth row of the projection so the transformed
        /// scene stays inside the depth range Rhino already allocates for the untransformed
        /// scene. Positive uniform depth scaling preserves occlusion ordering exactly while
        /// leaving the two screen rows, and therefore the visible projection, unchanged.
        /// </summary>
        private static void NormalizeProjectionDepth(ProjectedViewportState state, BoundingBox model)
        {
            if (!model.IsValid)
                return;

            Transform canonical = state.CanonicalProjectionTransform;
            double dx = canonical.M20;
            double dy = canonical.M21;
            double dz = canonical.M22;
            if (Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dz) < 1e-12)
                return;

            double minimumDepth = double.MaxValue;
            double maximumDepth = double.MinValue;
            for (int xIndex = 0; xIndex <= 1; xIndex++)
            for (int yIndex = 0; yIndex <= 1; yIndex++)
            for (int zIndex = 0; zIndex <= 1; zIndex++)
            {
                double x = xIndex == 0 ? model.Min.X : model.Max.X;
                double y = yIndex == 0 ? model.Min.Y : model.Max.Y;
                double z = zIndex == 0 ? model.Min.Z : model.Max.Z;
                double depth = dx * x + dy * y + dz * z;
                minimumDepth = Math.Min(minimumDepth, depth);
                maximumDepth = Math.Max(maximumDepth, depth);
            }

            double depthExtent = maximumDepth - minimumDepth;
            double diagonal = model.Diagonal.Length;
            if (!IsFinite(depthExtent) || !IsFinite(diagonal) || depthExtent <= 1e-12 || diagonal <= 1e-12)
                return;

            double targetExtent = 0.5 * diagonal;
            double scale = Math.Min(1.0, targetExtent / depthExtent);
            double depthCenter = 0.5 * (minimumDepth + maximumDepth);
            double worldDepthCenter = 0.5 * (model.Min.Z + model.Max.Z);

            Transform normalized = canonical;
            normalized.M20 = canonical.M20 * scale;
            normalized.M21 = canonical.M21 * scale;
            normalized.M22 = canonical.M22 * scale;
            normalized.M23 = worldDepthCenter - scale * depthCenter;
            state.ProjectionTransform = normalized;
            state.UpdateDisplayTransform();
        }

        /// <inheritdoc />
        protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e)
        {
            ProjectedViewportState state;
            if (!TryGetState(e.Viewport, out state))
                return;

            // RhinoCommon has no pipeline-closed notifier. The overlay push left over from the
            // previous frame is unwound here, at the first conduit channel of the new frame.
            PopAll(e.Display, state);

            if (state.Document == null)
                state.Document = e.RhinoDoc;

            BoundingBox model = e.RhinoDoc != null ? e.RhinoDoc.Objects.BoundingBoxVisible : BoundingBox.Empty;
            if (!state.GridOnly)
            {
                bool modelEscaped = model.IsValid && (!state.ParkBox.IsValid || !state.ParkBox.Contains(model));
                if (!state.NavigationGestureActive
                    && (!state.Parked || !CameraFrame.Of(e.Viewport).SameAs(state.ParkFrame) || modelEscaped))
                    RequestPark(state);

                if (model.IsValid)
                    NormalizeProjectionDepth(state, model);
            }

            BoundingBox bbox = e.BoundingBox;
            if (bbox.IsValid)
            {
                BoundingBox projected = bbox;
                projected.Transform(state.ProjectionTransform);
                e.IncludeBoundingBox(projected);
            }

            if (FrameLog.Active)
            {
                FrameLog.ResetFrame();
                string extra = state.GridOnly ? "gridonly" : "parked=" + state.Parked;
                if (model.IsValid)
                {
                    Vector3d dir = e.Viewport.CameraDirection;
                    Point3d cam = e.Viewport.CameraLocation;
                    double dmin = double.MaxValue;
                    double dmax = double.MinValue;
                    for (int xi = 0; xi <= 1; xi++)
                    for (int yi = 0; yi <= 1; yi++)
                    for (int zi = 0; zi <= 1; zi++)
                    {
                        Point3d corner = new Point3d(
                            xi == 0 ? model.Min.X : model.Max.X,
                            yi == 0 ? model.Min.Y : model.Max.Y,
                            zi == 0 ? model.Min.Z : model.Max.Z);
                        double d = (corner - cam) * dir;
                        dmin = Math.Min(dmin, d);
                        dmax = Math.Max(dmax, d);
                    }

                    extra += string.Format(
                        CultureInfo.InvariantCulture,
                        " objdepth=[{0:F3},{1:F3}]",
                        dmin,
                        dmax);
                }

                FrameLog.Write("CalculateBoundingBox", e.Viewport, extra);
            }

            // Rhino draws its unprojected grid as part of the background before objects are
            // drawn. Suppress that pass only for the duration of this frame, then restore the
            // live viewport properties before input or viewport UI can observe them.
            SuppressNativeEnvironment(e.Viewport, e.Display, state);
        }

        /// <inheritdoc />
        protected override void CalculateBoundingBoxZoomExtents(CalculateBoundingBoxEventArgs e)
        {
            ProjectedViewportState state;
            if (!TryGetState(e.Viewport, out state))
                return;

            BoundingBox bbox = e.BoundingBox;
            if (bbox.IsValid)
            {
                BoundingBox shown = bbox;
                shown.Transform(state.DisplayTransform);
                e.IncludeBoundingBox(shown);
            }
        }

        /// <inheritdoc />
        protected override void PreDrawObjects(DrawEventArgs e)
        {
            ProjectedViewportState state;
            if (!TryGetState(e.Viewport, out state))
                return;

            // Safety net in case CalculateBoundingBox was skipped this frame.
            PopAll(e.Display, state);
            Push(e.Display, state);
            FrameLog.Write("PreDrawObjects", e.Viewport, string.Empty);

            // The construction plane is background viewport chrome, not scene geometry.
            // Disabling depth access prevents coplanar grid/axis z-fighting and prevents the
            // long guide lines from writing depth that could interfere with subsequently drawn objects.
            e.Display.PushDepthWriting(false);
            e.Display.PushDepthTesting(false);
            try
            {
                DrawProjectedConstructionPlane(e, state, true, false);
            }
            finally
            {
                e.Display.PopDepthTesting();
                e.Display.PopDepthWriting();
            }
        }

        /// <inheritdoc />
        protected override void PreDrawObject(DrawObjectEventArgs e)
        {
            ProjectedViewportState state;
            if (!TryGetState(e.Viewport, out state))
                return;

            // The pipeline may reset the model transform between objects.
            if (state.PushCount == 0)
                Push(e.Display, state);
        }

        /// <inheritdoc />
        protected override void PostDrawObjects(DrawEventArgs e)
        {
            ProjectedViewportState state;
            if (!TryGetState(e.Viewport, out state))
                return;

            FrameLog.Write("PostDrawObjects", e.Viewport, string.Empty);

            // Draw the construction axes after objects so Rhino's line batching cannot let the
            // coincident grid lines overwrite them. Depth testing still applies against the
            // objects drawn in this frame, while the axes themselves do not write depth.
            e.Display.PushDepthWriting(false);
            try
            {
                DrawProjectedConstructionPlane(e, state, false, true);
            }
            finally
            {
                e.Display.PopDepthWriting();
            }

            Pop(e.Display, state);
        }

        /// <inheritdoc />
        protected override void DrawForeground(DrawEventArgs e)
        {
            ProjectedViewportState state;
            if (!TryGetState(e.Viewport, out state))
                return;

            DrawForegroundEventArgs foreground = e as DrawForegroundEventArgs;
            if (foreground != null)
            {
#if DEBUG
                DisplayPipelineAttributes.ViewDisplayAttributes attrs = e.Display.DisplayPipelineAttributes.ViewSpecificAttributes;
                state.FrameDisplayDrawWorldAxes = attrs.DrawWorldAxes;
                state.ForegroundDrawWorldAxes = foreground.DrawWorldAxes;
#endif
                // Grid-only viewports are camera-accurate, so the native world-axis icon
                // already shows the true projected orientation and must not be replaced.
                if (!state.GridOnly)
                    foreground.DrawWorldAxes = false;
            }

            // Selection highlights and selection dots are drawn after this channel and must
            // follow the same projected transform as unselected objects.
            Push(e.Display, state);
        }

        /// <inheritdoc />
        protected override void DrawOverlay(DrawEventArgs e)
        {
            ProjectedViewportState state;
            if (!TryGetState(e.Viewport, out state))
                return;

            // Pop the foreground push if it is still on the stack, then push fresh for
            // overlay drawing (dynamic draw, gumballs, and other feedback geometry).
            Pop(e.Display, state);
            if (!state.GridOnly)
            {
                if (state.SavedWorldAxesVisible)
                    DrawProjectedWorldAxes(e, state);
                DrawVisualOnlyWarning(e, state);
            }

            Push(e.Display, state);
        }

        private static void Push(DisplayPipeline dp, ProjectedViewportState state)
        {
            // Grid-only viewports render through their real camera: the model transform must
            // stay identity so geometry, snapping and modeling remain accurate.
            if (state.GridOnly)
                return;

            dp.PushModelTransform(state.DisplayTransform);
            state.PushCount++;
        }

        private static void Pop(DisplayPipeline dp, ProjectedViewportState state)
        {
            if (state.PushCount <= 0)
                return;

            // If the pipeline already reset its stack there is nothing of ours left to pop;
            // only drop the count so the tracked stack never underflows.
            if (!dp.ModelTransformIsIdentity)
                dp.PopModelTransform();
            state.PushCount--;
        }

        private static void PopAll(DisplayPipeline dp, ProjectedViewportState state)
        {
            while (state.PushCount > 0)
                Pop(dp, state);
        }

        private static void CaptureAndSuppressNativeEnvironment(RhinoViewport vp, ProjectedViewportState state)
        {
            if (vp == null || state == null)
                return;

            if (!state.NativeVisibilityCaptured)
            {
                state.SavedConstructionGridVisible = vp.ConstructionGridVisible;
                state.SavedConstructionAxesVisible = vp.ConstructionAxesVisible;
                state.SavedWorldAxesVisible = vp.WorldAxesVisible;
                state.NativeVisibilityCaptured = true;
            }

            vp.ConstructionGridVisible = false;
            vp.ConstructionAxesVisible = false;

            // The native world-axis icon is accurate for camera-based grid-only viewports, so
            // it stays visible there; only transform-projected viewports need it replaced.
            vp.WorldAxesVisible = state.GridOnly && state.SavedWorldAxesVisible;
        }

        private static void SuppressNativeEnvironment(
            RhinoViewport vp,
            DisplayPipeline dp,
            ProjectedViewportState state)
        {
            if (vp == null || dp == null || state == null)
                return;

            DisplayPipelineAttributes.ViewDisplayAttributes attrs = dp.DisplayPipelineAttributes.ViewSpecificAttributes;
            state.FrameDisplayDrawGrid = attrs.DrawGrid;
            state.FrameDisplayDrawGridAxes = attrs.DrawGridAxes;
            state.FrameDisplayDrawZAxis = attrs.DrawZAxis;

            // Rhino draws the native grid and axes before object channels and outside the
            // model-transform stack. They must remain off for the whole projected session;
            // merely toggling them during one frame is not reliable across pipeline versions
            // and view-capture paths. The saved values are the user's restore preferences and
            // also control the projected replacements drawn by this conduit.
            CaptureAndSuppressNativeEnvironment(vp, state);
        }

        private static void RestoreNativeVisibility(RhinoViewport vp, ProjectedViewportState state)
        {
            if (vp == null || state == null || !state.NativeVisibilityCaptured)
                return;

            vp.ConstructionGridVisible = state.SavedConstructionGridVisible;
            vp.ConstructionAxesVisible = state.SavedConstructionAxesVisible;
            vp.WorldAxesVisible = state.SavedWorldAxesVisible;
            state.NativeVisibilityCaptured = false;
        }

        private static void RestoreNativeEnvironment(RhinoView view, ProjectedViewportState state)
        {
            if (state == null)
                return;

            RhinoViewport vp = view != null ? view.ActiveViewport : null;
            RestoreNativeVisibility(vp, state);
            state.DisposeVirtualCamera();
        }

        private static void DrawProjectedConstructionPlane(
            DrawEventArgs e,
            ProjectedViewportState state,
            bool includeGrid,
            bool includeAxes)
        {
            ConstructionPlane constructionPlane = e.Viewport.GetConstructionPlane();
            if (constructionPlane == null)
                return;

            bool showGrid = includeGrid && state.SavedConstructionGridVisible && state.FrameDisplayDrawGrid && constructionPlane.ShowGrid;
            bool showAxes = includeAxes && state.SavedConstructionAxesVisible && state.FrameDisplayDrawGridAxes && constructionPlane.ShowAxes;
            if (!showGrid && !showAxes)
                return;

            double spacing = constructionPlane.GridSpacing;
            int lineCount = Math.Max(2, constructionPlane.GridLineCount);
            if (!IsFinite(spacing) || spacing <= 1e-9)
                return;

            int halfCount = lineCount / 2;
            double extent = halfCount * spacing;
            Plane plane = constructionPlane.Plane;
            int thickFrequency = constructionPlane.ThickLineFrequency;
            Color thinColor = EffectiveGridColor(constructionPlane.ThinLineColor, AppearanceSettings.GridThinLineColor);
            Color thickColor = EffectiveGridColor(constructionPlane.ThickLineColor, AppearanceSettings.GridThickLineColor);
            Color xAxisColor = EffectiveGridColor(constructionPlane.GridXColor, AppearanceSettings.GridXAxisLineColor);
            Color yAxisColor = EffectiveGridColor(constructionPlane.GridYColor, AppearanceSettings.GridYAxisLineColor);
            Color zAxisColor = EffectiveGridColor(constructionPlane.GridZColor, AppearanceSettings.GridZAxisLineColor);
            RhinoDoc planeDoc = state.Document != null ? state.Document : e.RhinoDoc;
            BoundingBox modelBox = planeDoc != null ? planeDoc.Objects.BoundingBoxVisible : BoundingBox.Empty;
            ProjectedGridClipper clipper = ProjectedGridClipper.Create(e.Viewport, state.DisplayTransform, modelBox);

            // The projected grid must cover the visible viewport at any zoom level. A fixed
            // document-sized grid is correct for Rhino's pinhole views but wrong for a drafting
            // projection: zooming out would leave most of the sheet empty. The visible frustum
            // rectangle is mapped back onto the construction plane and grid lines are generated
            // over exactly that preimage; when zooming out makes lines denser than a few pixels
            // the spacing is coarsened in thick-frequency steps, matching CAD drafting behavior.
            double uMin;
            double uMax;
            double vMin;
            double vMax;
            double uScale;
            double vScale;
            bool hasCoverage = clipper.TryGetPlaneCoverage(
                plane,
                out uMin,
                out uMax,
                out vMin,
                out vMax,
                out uScale,
                out vScale);

            if (showGrid)
            {
                if (hasCoverage)
                {
                    int step = thickFrequency >= 2 ? thickFrequency : 5;
                    double adaptedSpacing = spacing;
                    double frustumHeight = clipper.FrustumHeight;
                    double pxPerUnit = frustumHeight > 1e-9 ? e.Viewport.Size.Height / frustumHeight : 0.0;
                    int adaptIterations = 0;
                    while (pxPerUnit > 0.0
                        && adaptedSpacing * Math.Min(uScale, vScale) * pxPerUnit < 7.0
                        && adaptIterations < 24)
                    {
                        adaptedSpacing *= step;
                        adaptIterations++;
                    }

                    int iuMin = (int)Math.Floor(uMin / adaptedSpacing);
                    int iuMax = (int)Math.Ceiling(uMax / adaptedSpacing);
                    int ivMin = (int)Math.Floor(vMin / adaptedSpacing);
                    int ivMax = (int)Math.Ceiling(vMax / adaptedSpacing);

                    // Hard safety cap against pathological plane orientations: coarsen further
                    // rather than flooding the pipeline with line segments.
                    while ((iuMax - iuMin > 1200 || ivMax - ivMin > 1200) && adaptIterations < 32)
                    {
                        adaptedSpacing *= step;
                        adaptIterations++;
                        iuMin = (int)Math.Floor(uMin / adaptedSpacing);
                        iuMax = (int)Math.Ceiling(uMax / adaptedSpacing);
                        ivMin = (int)Math.Floor(vMin / adaptedSpacing);
                        ivMax = (int)Math.Ceiling(vMax / adaptedSpacing);
                    }

                    double margin = adaptedSpacing;
                    for (int i = iuMin; i <= iuMax; i++)
                    {
                        double offset = i * adaptedSpacing;
                        bool thick = thickFrequency == 1
                            || (thickFrequency > 1 && i % thickFrequency == 0);
                        Color color = thick ? thickColor : thinColor;
                        float thickness = thick ? 1.5f : 1.0f;
                        DrawProjectedGridLine(
                            e,
                            clipper,
                            PlanePoint(plane, offset, vMin - margin, 0.0),
                            PlanePoint(plane, offset, vMax + margin, 0.0),
                            color,
                            thickness);
                    }

                    for (int i = ivMin; i <= ivMax; i++)
                    {
                        double offset = i * adaptedSpacing;
                        bool thick = thickFrequency == 1
                            || (thickFrequency > 1 && i % thickFrequency == 0);
                        Color color = thick ? thickColor : thinColor;
                        float thickness = thick ? 1.5f : 1.0f;
                        DrawProjectedGridLine(
                            e,
                            clipper,
                            PlanePoint(plane, uMin - margin, offset, 0.0),
                            PlanePoint(plane, uMax + margin, offset, 0.0),
                            color,
                            thickness);
                    }
                }
                else
                {
                    for (int i = -halfCount; i <= halfCount; i++)
                    {
                        double offset = i * spacing;
                        bool thick = thickFrequency == 1
                            || (thickFrequency > 1 && i % thickFrequency == 0);
                        Color color = thick ? thickColor : thinColor;
                        float thickness = thick ? 1.5f : 1.0f;

                        DrawProjectedGridLine(
                            e,
                            clipper,
                            PlanePoint(plane, offset, -extent, 0.0),
                            PlanePoint(plane, offset, extent, 0.0),
                            color,
                            thickness);
                        DrawProjectedGridLine(
                            e,
                            clipper,
                            PlanePoint(plane, -extent, offset, 0.0),
                            PlanePoint(plane, extent, offset, 0.0),
                            color,
                            thickness);
                    }
                }
            }

            if (showAxes)
            {
                double axisSpan = extent;
                if (hasCoverage)
                {
                    // Native Rhino draws construction axes as viewport-spanning lines. The
                    // span from the plane origin past the farthest visible preimage corner is
                    // generous on purpose; the clipper trims the lines exactly to the frustum.
                    double centerU = (uMin + uMax) * 0.5;
                    double centerV = (vMin + vMax) * 0.5;
                    double du = uMax - uMin;
                    double dv = vMax - vMin;
                    axisSpan = Math.Sqrt(centerU * centerU + centerV * centerV)
                        + Math.Sqrt(du * du + dv * dv)
                        + spacing;
                }

                DrawProjectedGridLine(
                    e,
                    clipper,
                    PlanePoint(plane, -axisSpan, 0.0, 0.0),
                    PlanePoint(plane, axisSpan, 0.0, 0.0),
                    xAxisColor,
                    1.5f);
                DrawProjectedGridLine(
                    e,
                    clipper,
                    PlanePoint(plane, 0.0, -axisSpan, 0.0),
                    PlanePoint(plane, 0.0, axisSpan, 0.0),
                    yAxisColor,
                    1.5f);

                if (constructionPlane.ShowZAxis && state.FrameDisplayDrawZAxis)
                {
                    DrawProjectedGridLine(
                        e,
                        clipper,
                        PlanePoint(plane, 0.0, 0.0, 0.0),
                        PlanePoint(plane, 0.0, 0.0, extent),
                        zAxisColor,
                        1.5f);
                }
            }
        }

        private static Color EffectiveGridColor(Color color, Color fallback)
        {
            return color.A == 0 ? fallback : color;
        }

        private static Point3d PlanePoint(Plane plane, double x, double y, double z)
        {
            return plane.Origin + plane.XAxis * x + plane.YAxis * y + plane.ZAxis * z;
        }

        private static void DrawProjectedGridLine(
            DrawEventArgs e,
            ProjectedGridClipper clipper,
            Point3d from,
            Point3d to,
            Color color,
            float thickness)
        {
            if (color.A == 0)
                return;

            Point3d clippedFrom;
            Point3d clippedTo;
            if (!clipper.TryClip(from, to, out clippedFrom, out clippedTo))
                return;

            e.Display.DrawLine(clippedFrom, clippedTo, color, Math.Max(1, (int)Math.Round(thickness)));
        }

        /// <summary>
        /// Clips grid geometry in display-transformed camera space, then inverse-transforms the
        /// clipped endpoints so the normal pipeline model transform reproduces the clipped result.
        /// The parked camera deliberately has a tight frustum around the scene; without this step
        /// long construction-plane lines can be rejected before the shear transform is considered.
        /// </summary>
        private struct ProjectedGridClipper
        {
            private Transform _displayTransform;
            private Transform _inverseDisplayTransform;
            private Point3d _origin;
            private Vector3d _x;
            private Vector3d _y;
            private Vector3d _direction;
            private double _left;
            private double _right;
            private double _bottom;
            private double _top;
            private double _near;
            private double _far;
            private double _depthCenter;
            private double _depthHalf;
            private bool _canClip;

            /// <summary>Visible frustum width in camera-plane units, or zero when unknown.</summary>
            internal double FrustumWidth => _canClip ? _right - _left : 0.0;

            /// <summary>Visible frustum height in camera-plane units, or zero when unknown.</summary>
            internal double FrustumHeight => _canClip ? _top - _bottom : 0.0;

            internal static ProjectedGridClipper Create(
                RhinoViewport viewport,
                Transform displayTransform,
                BoundingBox model)
            {
                ProjectedGridClipper clipper = new ProjectedGridClipper();
                clipper._displayTransform = displayTransform;
                if (viewport == null)
                    return clipper;

                double left;
                double right;
                double bottom;
                double top;
                double near;
                double far;
                if (!viewport.GetFrustum(out left, out right, out bottom, out top, out near, out far))
                    return clipper;

                Vector3d direction = viewport.CameraDirection;
                if (!direction.Unitize() || direction.IsZero)
                    return clipper;

                Transform inverse;
                if (!displayTransform.TryGetInverse(out inverse))
                    return clipper;

                double xPadding = Math.Max(1e-6, Math.Abs(right - left) * 1e-7);
                double yPadding = Math.Max(1e-6, Math.Abs(top - bottom) * 1e-7);
                double zPadding = Math.Max(1e-6, Math.Abs(far - near) * 1e-7);

                clipper._inverseDisplayTransform = inverse;
                clipper._origin = viewport.CameraLocation;
                clipper._x = viewport.CameraX;
                clipper._y = viewport.CameraY;
                clipper._direction = direction;
                clipper._left = Math.Min(left, right) - xPadding;
                clipper._right = Math.Max(left, right) + xPadding;
                clipper._bottom = Math.Min(bottom, top) - yPadding;
                clipper._top = Math.Max(bottom, top) + yPadding;
                clipper._near = Math.Min(near, far) - zPadding;
                clipper._far = Math.Max(near, far) + zPadding;
                clipper._canClip = IsFinite(clipper._left)
                    && IsFinite(clipper._right)
                    && IsFinite(clipper._bottom)
                    && IsFinite(clipper._top)
                    && IsFinite(clipper._near)
                    && IsFinite(clipper._far);

                // Rhino re-fits the rendering near/far planes to the visible scene on every
                // redraw, shrink-wrapping them around object depth regardless of the frustum
                // values the viewport reports. The only depth range guaranteed to survive that
                // re-fit is the one the objects themselves occupy, measured the same way Rhino
                // measures it: display-transformed positions projected onto the camera direction.
                double slabMin = double.MaxValue;
                double slabMax = double.MinValue;
                if (model.IsValid)
                {
                    for (int xi = 0; xi <= 1; xi++)
                    for (int yi = 0; yi <= 1; yi++)
                    for (int zi = 0; zi <= 1; zi++)
                    {
                        Point3d corner = new Point3d(
                            xi == 0 ? model.Min.X : model.Max.X,
                            yi == 0 ? model.Min.Y : model.Max.Y,
                            zi == 0 ? model.Min.Z : model.Max.Z);
                        Point3d image = displayTransform * corner;
                        double depth = (image - viewport.CameraLocation) * direction;
                        slabMin = Math.Min(slabMin, depth);
                        slabMax = Math.Max(slabMax, depth);
                    }
                }

                if (slabMax - slabMin > 1e-9 && IsFinite(slabMin) && IsFinite(slabMax))
                {
                    // Inset slightly so rounding never places a compressed endpoint exactly on
                    // the re-fit boundary.
                    clipper._depthCenter = (slabMin + slabMax) * 0.5;
                    clipper._depthHalf = (slabMax - slabMin) * 0.5 * 0.98;
                }
                else
                {
                    // Empty or degenerate scene: nothing constrains the re-fit, so keep endpoints
                    // in a narrow slab around the frustum center as a conservative fallback.
                    clipper._depthCenter = (clipper._near + clipper._far) * 0.5;
                    clipper._depthHalf = (clipper._far - clipper._near) * 0.5 * 0.02;
                }

                return clipper;
            }

            /// <summary>
            /// Computes the region of a world plane whose display-transformed image covers the
            /// visible frustum rectangle. Grid lines are generated over exactly this region so
            /// the construction plane covers the viewport at any zoom level instead of ending
            /// at the fixed document grid extent. Returns false when the plane is too close to
            /// edge-on for a stable inverse map.
            /// </summary>
            /// <param name="plane">Construction plane in world coordinates.</param>
            /// <param name="uMin">Minimum visible plane-x coordinate.</param>
            /// <param name="uMax">Maximum visible plane-x coordinate.</param>
            /// <param name="vMin">Minimum visible plane-y coordinate.</param>
            /// <param name="vMax">Maximum visible plane-y coordinate.</param>
            /// <param name="uScale">Camera-plane units per plane-x unit, for pitch estimation.</param>
            /// <param name="vScale">Camera-plane units per plane-y unit, for pitch estimation.</param>
            internal bool TryGetPlaneCoverage(
                Plane plane,
                out double uMin,
                out double uMax,
                out double vMin,
                out double vMax,
                out double uScale,
                out double vScale)
            {
                uMin = uMax = vMin = vMax = uScale = vScale = 0.0;
                if (!_canClip)
                    return false;

                Vector3d du = _displayTransform * plane.XAxis;
                Vector3d dv = _displayTransform * plane.YAxis;
                Point3d originImage = _displayTransform * plane.Origin;

                double a = du * _x;
                double b = dv * _x;
                double c = du * _y;
                double d = dv * _y;
                uScale = Math.Sqrt(a * a + c * c);
                vScale = Math.Sqrt(b * b + d * d);
                if (uScale < 1e-12 || vScale < 1e-12)
                    return false;

                // Scale-invariant conditioning: the determinant ratio is independent of zoom,
                // so this only rejects genuinely near-edge-on plane orientations.
                double det = a * d - b * c;
                if (Math.Abs(det) < 1e-9 * uScale * vScale)
                    return false;

                Vector3d originDelta = originImage - _origin;
                double ox = originDelta * _x;
                double oy = originDelta * _y;

                uMin = double.MaxValue;
                uMax = double.MinValue;
                vMin = double.MaxValue;
                vMax = double.MinValue;
                for (int corner = 0; corner < 4; corner++)
                {
                    double cx = (corner & 1) == 0 ? _left : _right;
                    double cy = (corner & 2) == 0 ? _bottom : _top;
                    double dx = cx - ox;
                    double dy = cy - oy;
                    double u = (d * dx - b * dy) / det;
                    double v = (-c * dx + a * dy) / det;
                    if (!IsFinite(u) || !IsFinite(v))
                        return false;

                    uMin = Math.Min(uMin, u);
                    uMax = Math.Max(uMax, u);
                    vMin = Math.Min(vMin, v);
                    vMax = Math.Max(vMax, v);
                }

                return true;
            }

            internal bool TryClip(
                Point3d from,
                Point3d to,
                out Point3d clippedFrom,
                out Point3d clippedTo)
            {
                clippedFrom = from;
                clippedTo = to;
                if (!_canClip)
                    return true;

                Point3d displayFrom = _displayTransform * from;
                Point3d displayTo = _displayTransform * to;
                double ax;
                double ay;
                double az;
                double bx;
                double by;
                double bz;
                ToCameraCoordinates(displayFrom, out ax, out ay, out az);
                ToCameraCoordinates(displayTo, out bx, out by, out bz);

                double start = 0.0;
                double end = 1.0;
                if (!ClipAxis(ax, bx - ax, _left, _right, ref start, ref end)
                    || !ClipAxis(ay, by - ay, _bottom, _top, ref start, ref end)
                    || end - start < 1e-9)
                    return false;

                double cx = ax + (bx - ax) * start;
                double cy = ay + (by - ay) * start;
                double cz = az + (bz - az) * start;
                double dx = ax + (bx - ax) * end;
                double dy = ay + (by - ay) * end;
                double dz = az + (bz - az) * end;

                // The construction plane extends far beyond the depth range the scene occupies,
                // and Rhino re-fits the rendering near/far planes to the scene on every redraw —
                // so any endpoint depth outside the object depth slab is hard-clipped in the
                // final render, cropping coverage to a band around the model. Instead of
                // clipping, compress endpoint depths toward the slab center just enough to fit.
                // The projection's depth row does not affect screen positions at all, so the
                // lines render pixel-identical xy coverage; only z-buffer ordering is
                // approximated, and endpoints inside the slab (the region near the model, where
                // occlusion against objects actually matters) keep their exact depths.
                double maxDeviation = Math.Max(Math.Abs(cz - _depthCenter), Math.Abs(dz - _depthCenter));
                if (maxDeviation > _depthHalf && maxDeviation > 1e-12)
                {
                    double scale = _depthHalf / maxDeviation;
                    cz = _depthCenter + (cz - _depthCenter) * scale;
                    dz = _depthCenter + (dz - _depthCenter) * scale;
                }

                Point3d clippedDisplayFrom = FromCameraCoordinates(cx, cy, cz);
                Point3d clippedDisplayTo = FromCameraCoordinates(dx, dy, dz);
                clippedFrom = _inverseDisplayTransform * clippedDisplayFrom;
                clippedTo = _inverseDisplayTransform * clippedDisplayTo;
                return clippedFrom.IsValid && clippedTo.IsValid;
            }

            private void ToCameraCoordinates(Point3d point, out double x, out double y, out double depth)
            {
                Vector3d delta = point - _origin;
                x = delta * _x;
                y = delta * _y;
                depth = delta * _direction;
            }

            private Point3d FromCameraCoordinates(double x, double y, double depth)
            {
                return _origin + _x * x + _y * y + _direction * depth;
            }

            private static bool ClipAxis(
                double startValue,
                double delta,
                double minimum,
                double maximum,
                ref double start,
                ref double end)
            {
                if (Math.Abs(delta) < 1e-12)
                    return startValue >= minimum && startValue <= maximum;

                double first = (minimum - startValue) / delta;
                double second = (maximum - startValue) / delta;
                if (first > second)
                {
                    double temporary = first;
                    first = second;
                    second = temporary;
                }

                start = Math.Max(start, first);
                end = Math.Min(end, second);
                return start <= end;
            }
        }
        /// <summary>
        /// Draws the visual-only warning chrome for sheared projections in screen space: a
        /// filled yellow bar with the warning text and an exit button that returns the
        /// viewport to its pre-projection state when clicked. The exit button rectangle is
        /// cached on the viewport state for hit-testing because measuring text is only
        /// possible here, inside the display pipeline.
        /// </summary>
        /// <param name="e">Display-pipeline event arguments.</param>
        /// <param name="state">Per-viewport projection state that receives the cached exit rectangle.</param>
        private static void DrawVisualOnlyWarning(DrawEventArgs e, ProjectedViewportState state)
        {
            Size size = e.Viewport.Size;
            state.ExitButtonRect = System.Drawing.Rectangle.Empty;
            if (size.Width < 80 || size.Height < 48)
                return;

            System.Drawing.Color warning = System.Drawing.Color.FromArgb(255, 204, 0);
            System.Drawing.Rectangle border = new System.Drawing.Rectangle(1, 1, size.Width - 3, size.Height - 3);
            e.Display.Draw2dRectangle(border, warning, 2, System.Drawing.Color.Transparent);

            const string text = "VISUAL-ONLY — snapping and modeling are inaccurate in this viewport";
            const string exitText = "Exit";
            const int textHeight = 13;
            const int padH = 16;
            const int padV = 9;

            var measureAnchor = new Point2d(size.Width * 0.5, 30.0);
            System.Drawing.Rectangle measuredText = e.Display.Measure2dText(text, measureAnchor, true, 0.0, textHeight, "Arial");
            System.Drawing.Rectangle measuredExit = e.Display.Measure2dText(exitText, measureAnchor, true, 0.0, textHeight, "Arial");
            if (measuredText.IsEmpty || measuredExit.IsEmpty)
                return;

            // Widths come from the measured text, but the bar height uses the specified
            // text height directly: Measure2dText does not return a reliable pixel height
            // across pipeline implementations, which would collapse the vertical padding.
            int messageWidth = measuredText.Width + 2 * padH;
            int exitWidth = measuredExit.Width + 2 * padH;
            int barHeight = textHeight + 2 * padV;
            int barWidth = messageWidth + exitWidth;
            if (barWidth > size.Width - 12)
                return;

            int barLeft = (size.Width - barWidth) / 2;
            const int barTop = 14;
            var barRect = new System.Drawing.Rectangle(barLeft, barTop, barWidth, barHeight);
            var exitRect = new System.Drawing.Rectangle(barLeft + messageWidth, barTop, exitWidth, barHeight);

            // Solid warning-yellow bar; the exit segment darkens on hover/press so the
            // button reads as interactive chrome rather than as part of the message.
            System.Drawing.Color frame = System.Drawing.Color.FromArgb(154, 123, 0);
            e.Display.Draw2dRectangle(barRect, frame, 1, warning);
            if (state.ExitButtonPressed)
                e.Display.Draw2dRectangle(exitRect, frame, 1, System.Drawing.Color.FromArgb(214, 168, 0));
            else if (state.ExitButtonHovered)
                e.Display.Draw2dRectangle(exitRect, frame, 1, System.Drawing.Color.FromArgb(235, 184, 0));

            e.Display.Draw2dLine(
                new PointF(exitRect.Left, barTop + 4),
                new PointF(exitRect.Left, barTop + barHeight - 4),
                frame,
                1.0f);

            double centerY = barTop + barHeight * 0.5 + 1.0;
            e.Display.Draw2dText(
                text,
                System.Drawing.Color.Black,
                new Point2d(barLeft + messageWidth * 0.5, centerY),
                true,
                textHeight,
                "Arial");
            e.Display.Draw2dText(
                exitText,
                System.Drawing.Color.Black,
                new Point2d(exitRect.Left + exitWidth * 0.5, centerY),
                true,
                textHeight,
                "Arial");

            state.ExitButtonRect = exitRect;
        }

        private static void DrawProjectedWorldAxes(DrawEventArgs e, ProjectedViewportState state)
        {
            Size size = e.Viewport.Size;
            if (size.Width < 32 || size.Height < 32)
                return;

            const float originX = 24.0f;
            float originY = size.Height - 24.0f;
            const double axisLength = 23.0;

            // Draw back-to-front so the red X axis remains visually dominant, matching Rhino's icon.
            DrawProjectedAxis(e, state, 2, "z", originX, originY, axisLength);
            DrawProjectedAxis(e, state, 1, "y", originX, originY, axisLength);
            DrawProjectedAxis(e, state, 0, "x", originX, originY, axisLength);
        }

        private static void DrawProjectedAxis(
            DrawEventArgs e,
            ProjectedViewportState state,
            int axisIndex,
            string label,
            float originX,
            float originY,
            double axisLength)
        {
            double sheetU;
            double sheetV;
            switch (axisIndex)
            {
                case 0:
                    sheetU = state.DisplayTransform.M00;
                    sheetV = state.DisplayTransform.M10;
                    break;
                case 1:
                    sheetU = state.DisplayTransform.M01;
                    sheetV = state.DisplayTransform.M11;
                    break;
                default:
                    sheetU = state.DisplayTransform.M02;
                    sheetV = state.DisplayTransform.M12;
                    break;
            }

            // Sheet +v is up, while viewport 2D coordinates increase downward.
            double dx = sheetU;
            double dy = -sheetV;
            double length = Math.Sqrt(dx * dx + dy * dy);
            Color color = GetWorldAxisColor(e.Display, axisIndex);

            if (length < 1e-6)
            {
                // An axis parallel to the viewing direction projects to a point.
                e.Display.Draw2dText(label, color, new Point2d(originX, originY - 3.0), true, 10, "Arial");
                return;
            }

            double endX = originX + dx / length * axisLength;
            double endY = originY + dy / length * axisLength;
            e.Display.Draw2dLine(
                new PointF(originX, originY),
                new PointF((float)endX, (float)endY),
                color,
                1.35f);

            Size size = e.Viewport.Size;
            double labelX = Math.Max(4.0, Math.Min(size.Width - 4.0, endX + dx / length * 5.0));
            double labelY = Math.Max(7.0, Math.Min(size.Height - 4.0, endY + dy / length * 5.0));
            e.Display.Draw2dText(label, color, new Point2d(labelX, labelY), true, 10, "Arial");
        }

        private static Color GetWorldAxisColor(DisplayPipeline dp, int axisIndex)
        {
            DisplayPipelineAttributes.ViewDisplayAttributes attrs = dp.DisplayPipelineAttributes.ViewSpecificAttributes;
            Color color;
            switch (axisIndex)
            {
                case 0:
                    color = attrs.WorldAxisColorX;
                    if (color.A == 0)
                        color = AppearanceSettings.WorldCoordIconXAxisColor;
                    return color;
                case 1:
                    color = attrs.WorldAxisColorY;
                    if (color.A == 0)
                        color = AppearanceSettings.WorldCoordIconYAxisColor;
                    return color;
                default:
                    color = attrs.WorldAxisColorZ;
                    if (color.A == 0)
                        color = AppearanceSettings.WorldCoordIconZAxisColor;
                    return color;
            }
        }

        private void RequestPark(ProjectedViewportState state)
        {
            if (state.ParkPending)
                return;

            state.ParkPending = true;
            RhinoApp.Idle += state.OnIdle;
        }

        private static void Park(ProjectedViewportState state, RhinoView view)
        {
            // Grid-only viewports navigate natively; parking would hijack the user's camera.
            if (state.GridOnly || state.NavigationGestureActive)
                return;

            RhinoDoc doc = state.Document;
            RhinoViewport vp = view.ActiveViewport;
            if (doc == null || vp == null)
                return;

            // Camera direction/up locks should prevent rotation input. This is a defensive
            // restoration for plug-ins, scripts, or legacy navigation paths that bypass them.
            ProjectionCamera.EnforceObliqueSheetOrientation(vp);

            BoundingBox box = BoundingBox.Empty;
            BoundingBox model = doc.Objects.BoundingBoxVisible;
            if (model.IsValid)
            {
                NormalizeProjectionDepth(state, model);
                box.Union(model);
                BoundingBox projected = model;
                projected.Transform(state.ProjectionTransform);
                box.Union(projected);
            }

            if (!box.IsValid)
                return;

            box.Inflate(0.25 * box.Diagonal.Length + 1.0);

            bool cameraIsVirtual = state.CameraIsVirtual;
            bool captureVirtualCamera = cameraIsVirtual || state.VirtualCamera == null || state.VirtualCamera.Disposed;
            CameraFrame before = CameraFrame.Of(vp);
            if (captureVirtualCamera)
                state.ReplaceVirtualCamera(vp);

            vp.ZoomBoundingBox(box);
            ProjectionCamera.AlignTargetWithViewDirection(vp, box);
            CameraFrame after = CameraFrame.Of(vp);

            Transform parkingCompensation = CameraFrame.Map(after, before);
            state.ViewTransform = cameraIsVirtual
                ? parkingCompensation
                : parkingCompensation * state.ViewTransform;
            state.ParkBox = box;
            state.ParkFrame = after;
            state.Parked = true;
            state.CameraIsVirtual = false;
            state.UpdateDisplayTransform();

            view.Redraw();
        }

        private bool TryGetChromeState(MouseCallbackEventArgs e, out RhinoView view, out ProjectedViewportState state)
        {
            view = e.View;
            RhinoViewport vp = view != null ? view.ActiveViewport : null;
            return TryGetState(vp, out state);
        }

        /// <summary>
        /// Starts an exit-button press when a left mouse-down lands inside the cached button
        /// rectangle, consuming the click so it cannot leak into selection or point input.
        /// </summary>
        private bool TryBeginExitButtonPress(MouseCallbackEventArgs e)
        {
            RhinoView view;
            ProjectedViewportState state;
            if (!TryGetChromeState(e, out view, out state) || state.ExitButtonRect.IsEmpty)
                return false;

            if (!state.ExitButtonRect.Contains(e.ViewportPoint))
                return false;

            state.ExitButtonPressed = true;
            e.Cancel = true;
            view.Redraw();
            return true;
        }

        /// <summary>
        /// Completes an exit-button press on mouse-up. The release is consumed regardless of
        /// position because the gesture started on chrome; the projection is only cleared when
        /// the release lands inside the button, matching standard push-button behavior.
        /// </summary>
        private bool TryCompleteExitButtonPress(MouseCallbackEventArgs e)
        {
            RhinoView view;
            ProjectedViewportState state;
            if (!TryGetChromeState(e, out view, out state) || !state.ExitButtonPressed)
                return false;

            state.ExitButtonPressed = false;
            e.Cancel = true;
            bool inside = !state.ExitButtonRect.IsEmpty && state.ExitButtonRect.Contains(e.ViewportPoint);
            if (inside)
            {
                // Clearing restores the pre-projection camera snapshot, viewport name, and
                // native grid/axis visibility, which is exactly "return to the previous view".
                RhinoDoc doc = state.Document != null ? state.Document : RhinoDoc.ActiveDoc;
                ProjectionController.Instance.Clear(doc, view);
            }
            else
            {
                view.Redraw();
            }

            return true;
        }

        /// <summary>Tracks passive mouse position so the exit button can show hover feedback.</summary>
        private void UpdateExitButtonHover(MouseCallbackEventArgs e)
        {
            RhinoView view;
            ProjectedViewportState state;
            if (!TryGetChromeState(e, out view, out state))
                return;

            bool hovered = !state.ExitButtonRect.IsEmpty && state.ExitButtonRect.Contains(e.ViewportPoint);
            if (hovered == state.ExitButtonHovered)
                return;

            state.ExitButtonHovered = hovered;
            view.Redraw();
        }

        private void BeginNavigation(MouseCallbackEventArgs e)
        {
            bool rotationCommandGesture = ProjectionNavigation.IsRotationCommandRunning()
                && (e.MouseButton & MouseButton.Left) != MouseButton.None;
            bool mouseNavigationGesture = (e.MouseButton & (MouseButton.Right | MouseButton.Middle)) != MouseButton.None;
            if (!rotationCommandGesture && !mouseNavigationGesture)
                return;

            RhinoView view = e.View;
            RhinoViewport vp = view != null ? view.ActiveViewport : null;
            ProjectedViewportState state;
            if (!TryGetState(vp, out state) || state.NavigationGestureActive || state.GridOnly)
                return;

            // Do not unpark the camera. Rhino's own Pan tool already navigates the parked
            // camera correctly, and restoring a separate virtual camera here makes right-button
            // navigation recenter when the gesture is re-parked. The callback only brackets the
            // gesture so the camera is not parked again until mouse-up; the navigation delta is
            // then folded into the view compensation exactly like the native Pan tool path.
            state.NavigationGestureActive = true;
            state.NavigationGestureButton = e.MouseButton;
        }

        private void EndNavigation(MouseCallbackEventArgs e)
        {
            RhinoView view = e.View;
            RhinoViewport vp = view != null ? view.ActiveViewport : null;
            ProjectedViewportState state;
            if (!TryGetState(vp, out state) || !state.NavigationGestureActive)
                return;

            state.NavigationGestureActive = false;
            state.NavigationGestureButton = MouseButton.None;
            RequestPark(state);
        }

        private static bool ApplyViewProjection(RhinoViewport vp, ViewportInfo info)
        {
            if (vp == null || info == null || info.Disposed)
                return false;

            bool applied = vp.SetViewProjection(info, false);

            // SetViewProjection does not reliably round-trip the target through every Rhino
            // version. Rhino's navigation code expects camera location, direction and target
            // to be coherent, so restore the snapshot target explicitly without moving the camera.
            vp.SetCameraTarget(info.TargetPoint, false);
            return applied;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>Converts the Rhino-free matrix representation to a Rhino transform.</summary>
        /// <param name="m">Matrix to convert.</param>
        internal static Transform ToTransform(Matrix4 m)
        {
            Transform t = Transform.Identity;
            t.M00 = m.M00; t.M01 = m.M01; t.M02 = m.M02; t.M03 = m.M03;
            t.M10 = m.M10; t.M11 = m.M11; t.M12 = m.M12; t.M13 = m.M13;
            t.M20 = m.M20; t.M21 = m.M21; t.M22 = m.M22; t.M23 = m.M23;
            t.M30 = m.M30; t.M31 = m.M31; t.M32 = m.M32; t.M33 = m.M33;
            return t;
        }

        /// <summary>
        /// Observes viewport mouse gestures without canceling them. The callback exists only
        /// to bracket native pan/zoom input so camera re-parking is deferred until mouse-up.
        /// </summary>
        private sealed class NavigationMouseCallback : MouseCallback
        {
            private readonly ProjectionConduit _owner;

            internal NavigationMouseCallback(ProjectionConduit owner)
            {
                _owner = owner;
            }

            /// <inheritdoc />
            protected override void OnMouseDown(MouseCallbackEventArgs e)
            {
                if ((e.MouseButton & MouseButton.Left) != MouseButton.None
                    && _owner.TryBeginExitButtonPress(e))
                    return;

                _owner.BeginNavigation(e);
            }

            /// <inheritdoc />
            protected override void OnMouseMove(MouseCallbackEventArgs e)
            {
                _owner.UpdateExitButtonHover(e);
            }

            /// <inheritdoc />
            protected override void OnEndMouseUp(MouseCallbackEventArgs e)
            {
                if ((e.MouseButton & MouseButton.Left) != MouseButton.None
                    && _owner.TryCompleteExitButtonPress(e))
                    return;

                _owner.EndNavigation(e);
            }
        }

        /// <summary>
        /// Mutable render state for one projected viewport. Keeping this per viewport is the
        /// architectural invariant that prevents transform pushes and virtual navigation from
        /// leaking across simultaneously redrawn views.
        /// </summary>
        private sealed class ProjectedViewportState
        {
            internal ProjectedViewportState(Guid viewportId)
            {
                ViewportId = viewportId;
                CanonicalProjectionTransform = Transform.Identity;
                ProjectionTransform = Transform.Identity;
                ViewTransform = Transform.Identity;
                DisplayTransform = Transform.Identity;
            }

            internal Guid ViewportId { get; }
            internal RhinoDoc Document { get; set; }
            internal bool Active { get; set; }

            /// <summary>
            /// True for camera-based shear-free projections: the conduit only draws adaptive
            /// grid/axes coverage and never pushes a model transform, parks the camera, or
            /// shows visual-only chrome, so the viewport stays fully modelable.
            /// </summary>
            internal bool GridOnly { get; set; }
            internal Transform CanonicalProjectionTransform { get; set; }
            internal Transform ProjectionTransform { get; set; }
            internal Transform ViewTransform { get; set; }
            internal Transform DisplayTransform { get; private set; }
            internal int PushCount { get; set; }
            internal bool Parked { get; set; }
            internal bool ParkPending { get; set; }
            internal BoundingBox ParkBox { get; set; } = BoundingBox.Empty;
            internal CameraFrame ParkFrame { get; set; }

            internal bool NativeVisibilityCaptured { get; set; }
            internal bool SavedConstructionGridVisible { get; set; }
            internal bool SavedConstructionAxesVisible { get; set; }
            internal bool SavedWorldAxesVisible { get; set; }
            internal bool FrameDisplayDrawGrid { get; set; }
            internal bool FrameDisplayDrawGridAxes { get; set; }
            internal bool FrameDisplayDrawZAxis { get; set; }

#if DEBUG
            internal bool FrameDisplayDrawWorldAxes { get; set; }
            internal bool ForegroundDrawWorldAxes { get; set; }
#endif

            internal ViewportInfo VirtualCamera { get; private set; }
            internal bool CameraIsVirtual { get; set; }
            internal bool NavigationGestureActive { get; set; }
            internal MouseButton NavigationGestureButton { get; set; }

            // Visual-only warning chrome hit-testing. The exit rectangle is cached at draw
            // time because measuring 2D text requires the display pipeline; mouse input then
            // hit-tests the cache, so drawing and interaction can never disagree.
            internal System.Drawing.Rectangle ExitButtonRect { get; set; } = System.Drawing.Rectangle.Empty;
            internal bool ExitButtonHovered { get; set; }
            internal bool ExitButtonPressed { get; set; }

            internal void ReplaceVirtualCamera(RhinoViewport vp)
            {
                DisposeVirtualCamera();
                if (vp != null)
                    VirtualCamera = new ViewportInfo(vp);
            }

            internal void DisposeVirtualCamera()
            {
                if (VirtualCamera == null)
                    return;

                VirtualCamera.Dispose();
                VirtualCamera = null;
            }

            internal void UpdateDisplayTransform()
            {
                DisplayTransform = ViewTransform * ProjectionTransform;
            }

            internal void OnIdle(object sender, EventArgs e)
            {
                RhinoApp.Idle -= OnIdle;
                ParkPending = false;
                if (!Active || Document == null)
                    return;

                RhinoView view = Document.Views.Find(ViewportId);
                if (view != null)
                    Park(this, view);
            }
        }

        /// <summary>
        /// Parallel-camera frame used to move user zoom/pan from the parked real camera into
        /// the virtual view transform without changing the image on screen.
        /// </summary>
        private struct CameraFrame
        {
            internal Point3d O;
            internal Vector3d X;
            internal Vector3d Y;
            internal double L;
            internal double R;
            internal double B;
            internal double T;
            internal double Near;
            internal double Far;

            internal static CameraFrame Of(RhinoViewport vp)
            {
                CameraFrame f = new CameraFrame { O = vp.CameraLocation, X = vp.CameraX, Y = vp.CameraY };
                vp.GetFrustum(out f.L, out f.R, out f.B, out f.T, out f.Near, out f.Far);
                return f;
            }

            internal bool SameAs(CameraFrame other)
            {
                double tolerance = 1e-9 * (Math.Abs(R - L) + Math.Abs(T - B) + 1.0);
                return O.DistanceTo(other.O) <= tolerance
                    && Math.Abs(L - other.L) <= tolerance
                    && Math.Abs(R - other.R) <= tolerance
                    && Math.Abs(B - other.B) <= tolerance
                    && Math.Abs(T - other.T) <= tolerance
                    && Math.Abs(Near - other.Near) <= tolerance
                    && Math.Abs(Far - other.Far) <= tolerance
                    && (X - other.X).Length <= 1e-9
                    && (Y - other.Y).Length <= 1e-9;
            }

            /// <summary>
            /// Returns the world transform <c>a</c> for which a-screen(a p) equals b-screen(p),
            /// with depth along the view direction unchanged. Both frames must share orientation;
            /// parking only zooms and pans the fixed projection camera.
            /// </summary>
            internal static Transform Map(CameraFrame a, CameraFrame b)
            {
                double kx = (a.R - a.L) / (b.R - b.L);
                double ky = (a.T - a.B) / (b.T - b.B);
                Vector3d deltaOrigin = a.O - b.O;
                double cx = a.L + kx * (deltaOrigin * a.X - b.L);
                double cy = a.B + ky * (deltaOrigin * a.Y - b.B);

                Transform d = Transform.Identity;
                d.M00 = kx;
                d.M03 = cx;
                d.M11 = ky;
                d.M13 = cy;

                Plane cameraPlane = new Plane(a.O, a.X, a.Y);
                return Transform.PlaneToPlane(Plane.WorldXY, cameraPlane)
                    * d
                    * Transform.PlaneToPlane(cameraPlane, Plane.WorldXY);
            }
        }
    }
}
