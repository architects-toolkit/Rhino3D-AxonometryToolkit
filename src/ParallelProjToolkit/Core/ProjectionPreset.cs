using System.Collections.Generic;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// A named or custom projection spec: per-axis sheet angles (degrees, clockwise from
    /// vertical-up) and per-axis reduction coefficients.
    /// </summary>
    public sealed class ProjectionPreset
    {
        public string Name { get; set; }
        public double ThetaX { get; set; }
        public double ThetaY { get; set; }
        public double ThetaZ { get; set; }
        public double Kx { get; set; } = 1.0;
        public double Ky { get; set; } = 1.0;
        public double Kz { get; set; } = 1.0;

        /// <summary>True when this spec is realizable by rotating a parallel camera (no shear).</summary>
        public bool IsShearFree
        {
            get
            {
                double[] r0, r1;
                ProjectionMath.SheetRows(ThetaX, ThetaY, ThetaZ, Kx, Ky, Kz, out r0, out r1);
                return ProjectionMath.IsShearFree(r0, r1, ProjectionMath.ShearFreeTolerance);
            }
        }

        public ProjectionPreset Clone()
        {
            return (ProjectionPreset)MemberwiseClone();
        }
    }

    /// <summary>
    /// Built-in named projections. Angles are degrees clockwise from vertical-up on the sheet.
    /// Axonometric values follow standard drafting geometry; oblique values follow the usual
    /// descriptive-geometry conventions. Values marked approximate in comments should be
    /// verified against the relevant standards (DIN 5 / ISO 5456) during implementation.
    /// </summary>
    public static class ProjectionPresets
    {
        // --- Axonometric family (shear-free, camera-based) ---

        public static ProjectionPreset Isometric => new ProjectionPreset
        {
            Name = "Isometric",
            // Z up; architectural sheet orientation with X down-left and Y down-right;
            // all equal scale.
            ThetaX = 240.0, ThetaY = 120.0, ThetaZ = 0.0,
            Kx = 1.0, Ky = 1.0, Kz = 1.0,
        };

        public static ProjectionPreset Dimetric => new ProjectionPreset
        {
            Name = "Dimetric",
            // Orthographic 2:1 dimetric: X/Y recede symmetrically at atan(1/2)
            // below horizontal. With Z vertical and unit coefficient, the shear-free
            // row-norm constraint requires Kx = Ky = sqrt(5/6). This is distinct
            // from DIN-5, which is the standardized dimetric projection below.
            ThetaX = 243.43494882292201, ThetaY = 116.56505117707799, ThetaZ = 0.0,
            Kx = System.Math.Sqrt(5.0 / 6.0),
            Ky = System.Math.Sqrt(5.0 / 6.0),
            Kz = 1.0,
        };

        public static ProjectionPreset Trimetric => new ProjectionPreset
        {
            Name = "Trimetric",
            // Canonical orthographic trimetric example with Z vertical, X down-left,
            // Y down-right, and pairwise axis angles X/Z = 105°, Y/Z = 120°, X/Y = 135°.
            // The three coefficients are fixed by the shear-free constraints; their
            // exact normalized ratios are sqrt(sqrt(3)/2), sqrt(1/2), and 1.
            ThetaX = 255.0, ThetaY = 120.0, ThetaZ = 0.0,
            Kx = System.Math.Sqrt(System.Math.Sqrt(3.0) / 2.0),
            Ky = System.Math.Sqrt(0.5),
            Kz = 1.0,
        };

        // --- Oblique family (sheared, conduit-based) ---

        public static ProjectionPreset Cavalier => new ProjectionPreset
        {
            Name = "Cavalier",
            // Front face true shape: X horizontal-right, Z up; depth (Y) recedes at 45 degrees, full scale.
            ThetaX = 90.0, ThetaZ = 0.0, ThetaY = 45.0,
            Kx = 1.0, Kz = 1.0, Ky = 1.0,
        };

        public static ProjectionPreset Cabinet => new ProjectionPreset
        {
            Name = "Cabinet",
            // Cavalier with depth at half scale.
            ThetaX = 90.0, ThetaZ = 0.0, ThetaY = 45.0,
            Kx = 1.0, Kz = 1.0, Ky = 0.5,
        };

        public static ProjectionPreset Military => new ProjectionPreset
        {
            Name = "Military",
            // Plan-oblique default axes requested for architectural drafting:
            // X down-right, Y up-right, Z vertical-up; all axes at full scale.
            ThetaX = 150.0, ThetaY = 60.0, ThetaZ = 0.0,
            Kx = 1.0, Ky = 1.0, Kz = 1.0,
        };

        public static ProjectionPreset Din5 => new ProjectionPreset
        {
            Name = "DIN-5",
            // Exact dimetric DIN-5 geometry in the normalized drafting form endorsed by
            // DIN 5 / ISO 5456-3 practice: the true reduction coefficients 2*sqrt(2)/3 and
            // sqrt(2)/3 are in the exact ratio 2:1, so normalizing X/Z to 1 and Y to 0.5 is
            // a uniform rescale of the same orthographic projection (the standard drafting
            // convention, enlarged by the factor 1.06 cited in the literature). Uniform
            // scaling preserves the shear-free invariant, so DIN-5 stays camera-realizable
            // with identical axis angles; coefficients now also land exactly on the axis
            // editor snap rings. The exact axis angles are acos(-1/8) and acos(-sqrt(7)/4);
            // the positive Y direction is reversed for the architectural sheet orientation
            // requested for this plug-in.
            ThetaX = 97.1807557814583, ThetaZ = 0.0, ThetaY = 48.5903778907291,
            Kx = 1.0,
            Ky = 0.5,
            Kz = 1.0,
        };

        public static ProjectionPreset Hejduk => new ProjectionPreset
        {
            Name = "Hejduk",
            // Hejduk default axes requested for architectural drafting:
            // X vertical-down, Y horizontal-right, Z vertical-up; all axes at full scale.
            ThetaX = 180.0, ThetaY = 90.0, ThetaZ = 0.0,
            Kx = 1.0, Ky = 1.0, Kz = 1.0,
        };

        public static IReadOnlyList<ProjectionPreset> All => new[]
        {
            Isometric, Dimetric, Trimetric, Cavalier, Cabinet, Military, Din5, Hejduk,
        };

        /// <summary>
        /// Returns the built-in projection name whose parameters match <paramref name="preset"/>.
        /// Explicitly named custom presets keep their name; all other unmatched specifications
        /// use the generic viewport title.
        /// </summary>
        /// <param name="preset">Projection specification to classify.</param>
        public static string DisplayNameFor(ProjectionPreset preset)
        {
            if (preset == null)
                return "Parallel Projection";

            foreach (ProjectionPreset named in All)
            {
                if (AnglesEquivalent(preset.ThetaX, named.ThetaX)
                    && AnglesEquivalent(preset.ThetaY, named.ThetaY)
                    && AnglesEquivalent(preset.ThetaZ, named.ThetaZ)
                    && NearlyEqual(preset.Kx, named.Kx)
                    && NearlyEqual(preset.Ky, named.Ky)
                    && NearlyEqual(preset.Kz, named.Kz))
                    return named.Name;
            }

            if (!string.IsNullOrWhiteSpace(preset.Name)
                && !string.Equals(preset.Name, "Custom", System.StringComparison.OrdinalIgnoreCase))
                return preset.Name;

            return "Parallel Projection";
        }

        private static bool AnglesEquivalent(double a, double b)
        {
            double delta = (a - b) % 360.0;
            if (delta > 180.0)
                delta -= 360.0;
            else if (delta < -180.0)
                delta += 360.0;
            return System.Math.Abs(delta) <= 1e-6;
        }

        private static bool NearlyEqual(double a, double b)
        {
            return System.Math.Abs(a - b) <= 1e-6;
        }
    }
}
