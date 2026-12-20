using System;
using System.Runtime.InteropServices;
using Eto.Forms;
using ParallelProjToolkit.Core;
using Rhino;
using Rhino.Display;
using Rhino.UI;

namespace ParallelProjToolkit.UI
{
    /// <summary>
    /// Docked side panel: preset buttons for the named projections, per-axis numeric inputs
    /// (angle and reduction coefficient), and apply/clear actions targeting the active viewport.
    /// The interactive draggable axis editor is added in a later phase; the numeric inputs
    /// already define the full custom-projection space.
    /// </summary>
    [Guid(PanelGuidString)]
    public class ProjectionPanel : Panel
    {
        private const string PanelGuidString = "A7CF61E3-5A5E-4F3E-9D4B-3A6C1F2E8B01";
        public static readonly Guid PanelId = new Guid(PanelGuidString);

        private readonly NumericStepper[] _angles = new NumericStepper[3];
        private readonly NumericStepper[] _coeffs = new NumericStepper[3];
        private readonly CheckBox[] _orthoLocks = new CheckBox[3];
        private readonly Label _status;
        private readonly AxisEditorControl _editor = new AxisEditorControl();
        private readonly CheckBox _liveApply = new CheckBox { Text = "Apply live while editing", Checked = false };
        private bool _syncing;

        public ProjectionPanel()
        {
            var orthographicPresetLayout = new StackLayout { Spacing = 4 };
            var obliquePresetLayout = new StackLayout { Spacing = 4 };
            AddPresetButton(orthographicPresetLayout, ProjectionPresets.Isometric);
            AddPresetButton(orthographicPresetLayout, ProjectionPresets.Dimetric);
            AddPresetButton(orthographicPresetLayout, ProjectionPresets.Trimetric);
            AddPresetButton(orthographicPresetLayout, ProjectionPresets.Din5);
            AddPresetButton(obliquePresetLayout, ProjectionPresets.Cavalier);
            AddPresetButton(obliquePresetLayout, ProjectionPresets.Cabinet);
            AddPresetButton(obliquePresetLayout, ProjectionPresets.Military);
            AddPresetButton(obliquePresetLayout, ProjectionPresets.Hejduk);

            var presetLayout = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Items =
                {
                    new StackLayout
                    {
                        Spacing = 4,
                        Items =
                        {
                            new Label { Text = "Orthographic", Font = new Eto.Drawing.Font(Eto.Drawing.SystemFont.Bold) },
                            orthographicPresetLayout,
                        },
                    },
                    new StackLayout
                    {
                        Spacing = 4,
                        Items =
                        {
                            new Label { Text = "Oblique", Font = new Eto.Drawing.Font(Eto.Drawing.SystemFont.Bold) },
                            obliquePresetLayout,
                        },
                    },
                },
            };

