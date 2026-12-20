using ParallelProjToolkit.Core;
using ParallelProjToolkit.UI;
using Rhino;
using Rhino.PlugIns;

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
#if DEBUG
            ProjectionDebugAutomation.Shutdown();
#endif
            ProjectionNavigation.Shutdown();
            ProjectionConduit.Instance.Enabled = false;
            base.OnShutdown();
        }

        protected override LoadReturnCode OnLoad(ref string errorMessage)
        {
            ProjectionNavigation.Initialize();
#if DEBUG
            ProjectionDebugAutomation.Initialize();
#endif
            ProjectionPanel.Register();
            return base.OnLoad(ref errorMessage);
        }
    }
}
