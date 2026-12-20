using System;
using ParallelProjToolkit.Core;
using Xunit;

namespace ParallelProjToolkit.Tests
{
    public class ProjectionMathTests
    {
        [Fact]
        public void SheetDirection_ZeroAngle_PointsUp()
        {
            ProjectionMath.SheetDirection(0.0, out double u, out double v);
            Assert.Equal(0.0, u, 10);
            Assert.Equal(1.0, v, 10);
        }

        [Fact]
        public void SheetDirection_90Degrees_PointsRight()
        {
            ProjectionMath.SheetDirection(90.0, out double u, out double v);
            Assert.Equal(1.0, u, 10);
            Assert.Equal(0.0, v, 10);
        }

        [Fact]
        public void Isometric_IsShearFree()
        {
            ProjectionMath.SheetRows(120.0, 240.0, 0.0, 1.0, 1.0, 1.0, out double[] r0, out double[] r1);
            Assert.True(ProjectionMath.IsShearFree(r0, r1, ProjectionMath.ShearFreeTolerance));
        }

        [Fact]
        public void Cavalier_IsNotShearFree()
        {
            ProjectionMath.SheetRows(90.0, 45.0, 0.0, 1.0, 1.0, 1.0, out double[] r0, out double[] r1);
            Assert.False(ProjectionMath.IsShearFree(r0, r1, ProjectionMath.ShearFreeTolerance));
        }

        [Fact]
        public void ProjectionDirection_IsNullDirectionOfSheetMatrix()
        {
            ProjectionMath.SheetRows(90.0, 45.0, 0.0, 1.0, 1.0, 1.0, out double[] r0, out double[] r1);
            double[] w = ProjectionMath.ProjectionDirection(r0, r1);
            double d0 = r0[0] * w[0] + r0[1] * w[1] + r0[2] * w[2];
            double d1 = r1[0] * w[0] + r1[1] * w[1] + r1[2] * w[2];
            Assert.Equal(0.0, d0, 8);
            Assert.Equal(0.0, d1, 8);
        }

        [Fact]
        public void ModelTransform_MapsWorldAxesToSheetVectors()
        {
            // Cavalier: X at 90 degrees (right), Z at 0 (up), Y receding at 45 degrees, all k=1.
            Matrix4 m = ProjectionMath.BuildModelTransform(90.0, 45.0, 0.0, 1.0, 1.0, 1.0);

            // World X axis (1,0,0) should project to sheet (sin90, cos90) = (1, 0).
            m.TransformPoint(1, 0, 0, out double ux, out double vx, out _);
            Assert.Equal(1.0, ux, 8);
            Assert.Equal(0.0, vx, 8);

            // World Z axis (0,0,1) should project to sheet (sin0, cos0) = (0, 1).
            m.TransformPoint(0, 0, 1, out double uz, out double vz, out _);
            Assert.Equal(0.0, uz, 8);
            Assert.Equal(1.0, vz, 8);

            // World Y axis (0,1,0) should project to sheet (sin45, cos45).
            m.TransformPoint(0, 1, 0, out double uy, out double vy, out _);
            Assert.Equal(Math.Sin(Math.PI / 4), uy, 8);
            Assert.Equal(Math.Cos(Math.PI / 4), vy, 8);
        }

        [Fact]
        public void ReductionCoefficient_ScalesSheetVector()
        {
            // Cabinet: depth axis at half scale.
            Matrix4 m = ProjectionMath.BuildModelTransform(90.0, 45.0, 0.0, 1.0, 0.5, 1.0);
            m.TransformPoint(0, 1, 0, out double uy, out double vy, out _);
            Assert.Equal(0.5 * Math.Sin(Math.PI / 4), uy, 8);
            Assert.Equal(0.5 * Math.Cos(Math.PI / 4), vy, 8);
        }

