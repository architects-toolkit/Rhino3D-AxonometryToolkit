using Rhino;
using Rhino.Commands;
using ParallelProjToolkit.UI;

namespace ParallelProjToolkit.Commands
{
    /// <summary>Opens (or focuses) the Parallel Projection side panel.</summary>
    public class ProjectionPanelCommand : Command
    {
        public static ProjectionPanelCommand Instance { get; private set; }

        public ProjectionPanelCommand()
        {
            Instance = this;
        }

        public override string EnglishName => "ParallelProjectionPanel";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            ProjectionPanel.Open();
            return Result.Success;
        }
    }
}
