using System;
using Eto.Forms;
using Rhino;
using Rhino.Display;
using Rhino.UI;
using ParallelProjToolkit.Core;

namespace ParallelProjToolkit.UI
{
    /// <summary>
    /// Docked side panel: preset buttons for the named projections, per-axis numeric inputs
    /// (angle and reduction coefficient), and apply/clear actions targeting the active viewport.
    /// The interactive draggable axis editor is added in a later phase; the numeric inputs
    /// already define the full custom-projection space.
    /// </summary>
    public class ProjectionPanel : Panel
    {
        public static readonly Guid PanelId = new Guid("A7CF61E3-5A5E-4F3E-9D4B-3A6C1F2E8B01");

        private readonly NumericStepper[] _angles = new NumericStepper[3];
        private readonly NumericStepper[] _coeffs = new NumericStepper[3];
        private readonly Label _status;
        private readonly AxisEditorControl _editor = new AxisEditorControl();
        private readonly CheckBox _liveApply = new CheckBox { Text = "Apply live while editing", Checked = false };
        private bool _syncing;

        public ProjectionPanel()
        {
            var presetLayout = new StackLayout { Spacing = 4 };
            foreach (ProjectionPreset preset in ProjectionPresets.All)
            {
                var button = new Button { Text = preset.Name };
                ProjectionPreset captured = preset;
                button.Click += (s, e) => ApplyToActiveView(captured);
                presetLayout.Items.Add(button);
            }

            var grid = new TableLayout { Spacing = new Eto.Drawing.Size(6, 4) };
            string[] axisNames = { "X (red)", "Y (green)", "Z (blue)" };
            for (int i = 0; i < 3; i++)
            {
                _angles[i] = new NumericStepper { MinValue = -360, MaxValue = 360, Value = i == 2 ? 0 : 90, DecimalPlaces = 2 };
                _coeffs[i] = new NumericStepper { MinValue = 0.01, MaxValue = 10, Value = 1.0, DecimalPlaces = 3, Increment = 0.05 };
                grid.Rows.Add(new TableRow(
                    new Label { Text = axisNames[i], VerticalAlignment = VerticalAlignment.Center },
                    new Label { Text = "Angle°", VerticalAlignment = VerticalAlignment.Center },
                    _angles[i],
                    new Label { Text = "Coeff", VerticalAlignment = VerticalAlignment.Center },
                    _coeffs[i]));
            }

            // Two-way binding: numeric inputs drive the editor; dragging the editor drives the inputs.
            for (int axis = 0; axis < 3; axis++)
            {
                int capturedAxis = axis;
                _angles[axis].ValueChanged += (s2, e2) =>
                {
                    if (_syncing) return;
                    _syncing = true;
                    _editor.SetAngle(capturedAxis, _angles[capturedAxis].Value);
                    _syncing = false;
                    ApplyLiveIfEnabled();
                };
                _coeffs[axis].ValueChanged += (s2, e2) =>
                {
                    if (_syncing) return;
                    _syncing = true;
                    _editor.SetCoeff(capturedAxis, _coeffs[capturedAxis].Value);
                    _syncing = false;
                    ApplyLiveIfEnabled();
                };
            }
            SyncInputsFromEditor();
            _editor.SpecChanged += (s2, e2) =>
            {
                if (_syncing) return;
                _syncing = true;
                SyncInputsFromEditor();
                _syncing = false;
                ApplyLiveIfEnabled();
            };

            var applyCustom = new Button { Text = "Apply custom projection" };
            applyCustom.Click += (s, e) => ApplyToActiveView(CurrentCustomSpec());
            var clear = new Button { Text = "Clear projection (restore normal view)" };
            clear.Click += (s, e) => ClearActiveView();
            var make2d = new Button { Text = "Generate 2D drawing (Make2D) from current projection" };
            make2d.Click += (s2, e2) => RhinoApp.RunScript("_ParallelProjectionMake2D", false);
            var refresh = new Button { Text = "Read active viewport state" };
            refresh.Click += (s, e) => RefreshStatus();

            _status = new Label { Text = "No projection applied.", Wrap = WrapMode.Word };

            Content = new StackLayout
            {
                Padding = 8,
                Spacing = 8,
                Items =
                {
                    new Label { Text = "Named projections", Font = new Eto.Drawing.Font(Eto.Drawing.SystemFont.Bold) },
                    presetLayout,
                    new Label { Text = " " },
                    new Label { Text = "Custom projection", Font = new Eto.Drawing.Font(Eto.Drawing.SystemFont.Bold) },
                    _editor,
                    _liveApply,
                    new Label { Text = "Angles measured clockwise from vertical-up on the sheet (Z = 0° by default). Coefficient 1.0 = true length.", Wrap = WrapMode.Word },
                    grid,
                    new StackLayout
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        Items = { applyCustom, clear },
                    },
                    make2d,
                    refresh,
                    new Label { Text = " " },
                    _status,
                },
            };
        }

