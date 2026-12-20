#if DEBUG
using Rhino;
using Rhino.Commands;
using Rhino.Display;

namespace ParallelProjToolkit.Commands
{
    /// <summary>
    /// Debug-only helper that writes diagnostics and a view capture for the current viewport
    /// without changing the scene or projection state. This command is compiled out of Release builds.
    /// </summary>
    public class ProjectionDebugReportCommand : Command
    {
        public override string EnglishName => "ParallelProjectionDebugReport";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            if (doc == null)
                return Result.Failure;

            RhinoView view = doc.Views.ActiveView;
            if (view == null)
                return Result.Failure;

            ProjectionDebugSceneCommand.QueuePostIdleOutput(doc, view, null);
            return Result.Success;
        }
    }
}
#endif
