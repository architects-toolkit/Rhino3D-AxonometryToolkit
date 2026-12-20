using Rhino;
using Rhino.Commands;
using AxonometryToolkit.UI;

namespace AxonometryToolkit.Commands
{
    /// <summary>Opens (or focuses) the Axonometry side panel.</summary>
    public class ProjectionPanelCommand : Command
    {
        public static ProjectionPanelCommand Instance { get; private set; }

        public ProjectionPanelCommand()
        {
            Instance = this;
        }

        public override string EnglishName => "AxoPanel";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            ProjectionPanel.Open();
            return Result.Success;
        }
    }
}
