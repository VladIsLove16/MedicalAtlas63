using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>
    /// Manually supplied rigid world-space pose: right-world to left-world.
    /// No scale or deformation is inferred. Quaternion must already be a
    /// normalized proper rotation, so reflections cannot be represented.
    /// </summary>
    public sealed class AtlasRigidRegistrationPose
    {
        public double Qx { get; }
        public double Qy { get; }
        public double Qz { get; }
        public double Qw { get; }
        public AtlasPoint3 Translation { get; }

        public AtlasRigidRegistrationPose(double qx, double qy, double qz,
            double qw, AtlasPoint3 translation)
        {
            if (!AtlasPoint3.Finite(qx) || !AtlasPoint3.Finite(qy) ||
                !AtlasPoint3.Finite(qz) || !AtlasPoint3.Finite(qw))
                throw new ArgumentOutOfRangeException(nameof(qw));
            double magnitudeSquared = qx * qx + qy * qy + qz * qz + qw * qw;
            if (!AtlasPoint3.Finite(magnitudeSquared) ||
                Math.Abs(magnitudeSquared - 1d) > 1e-5d)
                throw new ArgumentException(
                    "Rigid-registration quaternion must be normalized (no scale).");
            Qx = qx; Qy = qy; Qz = qz; Qw = qw;
            Translation = translation;
        }

        public AtlasPoint3 Transform(AtlasPoint3 right)
        {
            // Stable and standard unit-quaternion rotation:
            // v' = v + 2*w*(q_vector x v) + 2*(q_vector x (q_vector x v)).
            double cx = Qy * right.Z - Qz * right.Y;
            double cy = Qz * right.X - Qx * right.Z;
            double cz = Qx * right.Y - Qy * right.X;
            double dx = Qy * cz - Qz * cy;
            double dy = Qz * cx - Qx * cz;
            double dz = Qx * cy - Qy * cx;
            return new AtlasPoint3(
                right.X + 2d * (Qw * cx + dx) + Translation.X,
                right.Y + 2d * (Qw * cy + dy) + Translation.Y,
                right.Z + 2d * (Qw * cz + dz) + Translation.Z);
        }
    }

    /// <summary>
    /// Explicit human-identified corresponding anatomical landmarks.
    /// Multiple landmarks MAY belong to the same mapped structure, but labels
    /// must be unique. World coordinates are determined by the author.
    /// </summary>
    public sealed class AtlasRegistrationLandmark
    {
        public string Label { get; }
        public string LeftStructureId { get; }
        public string RightStructureId { get; }
        public AtlasPoint3 LeftWorld { get; }
        public AtlasPoint3 RightWorld { get; }

        public AtlasRegistrationLandmark(string label, string leftId,
            string rightId, AtlasPoint3 leftWorld, AtlasPoint3 rightWorld)
        {
            Label = label ?? "";
            LeftStructureId = leftId ?? "";
            RightStructureId = rightId ?? "";
            LeftWorld = leftWorld;
            RightWorld = rightWorld;
        }
    }

    public sealed class AtlasRegistrationResidual
    {
        public string Label { get; }
        public double Millimeters { get; }
        public AtlasRegistrationResidual(string label, double millimeters)
        {
            Label = label;
            Millimeters = millimeters;
        }
    }

    /// <summary>
    /// Technical residual assessment for a MANUALLY entered pose. It never
    /// solves for a transform, adjusts the model, establishes clinical
    /// equivalence or sets an Approved content review status.
    /// </summary>
    public sealed class AtlasRegistrationAudit
    {
        private readonly IReadOnlyList<AtlasRegistrationResidual> residuals;
        public IReadOnlyList<AtlasRegistrationResidual> Residuals => residuals;
        public double RootMeanSquareMillimeters { get; }
        public double MaximumMillimeters { get; }
        public double ToleranceMillimeters { get; }
        public bool WithinDeclaredTolerance { get; }
        public int Count => residuals.Count;

        private AtlasRegistrationAudit(
            IReadOnlyList<AtlasRegistrationResidual> rows,
            double rms, double max, double tolerance)
        {
            residuals = rows;
            RootMeanSquareMillimeters = rms;
            MaximumMillimeters = max;
            ToleranceMillimeters = tolerance;
            WithinDeclaredTolerance = max <= tolerance;
        }

        public static AtlasRegistrationAudit Evaluate(
            AtlasAnatomyGraph left, AtlasAnatomyGraph right,
            AtlasVariationComparison mapping, AtlasRigidRegistrationPose pose,
            IEnumerable<AtlasRegistrationLandmark> landmarks,
            double toleranceMillimeters)
        {
            if (left == null) throw new ArgumentNullException(nameof(left));
            if (right == null) throw new ArgumentNullException(nameof(right));
            if (mapping == null) throw new ArgumentNullException(nameof(mapping));
            if (pose == null) throw new ArgumentNullException(nameof(pose));
            if (!AtlasPoint3.Finite(toleranceMillimeters) ||
                toleranceMillimeters <= 0d || toleranceMillimeters > 1000d)
                throw new ArgumentOutOfRangeException(nameof(toleranceMillimeters));
            if (landmarks == null) throw new ArgumentNullException(nameof(landmarks));

            var leftCalibration = AtlasMeasurementCalibration.ForGraph(left);
            var rightCalibration = AtlasMeasurementCalibration.ForGraph(right);
            if (!leftCalibration.IsUsable || !rightCalibration.IsUsable ||
                leftCalibration.DeclaredUnit != rightCalibration.DeclaredUnit ||
                !string.Equals(leftCalibration.CoordinateFrame,
                    rightCalibration.CoordinateFrame, StringComparison.Ordinal) ||
                Math.Abs(leftCalibration.MetersPerUnityUnit -
                    rightCalibration.MetersPerUnityUnit) >
                    Math.Max(1e-12d, 1e-8d * leftCalibration.MetersPerUnityUnit))
                throw new ArgumentException(
                    "Two study packs must declare compatible units and world frames.");

            var pairs = new List<AtlasRegistrationLandmark>(landmarks);
            if (pairs.Count < 3 || pairs.Count > 128)
                throw new ArgumentException(
                    "Registration audit needs 3..128 explicit landmarks.",
                    nameof(landmarks));
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var landmark in pairs)
            {
                if (landmark == null || string.IsNullOrWhiteSpace(landmark.Label) ||
                    landmark.Label.Length > 120 || !names.Add(landmark.Label))
                    throw new ArgumentException(
                        "Landmark labels must be unique and nonempty.",
                        nameof(landmarks));
                var match = mapping.ForLeft(landmark.LeftStructureId);
                if (left.Find(landmark.LeftStructureId)?.Kind !=
                        AtlasAnatomyKind.Structure ||
                    right.Find(landmark.RightStructureId)?.Kind !=
                        AtlasAnatomyKind.Structure ||
                    match == null || match.RightId != landmark.RightStructureId ||
                    match.Kind == AtlasVariationKind.LeftOnly ||
                    match.Kind == AtlasVariationKind.RightOnly)
                    throw new ArgumentException(
                        "Each landmark must belong to an explicit two-sided " +
                        "anatomical correspondence.", nameof(landmarks));
            }

            // Reject collinear points because they cannot anchor a full
            // orientation. This is a geometric degeneracy check, not an
            // estimate of accuracy or correspondence.
            if (!HasNonCollinearTriple(pairs, true) ||
                !HasNonCollinearTriple(pairs, false))
                throw new ArgumentException(
                    "Each variant needs three spatially non-collinear landmarks.",
                    nameof(landmarks));

            var results = new List<AtlasRegistrationResidual>();
            double meanSquared = 0d;
            double maximum = 0d;
            foreach (var landmark in pairs)
            {
                var transformed = pose.Transform(landmark.RightWorld);
                double mm = StableDistance(landmark.LeftWorld,
                    transformed) * leftCalibration.MetersPerUnityUnit * 1000d;
                if (!AtlasPoint3.Finite(mm))
                    throw new ArgumentOutOfRangeException(nameof(landmarks),
                        "Registration residual overflow.");
                meanSquared += (mm * mm) / pairs.Count;
                if (!AtlasPoint3.Finite(meanSquared))
                    throw new ArgumentOutOfRangeException(nameof(landmarks));
                maximum = Math.Max(maximum, mm);
                results.Add(new AtlasRegistrationResidual(landmark.Label, mm));
            }
            return new AtlasRegistrationAudit(results.AsReadOnly(),
                Math.Sqrt(meanSquared), maximum, toleranceMillimeters);
        }

        private static bool HasNonCollinearTriple(
            List<AtlasRegistrationLandmark> points, bool left)
        {
            for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
            for (int k = j + 1; k < points.Count; k++)
            {
                var a = left ? points[i].LeftWorld : points[i].RightWorld;
                var b = left ? points[j].LeftWorld : points[j].RightWorld;
                var c = left ? points[k].LeftWorld : points[k].RightWorld;
                double ax = b.X - a.X, ay = b.Y - a.Y, az = b.Z - a.Z;
                double bx = c.X - a.X, by = c.Y - a.Y, bz = c.Z - a.Z;
                double aa = ax * ax + ay * ay + az * az;
                double bb = bx * bx + by * by + bz * bz;
                if (!AtlasPoint3.Finite(aa) || !AtlasPoint3.Finite(bb) ||
                    aa == 0d || bb == 0d) continue;
                double cx = ay * bz - az * by;
                double cy = az * bx - ax * bz;
                double cz = ax * by - ay * bx;
                double cross2 = cx * cx + cy * cy + cz * cz;
                if (AtlasPoint3.Finite(cross2) &&
                    cross2 > 1e-10d * aa * bb) return true;
            }
            return false;
        }

        private static double StableDistance(AtlasPoint3 a, AtlasPoint3 b)
        {
            double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
            double maximum = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
            return maximum == 0d ? 0d :
                maximum * Math.Sqrt((x / maximum) * (x / maximum) +
                                    (y / maximum) * (y / maximum) +
                                    (z / maximum) * (z / maximum));
        }
    }
}