        private ProjectionPreset CurrentCustomSpec()
        {
            return _editor.Spec.Clone();
        }

        private void ApplyToActiveView(ProjectionPreset preset)
        {
            RhinoDoc doc = RhinoDoc.ActiveDoc;
            RhinoView view = doc?.Views.ActiveView;
            if (view == null)
            {
                _status.Text = "No active viewport.";
                return;
            }
            ProjectionController.Instance.Apply(doc, view, preset);
            if (!preset.IsShearFree)
                _status.Text = preset.Name + " applied. Visual-only: snapping and modeling are inaccurate in this viewport.";
            else
                _status.Text = preset.Name + " applied (camera-based, fully modelable).";

            if (preset.Name == "Custom")
                return;
            _syncing = true;
            _angles[0].Value = preset.ThetaX; _angles[1].Value = preset.ThetaY; _angles[2].Value = preset.ThetaZ;
            _coeffs[0].Value = preset.Kx; _coeffs[1].Value = preset.Ky; _coeffs[2].Value = preset.Kz;
            ProjectionPreset editorSpec = preset.Clone();
            editorSpec.Name = "Custom";
            _editor.Spec = editorSpec;
            _syncing = false;
        }

        private void ClearActiveView()
        {
            RhinoDoc doc = RhinoDoc.ActiveDoc;
            RhinoView view = doc?.Views.ActiveView;
            if (view == null)
                return;
            ProjectionController.Instance.Clear(doc, view);
            _status.Text = "Projection cleared.";
        }

        private void SyncInputsFromEditor()
        {
            for (int i = 0; i < 3; i++)
            {
                double angle = _editor.GetAngle(i);
                // Normalize into [-180, 180] for display.
                while (angle > 180.0) angle -= 360.0;
                while (angle < -180.0) angle += 360.0;
                _angles[i].Value = angle;
                _coeffs[i].Value = _editor.GetCoeff(i);
            }
        }

        private void ApplyLiveIfEnabled()
        {
            if (_liveApply.Checked != true)
                return;
            RhinoDoc doc = RhinoDoc.ActiveDoc;
            RhinoView view = doc?.Views.ActiveView;
            if (view == null)
                return;
            ProjectionController.Instance.Apply(doc, view, _editor.Spec);
        }

        private void RefreshStatus()
        {
            RhinoDoc doc = RhinoDoc.ActiveDoc;
            RhinoView view = doc?.Views.ActiveView;
            if (view == null)
            {
                _status.Text = "No active viewport.";
                return;
            }
            ProjectionSettings s = ProjectionController.Instance.ForViewport(view.ActiveViewport.Id);
            if (s.Enabled && s.Active != null)
                _status.Text = $"Active: {s.Active.Name}" + (s.IsVisualOnly ? " (visual-only)" : " (modelable)");
            else
                _status.Text = "No projection applied to this viewport.";
        }

        // --- Registration -------------------------------------------------

        public static void Register()
        {
            // The embedded-resource overload avoids the System.Drawing.Icon dependency that is
            // unavailable in .NET Core Rhino 8/9 builds, but does not exist in the Rhino 6 SDK.
#if NETFRAMEWORK
            Panels.RegisterPanel(
                ParallelProjToolkitPlugin.Instance,
                typeof(ProjectionPanel),
                "Parallel Projection",
                null);
#else
            Panels.RegisterPanel(
                ParallelProjToolkitPlugin.Instance,
                typeof(ProjectionPanel),
                "Parallel Projection",
                typeof(ProjectionPanel).Assembly,
                null,
                PanelType.System);
#endif
        }

        public static void Open()
        {
            Panels.OpenPanel(PanelId);
        }
    }
}
