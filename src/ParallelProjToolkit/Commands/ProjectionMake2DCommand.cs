using System.Collections.Generic;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Input.Custom;
using ParallelProjToolkit.Core;

namespace ParallelProjToolkit.Commands
{
    /// <summary>
    /// Generates a flat hidden-line drawing of selected objects using the projection
    /// currently configured in the panel (or a chosen preset). This replaces native
    /// Make2D for sheared projections, since native Make2D only follows the viewport
    /// camera. Uses Rhino's exact HiddenLineDrawing engine on pre-projected geometry.
    /// </summary>
    public class ProjectionMake2DCommand : Command
    {
        public static ProjectionMake2DCommand Instance { get; private set; }

        public ProjectionMake2DCommand()
        {
            Instance = this;
        }

        public override string EnglishName => "ParallelProjectionMake2D";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
#if NETFRAMEWORK
            RhinoApp.WriteLine("ParallelProjectionMake2D requires Rhino 8 or newer.");
            return Result.Failure;
#else
            if (doc == null)
                return Result.Failure;

            // Use the projection applied to the active viewport if any; otherwise the panel spec.
            Rhino.Display.RhinoView view = doc.Views.ActiveView;
            ProjectionPreset preset = null;
            if (view != null)
            {
                ProjectionSettings s = ProjectionController.Instance.ForViewport(view.ActiveViewport.Id);
                if (s.Enabled && s.Active != null)
                    preset = s.Active;
            }
            if (preset == null)
            {
                RhinoApp.WriteLine("No projection applied to the active viewport. Apply one from the Parallel Projection panel first.");
                return Result.Failure;
            }

            GetObject go = new GetObject();
            go.SetCommandPrompt("Select objects to draw. Press Enter for all visible objects");
            go.GeometryFilter =
                ObjectType.Point | ObjectType.PointSet | ObjectType.Curve |
                ObjectType.Surface | ObjectType.PolysrfFilter | ObjectType.Extrusion |
                ObjectType.Mesh | ObjectType.SubD | ObjectType.InstanceReference;
            go.GroupSelect = true;
            go.SubObjectSelect = false;
            go.EnablePreSelect(true, true);
            go.AcceptNothing(true);

            List<RhinoObject> sources = new List<RhinoObject>();
            for (;;)
            {
                Rhino.Input.GetResult res = go.GetMultiple(1, 0);
                if (res == Rhino.Input.GetResult.Nothing)
                {
                    sources.AddRange(ProjectionMake2D.AllVisibleObjects(doc));
                    break;
                }
                if (res == Rhino.Input.GetResult.Object)
                {
                    foreach (ObjRef r in go.Objects())
                    {
                        RhinoObject o = r.Object();
                        if (o != null)
                            sources.Add(o);
                    }
                    break;
                }
                if (res != Rhino.Input.GetResult.Option)
                    return go.CommandResult();
            }

            if (sources.Count == 0)
            {
                RhinoApp.WriteLine("No objects to draw.");
                return Result.Nothing;
            }

            RhinoApp.WriteLine("Computing hidden lines ({0}) for {1} object(s)...", preset.Name, sources.Count);
            ProjectionMake2D.Make2DResult result = ProjectionMake2D.Generate(doc, sources, preset);
            doc.Views.Redraw();

            if (!result.Success)
            {
                RhinoApp.WriteLine("ParallelProjectionMake2D: " + result.Error);
                return Result.Failure;
            }

            RhinoApp.WriteLine("Done: {0} visible, {1} hidden segments{2}.",
                result.VisibleCount, result.HiddenCount,
                result.SkippedCount > 0 ? $", {result.SkippedCount} skipped" : "");
            return Result.Success;
#endif
        }
    }
}
