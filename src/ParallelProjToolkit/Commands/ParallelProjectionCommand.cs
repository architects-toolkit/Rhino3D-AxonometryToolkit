using Rhino;
using Rhino.Commands;
using Rhino.Display;
using Rhino.Input;
using Rhino.Input.Custom;
using ParallelProjToolkit.Core;

namespace ParallelProjToolkit.Commands
{
    /// <summary>
    /// Applies a named parallel projection to the active viewport.
    /// Usage: ParallelProjection [preset]. Interactive picking when run without arguments.
    /// </summary>
    public class ParallelProjectionCommand : Command
    {
        public static ParallelProjectionCommand Instance { get; private set; }

        public ParallelProjectionCommand()
        {
            Instance = this;
        }

        public override string EnglishName => "ParallelProjection";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            RhinoView view = doc.Views.ActiveView;
            if (view == null)
            {
                RhinoApp.WriteLine("No active viewport.");
                return Result.Failure;
            }

            var presets = ProjectionPresets.All;
            string[] names = new string[presets.Count + 1];
            for (int i = 0; i < presets.Count; i++)
                names[i] = presets[i].Name.Replace("-", "").Replace(" ", "");
            names[presets.Count] = "Off";

            GetOption go = new GetOption();
            go.SetCommandPrompt("Projection to apply to the active viewport");
            int listIndex = go.AddOptionList("Projection", names, 0);
            go.AcceptNothing(true);

            for (;;)
            {
                GetResult res = go.Get();
                if (res == GetResult.Cancel)
                    return Result.Cancel;
                if (res != GetResult.Option)
                    break;
            }

            int choice = go.Option()?.CurrentListOptionIndex ?? 0;
            if (choice == presets.Count)
            {
                ProjectionController.Instance.Clear(doc, view);
                RhinoApp.WriteLine("Projection cleared.");
                return Result.Success;
            }

            ProjectionPreset preset = presets[choice];
            ProjectionController.Instance.Apply(doc, view, preset);
            string visualNote = preset.IsShearFree
                ? "camera-based; fully modelable"
                : "visual-only: snapping/modeling is inaccurate in this viewport";
            RhinoApp.WriteLine($"Applied {preset.Name} projection ({visualNote}).");
            return Result.Success;
        }
    }
}
