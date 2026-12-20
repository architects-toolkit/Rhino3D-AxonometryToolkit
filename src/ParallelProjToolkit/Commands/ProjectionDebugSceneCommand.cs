#if DEBUG
using System;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using ParallelProjToolkit.Core;
using Rhino;
using Rhino.Commands;
using Rhino.Display;
using Rhino.Geometry;

namespace ParallelProjToolkit.Commands
{
    /// <summary>
    /// Debug-only validation helper that creates a deterministic scene, applies a projection
    /// selected through environment variables, and writes viewport diagnostics to a temp file.
    /// This command is compiled out of Release builds.
    /// </summary>
    public class ProjectionDebugSceneCommand : Command
    {
        public override string EnglishName => "ParallelProjectionDebugScene";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            if (doc == null)
                return Result.Failure;

            EnsureScene(doc);

            RhinoView view = doc.Views.ActiveView;
            if (view == null)
                return Result.Failure;

            string presetName = Environment.GetEnvironmentVariable("PARALLELPROJ_DEBUG_PRESET");
            string presetOverridePath = Path.Combine(Path.GetTempPath(), "ParallelProjToolkit-preset.txt");
            if (File.Exists(presetOverridePath))
                presetName = File.ReadAllText(presetOverridePath).Trim();

            ProjectionPreset preset = FindPreset(presetName);
            if (preset != null)
                ProjectionController.Instance.Apply(doc, view, preset);
            else if (string.Equals(presetName, "Off", StringComparison.OrdinalIgnoreCase))
                ProjectionController.Instance.Clear(doc, view);

            string maximize = Environment.GetEnvironmentVariable("PARALLELPROJ_DEBUG_MAXIMIZE");
            if (string.Equals(maximize, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(maximize, "true", StringComparison.OrdinalIgnoreCase))
                view.Maximized = true;

            view.Redraw();
            QueuePostIdleOutput(doc, view, preset);
            return Result.Success;
        }

        internal static void EnsureScene(RhinoDoc doc)
        {
            if (doc.Objects.Count > 0)
                return;

            var bounds = new BoundingBox(0.0, 0.0, 0.0, 10.0, 10.0, 10.0);
            var box = new Box(bounds);
            doc.Objects.AddBox(box);
            doc.Objects.AddLine(new Line(new Point3d(0.0, 0.0, 0.0), new Point3d(15.0, 0.0, 0.0)));
            doc.Objects.AddLine(new Line(new Point3d(0.0, 0.0, 0.0), new Point3d(0.0, 15.0, 0.0)));
            doc.Objects.AddLine(new Line(new Point3d(0.0, 0.0, 0.0), new Point3d(0.0, 0.0, 15.0)));
            doc.Views.Redraw();
        }

        internal static ProjectionPreset FindPreset(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            string normalized = name.Replace("-", string.Empty).Replace(" ", string.Empty);
            foreach (ProjectionPreset preset in ProjectionPresets.All)
            {
                string candidate = preset.Name.Replace("-", string.Empty).Replace(" ", string.Empty);
                if (string.Equals(candidate, normalized, StringComparison.OrdinalIgnoreCase))
                    return preset;
            }

            return null;
        }

        internal static void QueuePostIdleOutput(RhinoDoc doc, RhinoView view, ProjectionPreset preset)
        {
            if (doc == null || view == null)
                return;

            System.EventHandler handler = null;
            handler = (sender, args) =>
            {
                RhinoApp.Idle -= handler;
                WriteDiagnostics(doc, preset);
                WriteViewCapture(view);
            };
            RhinoApp.Idle += handler;
        }

        internal static void WriteViewCapture(RhinoView view)
        {
            if (view == null)
                return;

            using (System.Drawing.Bitmap bitmap = view.CaptureToBitmap())
            {
                if (bitmap == null)
                    return;

                string path = Path.Combine(Path.GetTempPath(), "ParallelProjToolkit-view.png");
                bitmap.Save(path, ImageFormat.Png);
                RhinoApp.WriteLine("Parallel projection view capture written to " + path);
            }
        }

