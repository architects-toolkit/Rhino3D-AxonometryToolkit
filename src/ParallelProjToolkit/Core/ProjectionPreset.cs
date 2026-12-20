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
            // Z up; X 30 degrees down-right, Y 30 degrees down-left; all equal scale.
            ThetaX = 120.0, ThetaY = 240.0, ThetaZ = 0.0,
            Kx = 1.0, Ky = 1.0, Kz = 1.0,
        };

        public static ProjectionPreset Dimetric => new ProjectionPreset
        {
            Name = "Dimetric",
            // Common 2:1 dimetric: X/Y recede symmetrically at ~26.57 degrees below horizontal.
            // Approximate standard values; verify against DIN 5 during implementation.
            ThetaX = 116.57, ThetaY = 243.43, ThetaZ = 0.0,
            Kx = 0.943, Ky = 0.943, Kz = 1.0,
        };

        public static ProjectionPreset Trimetric => new ProjectionPreset
        {
            Name = "Trimetric",
            // Approximate trimetric with three distinct axis scales/angles.
            ThetaX = 108.0, ThetaY = 235.0, ThetaZ = 0.0,
            Kx = 0.9, Ky = 0.85, Kz = 1.0,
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
            // Plan true shape: X right, Y down; vertical (Z) recedes up-right at 45 degrees, full scale.
            ThetaX = 90.0, ThetaY = 180.0, ThetaZ = 45.0,
            Kx = 1.0, Ky = 1.0, Kz = 1.0,
        };

        public static ProjectionPreset Din5 => new ProjectionPreset
        {
            Name = "DIN-5",
            // DIN 5 axonometric approximation; verify exact DIN/ISO values during implementation.
            ThetaX = 97.0, ThetaZ = 0.0, ThetaY = 222.0,
            Kx = 1.0, Ky = 0.5, Kz = 1.0,
        };

        public static ProjectionPreset Egyptian => new ProjectionPreset
        {
            Name = "Egyptian",
            // Egyptian oblique: front true shape, depth recedes at 45 degrees at 2/3 scale (approximate).
            ThetaX = 90.0, ThetaZ = 0.0, ThetaY = 45.0,
            Kx = 1.0, Kz = 1.0, Ky = 2.0 / 3.0,
        };

        public static IReadOnlyList<ProjectionPreset> All => new[]
        {
            Isometric, Dimetric, Trimetric, Cavalier, Cabinet, Military, Din5, Egyptian,
        };
    }
}
