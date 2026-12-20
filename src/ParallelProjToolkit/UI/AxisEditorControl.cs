using System;
using Eto.Drawing;
using Eto.Forms;
using ParallelProjToolkit.Core;

namespace ParallelProjToolkit.UI
{
    /// <summary>
    /// Interactive 2D axis editor: draws the three projected axes (X red, Y green, Z blue)
    /// as they will appear on the sheet, with length proportional to the reduction
    /// coefficient. Dragging an axis shaft rotates it in 5-degree steps; dragging its colored
    /// endpoint also changes its radius/reduction coefficient, restricted to common drafting
    /// ratios. Finer angles and coefficients can be typed numerically in the panel —
    /// the control is two-way bound through <see cref="Spec"/>.
    /// Angles are measured clockwise from vertical-up (Z = 0 degrees by default), matching
    /// the projection math core.
    /// </summary>
    public class AxisEditorControl : Drawable
    {
        private static readonly Color[] AxisColors =
        {
            Color.FromArgb(0xE0, 0x30, 0x30), // X red
            Color.FromArgb(0x2A, 0xA0, 0x2A), // Y green
            Color.FromArgb(0x30, 0x50, 0xE0), // Z blue
        };
        private static readonly string[] AxisNames = { "X", "Y", "Z" };

        private const double AngleSnapDegrees = 5.0;
        private static readonly double[] CoefficientSnapValues = { 1.0, 0.75, 0.666, 0.5, 0.333, 0.25 };

        private enum AxisDragMode
        {
            None,
            Rotate,
            RotateAndScale,
        }

        private ProjectionPreset _spec;
        private readonly bool[] _locked = { false, false, false };
        private int _dragAxis = -1;
        private AxisDragMode _dragMode = AxisDragMode.None;

        public AxisEditorControl()
        {
            _spec = ProjectionPresets.Isometric.Clone();
            _spec.Name = "Custom";
            MinimumSize = new Size(180, 180);
        }

        /// <summary>Raised when the user drags an axis, so the panel can sync numeric inputs.</summary>
        public event EventHandler SpecChanged;

        /// <summary>The projection spec being edited. Mutated live while dragging.</summary>
        public ProjectionPreset Spec
        {
            get => _spec;
            set
            {
                _spec = value;
                Invalidate();
            }
        }

        // Accessors used by the panel for two-way binding.
        public double GetAngle(int axis) => axis == 0 ? _spec.ThetaX : axis == 1 ? _spec.ThetaY : _spec.ThetaZ;
        public double GetCoeff(int axis) => axis == 0 ? _spec.Kx : axis == 1 ? _spec.Ky : _spec.Kz;

        /// <summary>Whether an axis participates in the orthogonal lock.</summary>
        public bool IsAxisLocked(int axis) => _locked[axis];

        /// <summary>Sets whether an axis participates in the orthogonal lock.</summary>
        public void SetAxisLocked(int axis, bool locked)
        {
            _locked[axis] = locked;
        }

        public void SetAngle(int axis, double angleDeg)
        {
            double delta = angleDeg - GetAngle(axis);
            if (axis == 0) _spec.ThetaX = angleDeg;
            else if (axis == 1) _spec.ThetaY = angleDeg;
            else _spec.ThetaZ = angleDeg;

            // Orthogonal lock: rotating a locked axis rotates its locked partners rigidly,
            // which keeps orthogonal pairs exactly orthogonal. Two-dimensional sheets cannot
            // host three mutually orthogonal axes, so rigid rotation is the coherent rule
            // for any number of locked axes.
            if (delta != 0.0 && _locked[axis])
            {
                double[] angles = { _spec.ThetaX, _spec.ThetaY, _spec.ThetaZ };
                AxisOrthogonalityLock.PropagateRotation(angles, _locked, axis, delta);
                _spec.ThetaX = angles[0];
                _spec.ThetaY = angles[1];
                _spec.ThetaZ = angles[2];
            }

            Invalidate();
        }

        /// <summary>
        /// Snaps one axis to the nearest exact 90-degree offset from a reference axis without
        /// triggering lock propagation. Used when a lock checkbox is first enabled: only the
        /// newly locked axis moves, so the constraint becomes visible immediately.
        /// </summary>
        public void SnapAxisOrthogonalTo(int axis, int referenceAxis)
        {
            double snapped = AxisOrthogonalityLock.SnapToOrthogonal(GetAngle(referenceAxis), GetAngle(axis));
            if (axis == 0) _spec.ThetaX = snapped;
            else if (axis == 1) _spec.ThetaY = snapped;
            else _spec.ThetaZ = snapped;
            Invalidate();
        }