        internal static void WriteDiagnostics(RhinoDoc doc, ProjectionPreset applied)
        {
            var text = new StringBuilder();
            text.AppendLine("ParallelProjToolkit debug diagnostics");
            text.AppendLine("Utc: " + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            text.AppendLine("Objects: " + doc.Objects.Count);
            text.AppendLine(
                "  WorldAxisColors: X=" + Rhino.ApplicationSettings.AppearanceSettings.WorldCoordIconXAxisColor.ToArgb().ToString("X8", CultureInfo.InvariantCulture)
                + " Y=" + Rhino.ApplicationSettings.AppearanceSettings.WorldCoordIconYAxisColor.ToArgb().ToString("X8", CultureInfo.InvariantCulture)
                + " Z=" + Rhino.ApplicationSettings.AppearanceSettings.WorldCoordIconZAxisColor.ToArgb().ToString("X8", CultureInfo.InvariantCulture));
            text.AppendLine("Visible bounding box: " + Format(doc.Objects.BoundingBoxVisible));
            text.AppendLine("Applied preset: " + (applied != null ? applied.Name : "<none>"));
            text.AppendLine();

            foreach (RhinoView view in doc.Views)
            {
                RhinoViewport vp = view.ActiveViewport;
                if (vp == null)
                    continue;

                ProjectionSettings settings;
                ProjectionController.Instance.TryGetViewportSettings(vp.Id, out settings);
                double left;
                double right;
                double bottom;
                double top;
                double near;
                double far;
                bool hasFrustum = vp.GetFrustum(out left, out right, out bottom, out top, out near, out far);

                text.AppendLine("View: " + view.ActiveViewport.Name);
                text.AppendLine("  ViewportId: " + vp.Id);
                text.AppendLine("  Size: " + vp.Size.Width + "x" + vp.Size.Height);
                text.AppendLine(
                    "  Bounds: " + vp.Bounds.X + "," + vp.Bounds.Y + " " +
                    vp.Bounds.Width + "x" + vp.Bounds.Height);
                System.Drawing.Point screenCenter = vp.ClientToScreen(
                    new System.Drawing.Point(vp.Size.Width / 2, vp.Size.Height / 2));
                text.AppendLine("  ScreenCenter: " + screenCenter.X + "," + screenCenter.Y);
                text.AppendLine("  Parallel: " + vp.IsParallelProjection);
                text.AppendLine("  ConstructionGridVisible: " + vp.ConstructionGridVisible);
                text.AppendLine("  ConstructionAxesVisible: " + vp.ConstructionAxesVisible);
                text.AppendLine("  WorldAxesVisible: " + vp.WorldAxesVisible);
                text.AppendLine("  CameraLocation: " + Format(vp.CameraLocation));
                text.AppendLine("  CameraTarget: " + Format(vp.CameraTarget));
                text.AppendLine("  CameraDirection: " + Format(vp.CameraDirection));
                text.AppendLine("  CameraUp: " + Format(vp.CameraUp));
                text.AppendLine("  CameraX: " + Format(vp.CameraX));
                text.AppendLine("  CameraY: " + Format(vp.CameraY));
                Rhino.DocObjects.ConstructionPlane constructionPlane = vp.GetConstructionPlane();
                if (constructionPlane != null)
                {
                    text.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "  ConstructionPlane: Spacing={0:G6} LineCount={1} ShowGrid={2} ShowAxes={3} ShowZAxis={4}",
                        constructionPlane.GridSpacing,
                        constructionPlane.GridLineCount,
                        constructionPlane.ShowGrid,
                        constructionPlane.ShowAxes,
                        constructionPlane.ShowZAxis));
                    text.AppendLine(
                        "  ConstructionPlanePlane: Origin=" + Format(constructionPlane.Plane.Origin)
                        + " X=" + Format(constructionPlane.Plane.XAxis)
                        + " Y=" + Format(constructionPlane.Plane.YAxis)
                        + " Z=" + Format(constructionPlane.Plane.ZAxis));
                    text.AppendLine(
                        "  GridColors: Thin=" + constructionPlane.ThinLineColor.ToArgb().ToString("X8", CultureInfo.InvariantCulture)
                        + " Thick=" + constructionPlane.ThickLineColor.ToArgb().ToString("X8", CultureInfo.InvariantCulture)
                        + " X=" + constructionPlane.GridXColor.ToArgb().ToString("X8", CultureInfo.InvariantCulture)
                        + " Y=" + constructionPlane.GridYColor.ToArgb().ToString("X8", CultureInfo.InvariantCulture)
                        + " FallbackThin=" + Rhino.ApplicationSettings.AppearanceSettings.GridThinLineColor.ToArgb().ToString("X8", CultureInfo.InvariantCulture));
                }
                if (hasFrustum)
                {
                    text.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "  Frustum: L={0:G17} R={1:G17} B={2:G17} T={3:G17} N={4:G17} F={5:G17}",
                        left, right, bottom, top, near, far));
                }
                text.AppendLine("  Has conduit projection: " + ProjectionConduit.Instance.HasProjection(vp.Id));
                text.AppendLine("  Conduit state: " + ProjectionConduit.Instance.GetDebugStateDiagnostics(vp.Id));
                text.AppendLine("  Controller enabled: " + (settings != null && settings.Enabled));
                text.AppendLine("  Controller preset: " + (settings != null && settings.Active != null ? settings.Active.Name : "<none>"));
                text.AppendLine();
            }

            string path = Path.Combine(Path.GetTempPath(), "ParallelProjToolkit-debug.txt");
            File.WriteAllText(path, text.ToString());
            RhinoApp.WriteLine("Parallel projection diagnostics written to " + path);
        }

        private static string Format(Point3d point)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "({0:G6}, {1:G6}, {2:G6})",
                point.X, point.Y, point.Z);
        }

        private static string Format(Vector3d vector)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "({0:G6}, {1:G6}, {2:G6})",
                vector.X, vector.Y, vector.Z);
        }

        private static string Format(BoundingBox box)
        {
            return box.IsValid ? Format(box.Min) + " to " + Format(box.Max) : "<invalid>";
        }
    }
}
#endif