        [Fact]
        public void Isometric_CameraDerivation_OrthonormalFrame()
        {
            bool ok = ProjectionMath.TryGetAxonometricCamera(
                120.0, 240.0, 0.0, 1.0, 1.0, 1.0,
                out double[] cx, out double[] cy, out double[] cd);
            Assert.True(ok);
            Assert.Equal(1.0, Len(cx), 6);
            Assert.Equal(1.0, Len(cy), 6);
            Assert.Equal(1.0, Len(cd), 6);
            Assert.Equal(0.0, Dot(cx, cy), 6);
            Assert.Equal(0.0, Dot(cx, cd), 6);
            Assert.Equal(0.0, Dot(cy, cd), 6);
        }

        [Fact]
        public void Cavalier_CameraDerivation_Fails()
        {
            bool ok = ProjectionMath.TryGetAxonometricCamera(
                90.0, 45.0, 0.0, 1.0, 1.0, 1.0,
                out double[] cx, out double[] cy, out double[] cd);
            Assert.False(ok);
        }

        [Fact]
        public void Isometric_AxisForeshortening_MatchesTheory()
        {
            // In true isometric, each world axis projects to sqrt(2/3) of its length when
            // the camera path is used. The sheet rows' norm should be ~0.816 per unit axis.
            // Our spec uses k=1 for convenience (zoom is irrelevant), but the rows' norm
            // per axis column: the u/v magnitude of the X axis image should equal k here.
            ProjectionMath.SheetRows(120.0, 240.0, 0.0, 1.0, 1.0, 1.0, out double[] r0, out double[] r1);
            double imgX = Math.Sqrt(r0[0] * r0[0] + r1[0] * r1[0]);
            Assert.Equal(1.0, imgX, 8); // unit coefficient preserved exactly
        }

        [Fact]
        public void Din5_ExactPreset_RemainsShearFreeWithReversedPositiveY()
        {
            ProjectionPreset din = ProjectionPresets.Din5;
            Assert.True(din.IsShearFree);
            Assert.Equal(97.1807557814583, din.ThetaX, 8);
            Assert.Equal(48.5903778907291, din.ThetaY, 8);
            Assert.Equal(0.0, din.ThetaZ, 8);

            // Normalized drafting coefficients: the exact 2*sqrt(2)/3 : sqrt(2)/3 ratio is
            // exactly 2:1, so 1/0.5/1 is a uniform rescale of the same orthographic
            // projection and the shear-free invariant is preserved.
            Assert.Equal(1.0, din.Kx, 8);
            Assert.Equal(0.5, din.Ky, 8);
            Assert.Equal(1.0, din.Kz, 8);
        }

        [Fact]
        public void Din5_NormalizedCoefficients_AreUniformRescaleOfExactGeometry()
        {
            ProjectionPreset din = ProjectionPresets.Din5;
            double exactXz = 2.0 * Math.Sqrt(2.0) / 3.0;
            double exactY = Math.Sqrt(2.0) / 3.0;

            ProjectionMath.SheetRows(
                din.ThetaX, din.ThetaY, din.ThetaZ, din.Kx, din.Ky, din.Kz,
                out double[] normalized0, out double[] normalized1);
            ProjectionMath.SheetRows(
                din.ThetaX, din.ThetaY, din.ThetaZ, exactXz, exactY, exactXz,
                out double[] exact0, out double[] exact1);

            // Every sheet-row entry of the normalized form must be the exact-form entry
            // times the single uniform factor 1/exactXz (~1.06, the factor the literature
            // cites for the practical 1:0.5:1 drafting convention).
            double factor = 1.0 / exactXz;
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(exact0[i] * factor, normalized0[i], 8);
                Assert.Equal(exact1[i] * factor, normalized1[i], 8);
            }
        }

        [Fact]
        public void ArchitecturalAxonometricPresets_UseRequestedXYOrientation()
        {
            Assert.Equal(240.0, ProjectionPresets.Isometric.ThetaX, 8);
            Assert.Equal(120.0, ProjectionPresets.Isometric.ThetaY, 8);
            Assert.Equal(243.43494882292201, ProjectionPresets.Dimetric.ThetaX, 8);
            Assert.Equal(116.56505117707799, ProjectionPresets.Dimetric.ThetaY, 8);
            Assert.Equal(255.0, ProjectionPresets.Trimetric.ThetaX, 8);
            Assert.Equal(120.0, ProjectionPresets.Trimetric.ThetaY, 8);
        }

