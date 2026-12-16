using System;

namespace Atlas.Core
{
    /// <summary>
    /// Axis-aligned clipping plane in a shared Unity world coordinate system.
    /// This is a geometric visualization aid, never an anatomical diagnosis,
    /// true surgical cut, lumen measurement or mesh segmentation.
    /// </summary>
    public enum AtlasClipAxis { X = 0, Y = 1, Z = 2 }

    /// <summary>
    /// Signed half-space equation: normal·worldPosition + D >= 0 is visible.
    /// The normal is exactly a unit axis, possibly inverted.
    /// </summary>
    public readonly struct AtlasClipPlaneEquation
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double D { get; }

        public AtlasClipPlaneEquation(double x, double y, double z, double d)
        {
            if (!AtlasPoint3.Finite(x) || !AtlasPoint3.Finite(y) ||
                !AtlasPoint3.Finite(z) || !AtlasPoint3.Finite(d))
                throw new ArgumentOutOfRangeException(nameof(d),
                    "The plane equation must be finite.");
            X = x; Y = y; Z = z; D = d;
        }

        public double SignedDistance(AtlasPoint3 sample) =>
            X * sample.X + Y * sample.Y + Z * sample.Z + D;

        public bool Keeps(AtlasPoint3 sample) => SignedDistance(sample) >= 0d;
    }

    /// <summary>
    /// Deterministic two-dimensional plane control (axis, normalized offset)
    /// on a fixed world-space bounding-volume center. No mesh/Unity dependency.
    ///
    /// OffsetNormalized is [-1, 1]; RangeUnityUnits is a scene-bounds-derived
    /// control scale, NOT a medically calibrated distance.
    /// </summary>
    public sealed class AtlasClippingSession
    {
        private readonly AtlasPoint3 center;
        private readonly double range;
        private AtlasClipAxis axis = AtlasClipAxis.Y;
        private double offset;
        private bool inverted;

        public AtlasClipAxis Axis => axis;
        public AtlasPoint3 Center => center;
        public double RangeUnityUnits => range;
        public double OffsetNormalized => offset;
        public bool Inverted => inverted;
        public bool Enabled { get; private set; }
        public double OffsetUnityUnits => offset * range;

        public AtlasClippingSession(AtlasPoint3 center, double rangeUnityUnits)
        {
            if (!AtlasPoint3.Finite(rangeUnityUnits) ||
                rangeUnityUnits <= 0d || rangeUnityUnits > 1e9d)
                throw new ArgumentOutOfRangeException(nameof(rangeUnityUnits),
                    "Scene clipping range must be finite, positive and bounded.");
            this.center = center;
            range = rangeUnityUnits;
        }

        public void SetEnabled(bool value) { Enabled = value; }

        public void SetAxis(AtlasClipAxis next)
        {
            if (!Enum.IsDefined(typeof(AtlasClipAxis), next))
                throw new ArgumentOutOfRangeException(nameof(next));
            axis = next;
        }

        public void SetOffsetNormalized(double normalized)
        {
            if (!AtlasPoint3.Finite(normalized) || normalized < -1d ||
                normalized > 1d)
                throw new ArgumentOutOfRangeException(nameof(normalized));
            offset = normalized;
        }

        public void Flip() { inverted = !inverted; }

        public void Reset()
        {
            axis = AtlasClipAxis.Y;
            offset = 0d;
            inverted = false;
            Enabled = false;
        }

        public AtlasClipPlaneEquation Equation()
        {
            double sign = inverted ? -1d : 1d;
            double nX = axis == AtlasClipAxis.X ? sign : 0d;
            double nY = axis == AtlasClipAxis.Y ? sign : 0d;
            double nZ = axis == AtlasClipAxis.Z ? sign : 0d;
            double centerValue = axis == AtlasClipAxis.X ? center.X :
                axis == AtlasClipAxis.Y ? center.Y : center.Z;
            // Keep the plane location unchanged when flipping its normal.
            double d = -sign * (centerValue + OffsetUnityUnits);
            return new AtlasClipPlaneEquation(nX, nY, nZ, d);
        }

        public AtlasPoint3 PlaneCenter()
        {
            double value = OffsetUnityUnits;
            return new AtlasPoint3(
                center.X + (axis == AtlasClipAxis.X ? value : 0d),
                center.Y + (axis == AtlasClipAxis.Y ? value : 0d),
                center.Z + (axis == AtlasClipAxis.Z ? value : 0d));
        }

        public bool Keeps(AtlasPoint3 worldPosition) =>
            !Enabled || Equation().Keeps(worldPosition);
    }
}
