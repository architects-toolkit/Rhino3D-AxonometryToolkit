using ParallelProjToolkit.Core;
using Xunit;

namespace ParallelProjToolkit.Tests
{
    public class AxisOrthogonalityLockTests
    {
        [Fact]
        public void SignedDifference_NormalizesBeyondHalfTurn()
        {
            Assert.Equal(-90.0, AxisOrthogonalityLock.SignedDifference(90.0, 180.0), 10);
            Assert.Equal(90.0, AxisOrthogonalityLock.SignedDifference(180.0, 90.0), 10);
            Assert.Equal(10.0, AxisOrthogonalityLock.SignedDifference(370.0, 0.0), 10);
            Assert.Equal(-170.0, AxisOrthogonalityLock.SignedDifference(10.0, 180.0), 10);
        }

        [Fact]
        public void IsOrthogonal_DetectsNinetyDegreesEitherSide()
        {
            Assert.True(AxisOrthogonalityLock.IsOrthogonal(90.0, 0.0));
            Assert.True(AxisOrthogonalityLock.IsOrthogonal(0.0, 90.0));
            Assert.True(AxisOrthogonalityLock.IsOrthogonal(150.0, 60.0));
            Assert.False(AxisOrthogonalityLock.IsOrthogonal(120.0, 0.0));
            Assert.False(AxisOrthogonalityLock.IsOrthogonal(95.0, 0.0));
        }

        [Fact]
        public void PropagateRotation_RotatesLockedPartnersRigidly()
        {
            double[] angles = { 90.0, 45.0, 0.0 };
            bool[] locked = { true, false, true };
            AxisOrthogonalityLock.PropagateRotation(angles, locked, 0, 10.0);
            Assert.Equal(90.0, angles[0], 10); // edited axis untouched by propagation
            Assert.Equal(45.0, angles[1], 10); // unlocked axis unaffected
            Assert.Equal(10.0, angles[2], 10); // locked partner rotates by the same delta
        }

        [Fact]
        public void PropagateRotation_PreservesOrthogonalityExactly()
        {
            double[] angles = { 150.0, 60.0, 0.0 };
            bool[] locked = { true, true, false };
            const double delta = -37.3;
            angles[0] += delta; // the caller moves the edited axis first, then propagates
            AxisOrthogonalityLock.PropagateRotation(angles, locked, 0, delta);
            Assert.True(AxisOrthogonalityLock.IsOrthogonal(angles[0], angles[1]));
        }

        [Fact]
        public void SnapToOrthogonal_PicksNearestNinetyDegreeOffset()
        {
            // 95 degrees from reference 0 is closer to +90 than to -90.
            Assert.Equal(90.0, AxisOrthogonalityLock.SnapToOrthogonal(0.0, 95.0), 10);
            // -95 degrees (265 absolute) is closer to -90.
            Assert.Equal(-90.0, AxisOrthogonalityLock.SnapToOrthogonal(0.0, -95.0), 10);
            // Exactly orthogonal already: unchanged.
            Assert.Equal(150.0, AxisOrthogonalityLock.SnapToOrthogonal(60.0, 150.0), 10);
        }

        [Fact]
        public void SnapToOrthogonal_PreservesSheetOrthogonality()
        {
            double snapped = AxisOrthogonalityLock.SnapToOrthogonal(33.0, 71.4);
            Assert.True(AxisOrthogonalityLock.IsOrthogonal(33.0, snapped));
        }

        [Fact]
        public void DetectOrthogonalAxes_CavalierLocksXAndZ()
        {
            ProjectionPreset cavalier = ProjectionPresets.Cavalier;
            bool[] result = AxisOrthogonalityLock.DetectOrthogonalAxes(cavalier.ThetaX, cavalier.ThetaY, cavalier.ThetaZ);
            Assert.Equal(new[] { true, false, true }, result);
        }

        [Fact]
        public void DetectOrthogonalAxes_MilitaryAndHejdukLockXAndY()
        {
            ProjectionPreset military = ProjectionPresets.Military;
            Assert.Equal(new[] { true, true, false },
                AxisOrthogonalityLock.DetectOrthogonalAxes(military.ThetaX, military.ThetaY, military.ThetaZ));

            // Hejduk has X vertical-down (180) and Z vertical-up (0): antiparallel on the
            // same line, so Y horizontal is orthogonal to both and every axis participates.
            ProjectionPreset hejduk = ProjectionPresets.Hejduk;
            Assert.Equal(new[] { true, true, true },
                AxisOrthogonalityLock.DetectOrthogonalAxes(hejduk.ThetaX, hejduk.ThetaY, hejduk.ThetaZ));
        }

        [Fact]
        public void DetectOrthogonalAxes_AxonometricPresetsLockNothing()
        {
            foreach (ProjectionPreset preset in new[]
            {
                ProjectionPresets.Isometric,
                ProjectionPresets.Dimetric,
                ProjectionPresets.Trimetric,
                ProjectionPresets.Din5,
            })
            {
                Assert.Equal(new[] { false, false, false },
                    AxisOrthogonalityLock.DetectOrthogonalAxes(preset.ThetaX, preset.ThetaY, preset.ThetaZ));
            }
        }
    }
}