        [Fact]
        public void OrthographicNamedPresets_AreShearFree()
        {
            Assert.True(ProjectionPresets.Isometric.IsShearFree);
            Assert.True(ProjectionPresets.Dimetric.IsShearFree);
            Assert.True(ProjectionPresets.Trimetric.IsShearFree);
            Assert.True(ProjectionPresets.Din5.IsShearFree);
        }

        [Fact]
        public void OrthographicNamedPresets_ProduceCameraFrames()
        {
            foreach (ProjectionPreset preset in new[]
            {
                ProjectionPresets.Isometric,
                ProjectionPresets.Dimetric,
                ProjectionPresets.Trimetric,
                ProjectionPresets.Din5,
            })
            {
                Assert.True(ProjectionMath.TryGetAxonometricCamera(
                    preset.ThetaX, preset.ThetaY, preset.ThetaZ,
                    preset.Kx, preset.Ky, preset.Kz,
                    out double[] cx, out double[] cy, out double[] cd), preset.Name);
                Assert.Equal(0.0, Dot(cx, cy), 6);
                Assert.Equal(0.0, Dot(cx, cd), 6);
                Assert.Equal(0.0, Dot(cy, cd), 6);
            }
        }

        [Fact]
        public void ObliqueNamedPresets_AreNotShearFree()
        {
            Assert.False(ProjectionPresets.Cavalier.IsShearFree);
            Assert.False(ProjectionPresets.Cabinet.IsShearFree);
            Assert.False(ProjectionPresets.Military.IsShearFree);
            Assert.False(ProjectionPresets.Hejduk.IsShearFree);
        }

        [Fact]
        public void HejdukAndMilitary_UseRequestedArchitecturalDefaults()
        {
            ProjectionPreset hejduk = ProjectionPresets.Hejduk;
            Assert.Equal(180.0, hejduk.ThetaX, 8);
            Assert.Equal(90.0, hejduk.ThetaY, 8);
            Assert.Equal(0.0, hejduk.ThetaZ, 8);
            Assert.Equal(1.0, hejduk.Kx, 8);
            Assert.Equal(1.0, hejduk.Ky, 8);
            Assert.Equal(1.0, hejduk.Kz, 8);

            ProjectionPreset military = ProjectionPresets.Military;
            Assert.Equal(150.0, military.ThetaX, 8);
            Assert.Equal(60.0, military.ThetaY, 8);
            Assert.Equal(0.0, military.ThetaZ, 8);
            Assert.Equal(1.0, military.Kx, 8);
            Assert.Equal(1.0, military.Ky, 8);
            Assert.Equal(1.0, military.Kz, 8);
        }

        [Fact]
        public void DisplayName_MatchesNamedProjectionParameters()
        {
            ProjectionPreset cavalierLike = new ProjectionPreset
            {
                Name = "Custom",
                ThetaX = 450.0,
                ThetaY = 45.0,
                ThetaZ = 360.0,
                Kx = 1.0,
                Ky = 1.0,
                Kz = 1.0,
            };

            Assert.Equal("Cavalier", ProjectionPresets.DisplayNameFor(cavalierLike));
        }

        [Fact]
        public void DisplayName_UnmatchedCustomProjection_UsesGenericFallback()
        {
            ProjectionPreset custom = new ProjectionPreset
            {
                Name = "Custom",
                ThetaX = 91.0,
                ThetaY = 45.0,
                ThetaZ = 0.0,
                Kx = 1.0,
                Ky = 1.0,
                Kz = 1.0,
            };

            Assert.Equal("Parallel Projection", ProjectionPresets.DisplayNameFor(custom));
        }

        private static double Len(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    }
}
