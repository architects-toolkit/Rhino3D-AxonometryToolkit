#if !NETFRAMEWORK
using System;
using System.Collections.Generic;
using System.Drawing;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// Hidden-line drawing generation for arbitrary parallel projections.
    ///
    /// Approach (same fundamental trick as the MIT-licensed obliq plug-in, generalized):
    /// a parallel projection is affine, so hidden-line output in the projected space is
    /// exactly what Rhino's exact HiddenLineDrawing engine computes when the geometry is
    /// pre-transformed by the projection matrix and viewed with a plain top-down parallel
    /// camera. Because <see cref="ProjectionMath.BuildModelTransform"/> uses the true
    /// projection direction as its depth row, occlusion ordering is correct for any
    /// projection — axonometric or oblique — with a single camera setup.
    ///
    /// Geometry is never modified in the document; transformed copies are discarded after
    /// the computation. Output curves are flattened onto the world XY plane in sheet
    /// coordinates, on "ParallelProjMake2D::Visible" / "::Hidden" layers.
    ///
    /// Only compiled for Rhino 8/9 (.NET Core) targets: HiddenLineDrawing does not exist
    /// in the Rhino 6 SDK used for the net48 build.
    /// </summary>
    public static class ProjectionMake2D
    {
        public const string ParentLayer = "ParallelProjMake2D";

        public sealed class Make2DResult
        {
            public int VisibleCount;
            public int HiddenCount;
            public int SkippedCount;
            public string Error;
            public bool Success => Error == null;
        }

        /// <summary>
        /// Generates the hidden-line drawing for the given objects under the given projection.
        /// </summary>
        public static Make2DResult Generate(RhinoDoc doc, IList<RhinoObject> sources, ProjectionPreset preset,
            bool includeHidden = true, bool includeTangentEdges = false)
        {
            var result = new Make2DResult();
            if (doc == null || sources == null || sources.Count == 0 || preset == null)
            {
                result.Error = "Nothing to draw.";
                return result;
            }

            Transform projection = ProjectionConduit.ToTransform(ProjectionMath.BuildModelTransform(
                preset.ThetaX, preset.ThetaY, preset.ThetaZ, preset.Kx, preset.Ky, preset.Kz));

            HiddenLineDrawingParameters hp = new HiddenLineDrawingParameters
            {
                AbsoluteTolerance = doc.ModelAbsoluteTolerance,
                IncludeTangentEdges = includeTangentEdges,
                IncludeTangentSeams = false,
                IncludeHiddenCurves = includeHidden,
            };

            List<GeometryBase> keepAlive = new List<GeometryBase>();
            BoundingBox box = BoundingBox.Empty;

            foreach (RhinoObject obj in sources)
                AddProjected(hp, obj, obj.Id, projection, keepAlive, ref box, ref result.SkippedCount);

            if (keepAlive.Count == 0 || !box.IsValid)
            {
                result.Error = "Nothing to draw.";
                return result;
            }

            hp.SetViewport(TopViewport(box));

            try
            {
                using (HiddenLineDrawing hld = HiddenLineDrawing.Compute(hp, true))
                {
                    if (hld == null)
                    {
                        result.Error = "Hidden line computation failed.";
                        return result;
                    }

                    Transform toWorld;
                    if (!hld.WorldToHiddenLine.TryGetInverse(out toWorld))
                    {
                        result.Error = "Could not map results back to sheet coordinates.";
                        return result;
                    }

                    Transform flatten = Transform.Identity;
                    flatten.M20 = 0.0; flatten.M21 = 0.0; flatten.M22 = 0.0; flatten.M23 = 0.0;
                    Transform place = flatten * toWorld;

                    int layerVisible = FindOrCreateLayer(doc, "Visible", Color.FromArgb(0, 0, 0));
                    int layerHidden = FindOrCreateLayer(doc, "Hidden", Color.FromArgb(128, 128, 128));
                    int dashIdx = doc.Linetypes.Find("Dashed");

                    ObjectAttributes visAttrs = MakeAttributes(layerVisible, Color.FromArgb(0, 0, 0), -1);
                    ObjectAttributes hidAttrs = MakeAttributes(layerHidden, Color.FromArgb(128, 128, 128), dashIdx);

                    foreach (HiddenLineDrawingSegment seg in hld.Segments)
                    {
                        if (seg == null || seg.ParentCurve == null ||
                            seg.ParentCurve.SilhouetteType == SilhouetteType.None)
                            continue;

                        ObjectAttributes attrs;
                        if (seg.SegmentVisibility == HiddenLineDrawingSegment.Visibility.Visible)
                            attrs = visAttrs;
                        else if (seg.SegmentVisibility == HiddenLineDrawingSegment.Visibility.Hidden)
                            attrs = hidAttrs;
                        else
                            continue;

                        Curve crv = seg.CurveGeometry == null ? null : seg.CurveGeometry.DuplicateCurve();
                        if (crv == null || !crv.Transform(place))
                        {
                            crv?.Dispose();
                            continue;
                        }

                        if (doc.Objects.AddCurve(crv, attrs) != Guid.Empty)
                        {
                            if (attrs == visAttrs) result.VisibleCount++; else result.HiddenCount++;
                        }
                        crv.Dispose();
                    }

                    foreach (HiddenLineDrawingPoint hpt in hld.Points)
                    {
                        if (hpt == null || !hpt.Location.IsValid)
                            continue;

                        ObjectAttributes attrs;
                        if (hpt.PointVisibility == HiddenLineDrawingPoint.Visibility.Visible)
                            attrs = visAttrs;
                        else if (hpt.PointVisibility == HiddenLineDrawingPoint.Visibility.Hidden)
                            attrs = hidAttrs;
                        else
                            continue;

                        Point3d pt = hpt.Location;
                        pt.Transform(place);
                        doc.Objects.AddPoint(pt, attrs);
                    }
                }
            }
            finally
            {
                foreach (GeometryBase g in keepAlive)
                    g.Dispose();
            }

            return result;
        }

        /// <summary>All visible objects, skipping previous Make2D output layers.</summary>
        public static IEnumerable<RhinoObject> AllVisibleObjects(RhinoDoc doc)
        {
            ObjectEnumeratorSettings settings = new ObjectEnumeratorSettings
            {
                NormalObjects = true,
                LockedObjects = true,
                HiddenObjects = false,
                DeletedObjects = false,
                VisibleFilter = true,
                IncludeLights = false,
                IncludeGrips = false,
            };

            foreach (RhinoObject obj in doc.Objects.GetObjectList(settings))
            {
                int li = obj.Attributes.LayerIndex;
                if (li >= 0 && li < doc.Layers.Count)
                {
                    string path = doc.Layers[li].FullPath ?? string.Empty;
                    if (path == ParentLayer || path.StartsWith(ParentLayer + "::", StringComparison.Ordinal))
                        continue;
                }
                yield return obj;
            }
        }

        // ------------------------------------------------------------------

        private static void AddProjected(HiddenLineDrawingParameters hp, RhinoObject obj, Guid tag,
            Transform projection, List<GeometryBase> keepAlive, ref BoundingBox box, ref int skipped)
        {
            if (obj == null)
                return;

            if (obj.ObjectType == ObjectType.InstanceReference)
            {
                RhinoObject[] parts = obj.GetSubObjects();
                if (parts != null)
                    foreach (RhinoObject part in parts)
                        AddProjected(hp, part, tag, projection, keepAlive, ref box, ref skipped);
                return;
            }

            GeometryBase g = ToHldGeometry(obj.Geometry);
            if (g == null)
                return;

            // Planes, surfaces of revolution, arcs etc. cannot represent a shear exactly;
            // their deformable NURBS forms can.
            if (!g.IsDeformable)
                g.MakeDeformable();

            if (!g.Transform(projection) || !hp.AddGeometry(g, tag))
            {
                g.Dispose();
                skipped++;
                return;
            }

            keepAlive.Add(g);
            box.Union(g.GetBoundingBox(true));
        }

        private static GeometryBase ToHldGeometry(GeometryBase g)
        {
            if (g == null)
                return null;

            Extrusion ext = g as Extrusion;
            if (ext != null)
                return ext.ToBrep(true);

            SubD subd = g as SubD;
            if (subd != null)
                return subd.ToBrep(SubDToBrepOptions.DefaultUnpacked);

            if (g is Brep || g is Curve || g is Mesh || g is Rhino.Geometry.Point || g is PointCloud)
                return g.Duplicate();

            return null;
        }

        /// <summary>
        /// Top-down parallel camera framing the projected scene. Valid for every projection
        /// because the depth row of the projection matrix is the true viewing direction.
        /// </summary>
        private static ViewportInfo TopViewport(BoundingBox box)
        {
            double pad = 0.1 * box.Diagonal.Length + 1.0;
            double hw = 0.5 * (box.Max.X - box.Min.X) + pad;
            double hh = 0.5 * (box.Max.Y - box.Min.Y) + pad;
            double depth = (box.Max.Z - box.Min.Z) + 2.0 * pad;

            ViewportInfo vi = new ViewportInfo();
            vi.ChangeToParallelProjection(true);
            vi.SetCameraLocation(new Point3d(box.Center.X, box.Center.Y, box.Max.Z + pad));
            vi.SetCameraDirection(new Vector3d(0.0, 0.0, -1.0));
            // Top-down camera with Y up means screen-up matches sheet v directly.
            vi.SetCameraUp(new Vector3d(0.0, 1.0, 0.0));
            vi.SetFrustum(-hw, hw, -hh, hh, 0.5 * pad, depth);
            return vi;
        }

        private static ObjectAttributes MakeAttributes(int layerIndex, Color color, int linetypeIndex)
        {
            ObjectAttributes attrs = new ObjectAttributes
            {
                LayerIndex = layerIndex,
                ObjectColor = color,
                ColorSource = ObjectColorSource.ColorFromObject,
            };
            if (linetypeIndex >= 0)
            {
                attrs.LinetypeIndex = linetypeIndex;
                attrs.LinetypeSource = ObjectLinetypeSource.LinetypeFromObject;
            }
            return attrs;
        }

        private static int FindOrCreateLayer(RhinoDoc doc, string child, Color color)
        {
            string fullPath = ParentLayer + "::" + child;
            int index = doc.Layers.FindByFullPath(fullPath, -1);
            if (index >= 0)
                return index;

            int parentIndex = doc.Layers.FindByFullPath(ParentLayer, -1);
            if (parentIndex < 0)
            {
                parentIndex = doc.Layers.Add(new Layer { Name = ParentLayer });
                if (parentIndex < 0)
                    return -1;
            }

            Layer childLayer = new Layer
            {
                Name = child,
                ParentLayerId = doc.Layers[parentIndex].Id,
                Color = color,
            };
            return doc.Layers.Add(childLayer);
        }
    }
}
#endif
