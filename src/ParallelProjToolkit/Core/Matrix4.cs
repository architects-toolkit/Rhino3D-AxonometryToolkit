using System;

namespace ParallelProjToolkit.Core
{
    /// <summary>
    /// Row-major 4x4 affine matrix in plain managed code, independent of
    /// RhinoCommon so the projection math is unit-testable without Rhino.
    /// Mirrors the ON_Xform/Rhino.Geometry.Transform row-major layout (Mxy).
    /// </summary>
    public struct Matrix4
    {
        public double M00, M01, M02, M03;
        public double M10, M11, M12, M13;
        public double M20, M21, M22, M23;
        public double M30, M31, M32, M33;

        public static Matrix4 Identity
        {
            get
            {
                Matrix4 m = new Matrix4();
                m.M00 = m.M11 = m.M22 = m.M33 = 1.0;
                return m;
            }
        }

        public double this[int row, int col]
        {
            get
            {
                switch (row * 4 + col)
                {
                    case 0: return M00; case 1: return M01; case 2: return M02; case 3: return M03;
                    case 4: return M10; case 5: return M11; case 6: return M12; case 7: return M13;
                    case 8: return M20; case 9: return M21; case 10: return M22; case 11: return M23;
                    case 12: return M30; case 13: return M31; case 14: return M32; case 15: return M33;
                    default: throw new IndexOutOfRangeException();
                }
            }
            set
            {
                switch (row * 4 + col)
                {
                    case 0: M00 = value; break; case 1: M01 = value; break; case 2: M02 = value; break; case 3: M03 = value; break;
                    case 4: M10 = value; break; case 5: M11 = value; break; case 6: M12 = value; break; case 7: M13 = value; break;
                    case 8: M20 = value; break; case 9: M21 = value; break; case 10: M22 = value; break; case 11: M23 = value; break;
                    case 12: M30 = value; break; case 13: M31 = value; break; case 14: M32 = value; break; case 15: M33 = value; break;
                    default: throw new IndexOutOfRangeException();
                }
            }
        }

        public static Matrix4 operator *(Matrix4 a, Matrix4 b)
        {
            Matrix4 r = new Matrix4();
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    double s = 0.0;
                    for (int k = 0; k < 4; k++)
                        s += a[i, k] * b[k, j];
                    r[i, j] = s;
                }
            return r;
        }

        /// <summary>Transforms a point (w=1) and returns the transformed xyz.</summary>
        public void TransformPoint(double x, double y, double z, out double ox, out double oy, out double oz)
        {
            ox = M00 * x + M01 * y + M02 * z + M03;
            oy = M10 * x + M11 * y + M12 * z + M13;
            oz = M20 * x + M21 * y + M22 * z + M23;
        }
    }
}