        public void SetCoeff(int axis, double k)
        {
            if (axis == 0) _spec.Kx = k;
            else if (axis == 1) _spec.Ky = k;
            else _spec.Kz = k;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            RectangleF rect = new RectangleF(Size);
            PointF center = new PointF(rect.Width / 2f, rect.Height / 2f);
            float radius = Math.Min(rect.Width, rect.Height) / 2f - 14f;

            // Concentric reference circles for the coefficient snap values. The outer
            // circle is coefficient 1.0; inner rings make radial dragging legible.
            using (var ringPen = new Pen(Color.FromGrayscale(0.58f), 1f))
            {
                foreach (double coefficient in CoefficientSnapValues)
                {
                    float ringRadius = (float)(radius * coefficient);
                    g.DrawEllipse(ringPen,
                        center.X - ringRadius, center.Y - ringRadius, ringRadius * 2f, ringRadius * 2f);
                }
            }

            // Angle reference ticks every 15 degrees, with slightly longer ticks at 45-degree
            // positions. Dragging itself snaps more finely, to 5 degrees.
            using (var tickPen = new Pen(Color.FromGrayscale(0.48f), 1f))
            {
                for (int degrees = 0; degrees < 360; degrees += 15)
                {
                    double u;
                    double v;
                    ProjectionMath.SheetDirection(degrees, out u, out v);
                    float tickLength = degrees % 45 == 0 ? 6f : 3f;
                    var outer = new PointF(
                        center.X + (float)(u * radius),
                        center.Y - (float)(v * radius));
                    var inner = new PointF(
                        center.X + (float)(u * (radius - tickLength)),
                        center.Y - (float)(v * (radius - tickLength)));
                    g.DrawLine(tickPen, inner, outer);
                }
            }

            // Vertical-up reference tick (0 degrees).
            using (var pen = new Pen(Color.FromGrayscale(0.6f), 1f) { DashStyle = DashStyles.Dash })
                g.DrawLine(pen, center, new PointF(center.X, center.Y - radius));

            var font = new Font(SystemFont.Default, 9);
            for (int i = 0; i < 3; i++)
            {
                PointF end = AxisEnd(i, center, radius);
                g.DrawLine(new Pen(AxisColors[i], 2.5f), center, end);
                g.FillEllipse(AxisColors[i], end.X - 4, end.Y - 4, 8, 8);
                var labelPos = new PointF(
                    center.X + (end.X - center.X) * 1.15f - 4,
                    center.Y + (end.Y - center.Y) * 1.15f - 6);
                g.DrawText(font, AxisColors[i], labelPos, AxisNames[i]);
            }
        }

        private PointF AxisEnd(int axis, PointF center, float radius)
        {
            double angle = GetAngle(axis);
            double k = GetCoeff(axis);
            double u, v;
            ProjectionMath.SheetDirection(angle, out u, out v);
            // Sheet v is up; screen y is down — flip v.
            return new PointF(
                center.X + (float)(u * k * radius),
                center.Y - (float)(v * k * radius));
        }

        private int HitTestAxis(PointF point, out bool endpointHit)
        {
            endpointHit = false;
            RectangleF rect = new RectangleF(Size);
            PointF center = new PointF(rect.Width / 2f, rect.Height / 2f);
            float radius = Math.Min(rect.Width, rect.Height) / 2f - 14f;

            int bestEndpoint = -1;
            float bestEndpointDist = 11f;
            int bestShaft = -1;
            float bestShaftDist = 8f;
            for (int i = 0; i < 3; i++)
            {
                PointF end = AxisEnd(i, center, radius);
                float endpointDistance = (float)Math.Sqrt((end.X - point.X) * (end.X - point.X) + (end.Y - point.Y) * (end.Y - point.Y));
                if (endpointDistance < bestEndpointDist)
                {
                    bestEndpointDist = endpointDistance;
                    bestEndpoint = i;
                }

                float shaftDistance = DistanceToSegment(point, center, end);
                if (shaftDistance < bestShaftDist)
                {
                    bestShaftDist = shaftDistance;
                    bestShaft = i;
                }
            }

            if (bestEndpoint >= 0)
            {
                endpointHit = true;
                return bestEndpoint;
            }

            return bestShaft;
        }

        private static float DistanceToSegment(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float len2 = dx * dx + dy * dy;
            if (len2 < 1e-6f)
                return (float)Math.Sqrt((p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y));
            float t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
            t = Math.Max(0f, Math.Min(1f, t));
            float px = a.X + t * dx - p.X, py = a.Y + t * dy - p.Y;
            return (float)Math.Sqrt(px * px + py * py);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            bool endpointHit;
            _dragAxis = HitTestAxis(e.Location, out endpointHit);
            _dragMode = _dragAxis < 0
                ? AxisDragMode.None
                : endpointHit ? AxisDragMode.RotateAndScale : AxisDragMode.Rotate;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragAxis < 0 || _dragMode == AxisDragMode.None)
                return;

            RectangleF rect = new RectangleF(Size);
            float cx = rect.Width / 2f, cy = rect.Height / 2f;
            float radius = Math.Min(rect.Width, rect.Height) / 2f - 14f;
            double dx = e.Location.X - cx;
            double dyUp = -(e.Location.Y - cy); // flip screen y back to sheet up
            double radialDistance = Math.Sqrt(dx * dx + dyUp * dyUp);
            if (radialDistance < 2.0)
                return; // too close to center, angle unstable

            // Angle clockwise from vertical-up: atan2(u, v), snapped to 5-degree steps.
            double angle = Math.Atan2(dx, dyUp) * 180.0 / Math.PI;
            angle = Math.Round(angle / AngleSnapDegrees) * AngleSnapDegrees;
            SetAngle(_dragAxis, angle);

            if (_dragMode == AxisDragMode.RotateAndScale && radius > 1e-6f)
            {
                double coefficient = radialDistance / radius;
                coefficient = Math.Max(0.05, Math.Min(1.15, coefficient));
                coefficient = SnapCoefficient(coefficient);
                SetCoeff(_dragAxis, coefficient);
            }

            SpecChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragAxis = -1;
            _dragMode = AxisDragMode.None;
        }

        private static double SnapCoefficient(double coefficient)
        {
            double best = CoefficientSnapValues[0];
            double bestDistance = Math.Abs(coefficient - best);
            foreach (double snap in CoefficientSnapValues)
            {
                double distance = Math.Abs(coefficient - snap);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = snap;
                }
            }

            return best;
        }
    }
}
