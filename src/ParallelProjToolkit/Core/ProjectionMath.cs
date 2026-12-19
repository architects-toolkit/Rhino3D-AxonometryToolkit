using System;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// Pure-math core for generalized parallel projections.
    ///
    /// A projection is specified by, for each world axis (X, Y, Z):
    ///  - the angle (degrees) of the axis on the sheet, measured clockwise from vertical-up
    ///    (Z defaults to 0 = pointing up), and
    ///  - a reduction coefficient (1.0 = true length on the sheet, 0.5 = half scale).
    ///
    /// The sheet coordinate system: u = right, v = up.
    /// This matches the reference Grasshopper definition: axis unit vector on the sheet is
    /// u(theta) = (sin theta, cos theta), scaled by the coefficient.
    /// </summary>
    public static class ProjectionMath
    {
        public const double ShearFreeTolerance = 1e-6;

        /// <summary>Screen-space sheet direction for an angle measured clockwise from vertical-up.</summary>
        public static void SheetDirection(double angleDeg, out double u, out double v)
        {
            double a = angleDeg * Math.PI / 180.0;
            u = Math.Sin(a);
            v = Math.Cos(a);
        }

        /// <summary>
        /// The two sheet rows r0 (u coefficients) and r1 (v coefficients) of the 2x3
        /// projection matrix P: screen_u = r0 . xyz, screen_v = r1 . xyz.
        /// </summary>
        public static void SheetRows(
            double thetaX, double thetaY, double thetaZ,
            double kx, double ky, double kz,
            out double[] r0, out double[] r1)
        {
            double ux, vx, uy, vy, uz, vz;
            SheetDirection(thetaX, out ux, out vx);
            SheetDirection(thetaY, out uy, out vy);
            SheetDirection(thetaZ, out uz, out vz);
            r0 = new[] { kx * ux, ky * uy, kz * uz };
            r1 = new[] { kx * vx, ky * vy, kz * vz };
        }

        /// <summary>
        /// True projection (viewing) direction in world space: the null direction of the
        /// 2x3 sheet matrix, i.e. the cross product of the sheet rows. Points differing by
        /// a multiple of this vector project to the same sheet point.
        /// </summary>
        public static double[] ProjectionDirection(double[] r0, double[] r1)
        {
            return new[]
            {
                r0[1] * r1[2] - r0[2] * r1[1],
                r0[2] * r1[0] - r0[0] * r1[2],
                r0[0] * r1[1] - r0[1] * r1[0],
            };
        }

        /// <summary>
        /// Builds the 4x4 model transform for the display-conduit path, assuming a
        /// top-view parallel camera looking down -Z (screen x = world x', y = world y',
        /// depth = world z'). Rows 0/1 are the sheet rows; row 2 is the projection
        /// direction so occlusion ordering matches the true viewing direction.
        /// </summary>
        public static Matrix4 BuildModelTransform(
            double thetaX, double thetaY, double thetaZ,
            double kx, double ky, double kz)
        {
            double[] r0, r1;
            SheetRows(thetaX, thetaY, thetaZ, kx, ky, kz, out r0, out r1);
            double[] depth = ProjectionDirection(r0, r1);
            double len = Math.Sqrt(depth[0] * depth[0] + depth[1] * depth[1] + depth[2] * depth[2]);
            if (len < 1e-12)
                depth = new[] { 0.0, 0.0, 1.0 }; // degenerate spec; fall back to plain depth
            else
                depth = new[] { depth[0] / len, depth[1] / len, depth[2] / len };

            Matrix4 m = Matrix4.Identity;
            m.M00 = r0[0]; m.M01 = r0[1]; m.M02 = r0[2]; m.M03 = 0.0;
            m.M10 = r1[0]; m.M11 = r1[1]; m.M12 = r1[2]; m.M13 = 0.0;
            m.M20 = depth[0]; m.M21 = depth[1]; m.M22 = depth[2]; m.M23 = 0.0;
            m.M30 = 0.0; m.M31 = 0.0; m.M32 = 0.0; m.M33 = 1.0;
            return m;
        }

        /// <summary>
        /// A projection is shear-free (true axonometric: realizable by rotating a parallel
        /// camera, no display-conduit shear needed) iff the sheet rows are orthogonal and
        /// of equal norm. Coefficients must be positive; zero/negative rows are degenerate.
        /// </summary>
        public static bool IsShearFree(double[] r0, double[] r1, double tolerance)
        {
            double dot = r0[0] * r1[0] + r0[1] * r1[1] + r0[2] * r1[2];
            double n0 = Math.Sqrt(r0[0] * r0[0] + r0[1] * r0[1] + r0[2] * r0[2]);
            double n1 = Math.Sqrt(r1[0] * r1[0] + r1[1] * r1[1] + r1[2] * r1[2]);
            double scale = Math.Max(n0, n1);
            if (scale < 1e-12)
                return false;
            return Math.Abs(dot) <= tolerance * scale * scale
                && Math.Abs(n0 - n1) <= tolerance * scale;
        }

        /// <summary>
        /// For a shear-free projection, derives the camera frame in world space:
        /// cameraX/cameraY are the world directions whose images are sheet +u / +v, and
        /// cameraDirection points from the camera toward the scene. Returns false when the
        /// projection is not shear-free.
        /// </summary>
        public static bool TryGetAxonometricCamera(
            double thetaX, double thetaY, double thetaZ,
            double kx, double ky, double kz,
            out double[] cameraX, out double[] cameraY, out double[] cameraDirection)
        {
            cameraX = cameraY = cameraDirection = null;
            double[] r0, r1;
            SheetRows(thetaX, thetaY, thetaZ, kx, ky, kz, out r0, out r1);
            if (!IsShearFree(r0, r1, ShearFreeTolerance))
                return false;

            double n0 = Math.Sqrt(r0[0] * r0[0] + r0[1] * r0[1] + r0[2] * r0[2]);
            double n1 = Math.Sqrt(r1[0] * r1[0] + r1[1] * r1[1] + r1[2] * r1[2]);
            if (n0 < 1e-12 || n1 < 1e-12)
                return false;

            // r0/n0 is the first row of a rotation: the world-space image of the camera X
            // axis under that rotation. Inverting: the camera X axis in world coordinates
            // is that same vector (orthonormal rows/columns).
            cameraX = new[] { r0[0] / n0, r0[1] / n0, r0[2] / n0 };
            cameraY = new[] { r1[0] / n1, r1[1] / n1, r1[2] / n1 };
            double[] w = ProjectionDirection(r0, r1);
            double nw = Math.Sqrt(w[0] * w[0] + w[1] * w[1] + w[2] * w[2]);
            if (nw < 1e-12)
                return false;
            // Camera looks along the projection direction, into the scene.
            cameraDirection = new[] { -w[0] / nw, -w[1] / nw, -w[2] / nw };
            return true;
        }
    }
}