            // Column headers instead of per-row inline labels: repeating "Angle°"/"Coeff" on
            // every row costs ~90px of width and forces clipping in narrow panels.
            var grid = new TableLayout { Spacing = new Eto.Drawing.Size(6, 4) };
            grid.Rows.Add(new TableRow(
                new Label { Text = " " },
                new Label { Text = "Angle°", VerticalAlignment = VerticalAlignment.Center },
                new Label { Text = "Coeff", VerticalAlignment = VerticalAlignment.Center }));
            string[] axisNames = { "X", "Y", "Z" };
            // Color-coded single letters matching the axis editor — the "(red)"-style suffixes
            // cost ~45px of row width and force clipping in narrow panels.
            var axisLabelColors = new[]
            {
                Eto.Drawing.Color.FromArgb(0xE0, 0x30, 0x30),
                Eto.Drawing.Color.FromArgb(0x2A, 0xA0, 0x2A),
                Eto.Drawing.Color.FromArgb(0x30, 0x50, 0xE0),
            };
            for (int i = 0; i < 3; i++)
            {
                _angles[i] = new NumericStepper { MinValue = -360, MaxValue = 360, Value = i == 2 ? 0 : 90, DecimalPlaces = 6 };
                _coeffs[i] = new NumericStepper { MinValue = 0.01, MaxValue = 10, Value = 1.0, DecimalPlaces = 6, Increment = 0.05 };
                grid.Rows.Add(new TableRow(
                    new Label { Text = axisNames[i], TextColor = axisLabelColors[i], Font = new Eto.Drawing.Font(Eto.Drawing.SystemFont.Bold), VerticalAlignment = VerticalAlignment.Center },
                    _angles[i],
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
                    // Lock propagation may have rotated partner axes — re-sync their inputs.
                    SyncInputsFromEditor();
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

            // Orthogonal lock checkboxes: locked axes rotate rigidly together so orthogonal
            // pairs stay exactly orthogonal while dragging or editing angles.
            string[] lockNames = { "X", "Y", "Z" };
            var lockLayout = new StackLayout { Orientation = Orientation.Horizontal, Spacing = 2 };
            lockLayout.Items.Add(new Label { Text = "Lock orthogonal:", VerticalAlignment = VerticalAlignment.Center });
            for (int i = 0; i < 3; i++)
            {
                int capturedAxis = i;
                _orthoLocks[i] = new CheckBox { Text = lockNames[i], Checked = false };
                _orthoLocks[i].CheckedChanged += (s2, e2) =>
                {
                    if (_syncing) return;
                    bool isChecked = _orthoLocks[capturedAxis].Checked == true;
                    _syncing = true;
                    if (isChecked)
                    {
                        // Snap to the nearest exact 90-degree offset from the first other
                        // locked axis so the constraint is visible immediately. Only the
                        // newly locked axis moves; the reference frame stays untouched.
                        for (int other = 0; other < 3; other++)
                        {
                            if (other != capturedAxis && _orthoLocks[other].Checked == true)
                            {
                                _editor.SnapAxisOrthogonalTo(capturedAxis, other);
                                break;
                            }
                        }
                    }
                    _editor.SetAxisLocked(capturedAxis, isChecked);
                    SyncInputsFromEditor();
                    _syncing = false;
                    ApplyLiveIfEnabled();
                };
                lockLayout.Items.Add(_orthoLocks[capturedAxis]);
            }

            var applyCustom = new Button { Text = "Apply custom projection" };
            applyCustom.Click += (s, e) => ApplyToActiveView(CurrentCustomSpec());
            var clear = new Button { Text = "Clear projection (restore normal view)" };
            clear.Click += (s, e) => ClearActiveView();
            var make2d = new Button { Text = "Generate 2D drawing (Make2D) from current projection" };
            make2d.Click += (s2, e2) => RhinoApp.RunScript("_ParallelProjectionMake2D", false);
            var refresh = new Button { Text = "Read active viewport state" };
            refresh.Click += (s, e) => RefreshStatus();

            _status = new Label { Text = "No projection applied.", Wrap = WrapMode.Word };

            var contentLayout = new StackLayout
            {
                Padding = 8,
                Spacing = 8,
                Items =
                {
                    new Label { Text = "Projection presets", Font = new Eto.Drawing.Font(Eto.Drawing.SystemFont.Bold) },
                    presetLayout,
                    new Label { Text = " " },
                    new Label { Text = "Custom projection", Font = new Eto.Drawing.Font(Eto.Drawing.SystemFont.Bold) },
                    _editor,
                    lockLayout,
                    _liveApply,
                    new Label { Text = "Angles measured clockwise from vertical-up on the sheet (Z = 0° by default). Coefficient 1.0 = true length.", Wrap = WrapMode.Word },
                    grid,
                    applyCustom,
                    clear,
                    make2d,
                    refresh,
                    new Label { Text = " " },
                    _status,
                },
            };
            // Vertical-only scrolling: in a Scrollable the available width is infinite during
            // measurement, so wrapping labels would otherwise report their full single-line
            // width and force a horizontal scrollbar. Pinning the content width to 1 makes the
            // preferred width negligible, ExpandContentWidth then stretches content to exactly
            // the visible width, and word-wrapping labels reflow to the panel width instead of
            // clipping (Eto issue picoe/Eto#973).
            contentLayout.Width = 1;
            Content = new Scrollable
            {
                ExpandContentWidth = true,
                ExpandContentHeight = true,
                Content = contentLayout,
            };
        }

        private void AddPresetButton(StackLayout layout, ProjectionPreset preset)
        {
            var button = new Button { Text = preset.Name };
            button.Click += (s, e) => ApplyToActiveView(preset);
            layout.Items.Add(button);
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
            // Presets with an undistorted plane have exactly orthogonal axis pairs on the
            // sheet (cavalier/cabinet: X perpendicular Z; military/Hejduk: X perpendicular Y).
            // Auto-enable the matching lock checkboxes so the pair rotates rigidly.
            bool[] orthogonalAxes = AxisOrthogonalityLock.DetectOrthogonalAxes(preset.ThetaX, preset.ThetaY, preset.ThetaZ);
            for (int i = 0; i < 3; i++)
            {
                _orthoLocks[i].Checked = orthogonalAxes[i];
                _editor.SetAxisLocked(i, orthogonalAxes[i]);
            }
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
