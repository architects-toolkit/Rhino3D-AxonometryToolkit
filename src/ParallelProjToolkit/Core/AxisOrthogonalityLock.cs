using System;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// Orthogonal axis-lock math for the panel axis editor. Two axes are orthogonal when their
    /// sheet images are exactly 90 degrees apart — the undistorted-plane condition that defines
    /// the cavalier/cabinet family (X perpendicular Z) and the military/Hejduk family
    /// (X perpendicular Y). Three mutually orthogonal axes cannot exist on a 2D sheet, so the
    /// lock is enforced by rigid rotation: when a locked axis is rotated, every other locked
    /// axis rotates by the same delta, which preserves pairwise orthogonality exactly and is
    /// well-defined for any number of locked axes.
    /// </summary>
    public static class AxisOrthogonalityLock
    {
        /// <summary>Returns the smallest signed difference a - b normalized to (-180, 180].</summary>
        public static double SignedDifference(double a, double b)
        {
            double difference = a - b;
            while (difference > 180.0)
                difference -= 360.0;
            while (difference <= -180.0)
                difference += 360.0;
            return difference;
        }

        /// <summary>Returns true when two sheet axis angles are exactly 90 degrees apart.</summary>
        /// <param name="angleA">First axis angle in degrees.</param>
        /// <param name="angleB">Second axis angle in degrees.</param>
        /// <param name="tolerance">Angular tolerance in degrees.</param>
        public static bool IsOrthogonal(double angleA, double angleB, double tolerance = 1e-6)
        {
            double difference = Math.Abs(SignedDifference(angleA, angleB));
            return Math.Abs(difference - 90.0) <= tolerance;
        }

        /// <summary>
        /// Rotates every locked axis except the edited one by the same delta, preserving all
        /// pairwise angular relationships exactly. The caller passes the delta explicitly so
        /// snap quantization of the edited axis propagates losslessly to its partners.
        /// </summary>
        /// <param name="angles">Mutable array of the three axis angles in degrees.</param>
        /// <param name="locked">Which axes participate in the orthogonal lock.</param>
        /// <param name="editedAxis">Axis the user edited; it is not modified.</param>
        /// <param name="delta">Angle delta applied to the edited axis, in degrees.</param>
        public static void PropagateRotation(double[] angles, bool[] locked, int editedAxis, double delta)
        {
            if (angles == null || locked == null || delta == 0.0)
                return;

            for (int i = 0; i < 3 && i < angles.Length && i < locked.Length; i++)
            {
                if (i == editedAxis || !locked[i])
                    continue;
                angles[i] += delta;
            }
        }

        /// <summary>
        /// Snaps an axis angle to the nearest exact 90-degree offset from a reference axis,
        /// preserving whichever side of the reference the axis currently sits on. Used when a
        /// lock checkbox is first enabled so the constraint becomes visible immediately.
        /// </summary>
        /// <param name="referenceAngle">Angle of the reference axis in degrees.</param>
        /// <param name="angleToSnap">Angle of the axis being locked, in degrees.</param>
        public static double SnapToOrthogonal(double referenceAngle, double angleToSnap)
        {
            double difference = SignedDifference(angleToSnap, referenceAngle);
            double target = Math.Abs(difference - 90.0) <= Math.Abs(difference + 90.0) ? 90.0 : -90.0;
            return referenceAngle + target;
        }

        /// <summary>
        /// Marks every axis that participates in at least one exactly orthogonal pair. Used to
        /// auto-enable lock checkboxes when a preset with an undistorted plane is applied.
        /// </summary>
        /// <param name="thetaX">X axis sheet angle in degrees.</param>
        /// <param name="thetaY">Y axis sheet angle in degrees.</param>
        /// <param name="thetaZ">Z axis sheet angle in degrees.</param>
        public static bool[] DetectOrthogonalAxes(double thetaX, double thetaY, double thetaZ)
        {
            bool[] result = { false, false, false };
            if (IsOrthogonal(thetaX, thetaY))
            {
                result[0] = true;
                result[1] = true;
            }

            if (IsOrthogonal(thetaX, thetaZ))
            {
                result[0] = true;
                result[2] = true;
            }

            if (IsOrthogonal(thetaY, thetaZ))
            {
                result[1] = true;
                result[2] = true;
            }

            return result;
        }
    }
}
