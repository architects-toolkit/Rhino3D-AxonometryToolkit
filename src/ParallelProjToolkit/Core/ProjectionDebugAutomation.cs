#if DEBUG
using System;
using System.Globalization;
using System.IO;
using ParallelProjToolkit.Commands;
using Rhino;
using Rhino.Display;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// Debug-only file-driven validation harness. It intentionally exposes only deterministic
    /// projection, activation, report, capture, and camera-navigation actions rather than
    /// arbitrary command execution, and it is compiled out of Release builds.
    /// </summary>
    internal static class ProjectionDebugAutomation
    {
        private static readonly object SyncRoot = new object();
        private static System.Timers.Timer _timer;
        private static string _lastContent;

        private static string AutomationPath => Path.Combine(Path.GetTempPath(), "ParallelProjToolkit-automation.txt");

        /// <summary>Starts polling the automation file.</summary>
        internal static void Initialize()
        {
            lock (SyncRoot)
            {
                if (_timer != null)
                    return;

                try
                {
                    _lastContent = File.Exists(AutomationPath) ? File.ReadAllText(AutomationPath) : null;
                }
                catch (IOException)
                {
                    _lastContent = null;
                }

                _timer = new System.Timers.Timer(250.0) { AutoReset = true };
                _timer.Elapsed += OnElapsed;
                _timer.Start();
            }
        }

        /// <summary>Stops polling the automation file.</summary>
        internal static void Shutdown()
        {
            lock (SyncRoot)
            {
                if (_timer == null)
                    return;

                _timer.Stop();
                _timer.Dispose();
                _timer = null;
            }
        }

        private static void OnElapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            string content;
            try
            {
                if (!File.Exists(AutomationPath))
                    return;

                content = File.ReadAllText(AutomationPath);
            }
            catch (IOException)
            {
                return;
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }

            lock (SyncRoot)
            {
                if (string.Equals(content, _lastContent, StringComparison.Ordinal))
                    return;

                _lastContent = content;
            }

            RhinoApp.InvokeOnUiThread(new Action<string>(Execute), content);
        }

        private static void Execute(string script)
        {
            RhinoDoc doc = RhinoDoc.ActiveDoc;
            if (doc == null)
                return;

            ProjectionDebugSceneCommand.EnsureScene(doc);
            string[] lines = script.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                string verb = line;
                string argument = string.Empty;
                int separator = line.IndexOf(':');
                if (separator >= 0)
                {
                    verb = line.Substring(0, separator).Trim();
                    argument = line.Substring(separator + 1).Trim();
                }

                if (string.Equals(verb, "activate", StringComparison.OrdinalIgnoreCase))
                    ActivateView(doc, argument);
                else if (string.Equals(verb, "preset", StringComparison.OrdinalIgnoreCase))
                    ApplyPreset(doc, argument);
                else if (string.Equals(verb, "off", StringComparison.OrdinalIgnoreCase))
                    ProjectionController.Instance.Clear(doc, doc.Views.ActiveView);
                else if (string.Equals(verb, "pan", StringComparison.OrdinalIgnoreCase))
                    PanActiveView(doc, argument);
                else if (string.Equals(verb, "rotateview", StringComparison.OrdinalIgnoreCase))
                    RhinoApp.RunScript("_RotateView", false);
                else if (string.Equals(verb, "maximize", StringComparison.OrdinalIgnoreCase) && doc.Views.ActiveView != null)
                    doc.Views.ActiveView.Maximized = !string.Equals(argument, "false", StringComparison.OrdinalIgnoreCase);
                else if (string.Equals(verb, "report", StringComparison.OrdinalIgnoreCase))
                    ProjectionDebugSceneCommand.WriteDiagnostics(doc, null);
                else if (string.Equals(verb, "capture", StringComparison.OrdinalIgnoreCase))
                    ProjectionDebugSceneCommand.WriteViewCapture(doc.Views.ActiveView);
            }

            doc.Views.Redraw();
        }

        private static void ActivateView(RhinoDoc doc, string name)
        {
            if (doc == null || string.IsNullOrWhiteSpace(name))
                return;

            foreach (RhinoView view in doc.Views)
            {
                RhinoViewport viewport = view.ActiveViewport;
                if (viewport != null && string.Equals(viewport.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    doc.Views.ActiveView = view;
                    return;
                }
            }
        }

        private static void ApplyPreset(RhinoDoc doc, string name)
        {
            RhinoView view = doc != null ? doc.Views.ActiveView : null;
            ProjectionPreset preset = ProjectionDebugSceneCommand.FindPreset(name);
            if (view != null && preset != null)
                ProjectionController.Instance.Apply(doc, view, preset);
        }

        private static void PanActiveView(RhinoDoc doc, string argument)
        {
            RhinoView view = doc != null ? doc.Views.ActiveView : null;
            RhinoViewport viewport = view != null ? view.ActiveViewport : null;
            if (viewport == null || string.IsNullOrWhiteSpace(argument))
                return;

            string[] parts = argument.Split(',');
            if (parts.Length != 2)
                return;

            double dx;
            double dy;
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out dx)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out dy))
                return;

            int x = viewport.Size.Width / 2;
            int y = viewport.Size.Height / 2;
            var from = new System.Drawing.Point(x, y);
            var to = new System.Drawing.Point(x + (int)Math.Round(dx), y + (int)Math.Round(dy));
            viewport.MouseLateralDolly(from, to);
            view.Redraw();
        }
    }
}
#endif
