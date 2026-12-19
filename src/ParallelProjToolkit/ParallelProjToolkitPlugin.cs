using Rhino;
using Rhino.PlugIns;
using ParallelProjToolkit.Core;
using ParallelProjToolkit.UI;

namespace ParallelProjToolkit
{
    /// <summary>
    /// Rhino plug-in entry point. Rhino creates the single instance of this class.
    /// </summary>
    public class ParallelProjToolkitPlugin : PlugIn
    {
        public ParallelProjToolkitPlugin()
        {
            Instance = this;
        }

        public static ParallelProjToolkitPlugin Instance { get; private set; }

        protected override void OnShutdown()
        {
            ProjectionConduit.Instance.Enabled = false;
            base.OnShutdown();
        }

        protected override LoadReturnCode OnLoad(ref string errorMessage)
        {
            ProjectionPanel.Register();
            return base.OnLoad(ref errorMessage);
        }
    }
}
