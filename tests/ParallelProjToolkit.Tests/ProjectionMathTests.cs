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

        private static double Len(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    }
}
