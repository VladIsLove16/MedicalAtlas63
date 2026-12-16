using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>
    /// Proper 3D rotation supplied by an editor, as (w,x,y,z).
    /// Normalization cannot turn a reflection or a scale into a rotation.
    /// No automatic pose estimate, anatomical inference, or deformation.
    /// </summary>
    public sealed class AtlasUnitQuaternion
    {
        public double W { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public AtlasUnitQuaternion(double w, double x, double y, double z)
        {
            if (!Finite(w) || !Finite(x) || !Finite(y) || !Finite(z))
                throw new ArgumentOutOfRangeException(nameof(w));
            var length = Math.Sqrt(w * w + x * x + y * y + z * z);
            if (!Finite(length) || length < 0.99d || length > 1.01d)
                throw new ArgumentOutOfRangeException(nameof(w),
                    "A unit-length rotation (not scale/shear/reflection) is required.");
            W = w / length; X = x / length; Y = y / length; Z = z / length;
        }

        private static bool Finite(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value);

        public AtlasPoint3 Rotate(AtlasPoint3 value)
        {
            // Unit quaternion => proper rigid transform, determinant +1.
            double xx = X * X, yy = Y * Y, zz = Z * Z;
            double xy = X * Y, xz = X * Z, yz = Y * Z;
            double wx = W * X, wy = W * Y, wz = W * Z;
            return new AtlasPoint3(
                (1d - 2d * (yy + zz)) * value.X +
                (2d * (xy - wz)) * value.Y +
                (2d * (xz + wy)) * value.Z,
                (2d * (xy + wz)) * value.X +
                (1d - 2d * (xx + zz)) * value.Y +
                (2d * (yz - wx)) * value.Z,
                (2d * (xz - wy)) * value.X +
                (2d * (yz + wx)) * value.Y +
                (1d - 2d * (xx + yy)) * value.Z);
        }
    }

    /// <summary>Right original world coordinates → left reference world frame.</summary>
    public sealed class AtlasRigidRegistrationTransform
    {
        public AtlasUnitQuaternion Rotation { get; }
        public AtlasPoint3 Translation { get; }

        public AtlasRigidRegistrationTransform(AtlasUnitQuaternion rotation,
            AtlasPoint3 translation)
        {
            Rotation = rotation ?? throw new ArgumentNullException(nameof(rotation));
            Translation = translation;
        }

        public AtlasPoint3 Apply(AtlasPoint3 source)
        {
            var p = Rotation.Rotate(source);
            return new AtlasPoint3(p.X + Translation.X,
                p.Y + Translation.Y, p.Z + Translation.Z);
        }
    }

    /// <summary>
    /// One HUMAN matched landmark: original RIGHT world-space source point,
    /// LEFT world-space reference point. "Independent" points are reserved for
    /// checking, and must not be used by a future registration solver.
    /// </summary>
    public sealed class AtlasRegistrationLandmark
    {
        public string Id { get; }
        public string LeftStructureId { get; }
        public string RightStructureId { get; }
        public AtlasPoint3 Left { get; }
        public AtlasPoint3 Right { get; }
        public bool IndependentHoldout { get; }
        public string AnatomicalJustification { get; }

        public AtlasRegistrationLandmark(string id,
            string leftStructureId, string rightStructureId,
            AtlasPoint3 left, AtlasPoint3 right, bool independentHoldout,
            string anatomicalJustification)
        {
            Id = id ?? "";
            LeftStructureId = leftStructureId ?? "";
            RightStructureId = rightStructureId ?? "";
            Left = left; Right = right;
            IndependentHoldout = independentHoldout;
            AnatomicalJustification = anatomicalJustification ?? "";
        }
    }

    public sealed class AtlasRegistrationAssessment
    {
        public AtlasContentReport Report { get; }
        public int ControlPointCount { get; }
        public int HoldoutPointCount { get; }
        public double ControlRmsMillimeters { get; }
        public double HoldoutRmsMillimeters { get; }
        public double MaximumErrorMillimeters { get; }
        public bool IsAcceptable => Report.IsValid;

        public static AtlasRegistrationAssessment Failure(string code,
            string explanation) =>
            new AtlasRegistrationAssessment(new AtlasContentReport(new[]
            {
                new AtlasContentIssue(AtlasContentSeverity.Error, code,
                    "", explanation)
            }), 0, 0, double.NaN, double.NaN, double.NaN);

        internal AtlasRegistrationAssessment(AtlasContentReport report,
            int controlCount, int holdoutCount, double controlRms,
            double holdoutRms, double maxError)
        {
            Report = report;
            ControlPointCount = controlCount;
            HoldoutPointCount = holdoutCount;
            ControlRmsMillimeters = controlRms;
            HoldoutRmsMillimeters = holdoutRms;
            MaximumErrorMillimeters = maxError;
        }
    }

    /// <summary>
    /// Deterministic validation of an explicitly authored rigid transform.
    /// This does NOT solve for a transform, prove homologous anatomy, certify
    /// accuracy, or alter any meshes. Checks are technical gates only.
    /// </summary>
    public static class AtlasLandmarkRegistration
    {
        public const int MaximumLandmarks = 128;

        public static AtlasRegistrationAssessment Assess(
            AtlasAnatomyGraph left, AtlasAnatomyGraph right,
            AtlasVariationComparison mapping, string regionId,
            AtlasRigidRegistrationTransform transform,
            IEnumerable<AtlasRegistrationLandmark> landmarks,
            double authorToleranceMillimeters)
        {
            if (left == null) throw new ArgumentNullException(nameof(left));
            if (right == null) throw new ArgumentNullException(nameof(right));
            if (mapping == null) throw new ArgumentNullException(nameof(mapping));
            if (transform == null) throw new ArgumentNullException(nameof(transform));

            var issues = new List<AtlasContentIssue>();
            var frame = AtlasSynchronizedClipping.Validate(left, right, regionId);
            foreach (var issue in frame.Issues)
                if (issue.Severity == AtlasContentSeverity.Error)
                    issues.Add(issue);
            if (!string.Equals(mapping.RegionId, regionId, StringComparison.Ordinal))
                Error(issues, "REG_MAPPING", regionId,
                    "Registration and variation mapping must use the same region.");
            if (!Finite(authorToleranceMillimeters) ||
                authorToleranceMillimeters <= 0 ||
                authorToleranceMillimeters > 50d)
                Error(issues, "REG_TOLERANCE", "",
                    "Author-declared tolerance must be >0 and <=50 mm, not a medical limit.");

            var pairs = landmarks == null ? null :
                new List<AtlasRegistrationLandmark>(landmarks);
            if (pairs == null || pairs.Count < 4 ||
                pairs.Count > MaximumLandmarks)
            {
                Error(issues, "REG_COUNT", "",
                    "At least 3 control and 1 independent holdout point required (max 128).");
                return new AtlasRegistrationAssessment(
                    new AtlasContentReport(issues), 0, 0,
                    double.NaN, double.NaN, double.NaN);
            }

            var calibration = AtlasMeasurementCalibration.ForGraph(left);
            double scale = calibration.IsUsable ?
                calibration.MetersPerUnityUnit * 1000d : double.NaN;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var controls = new List<AtlasRegistrationLandmark>();
            var holdouts = new List<AtlasRegistrationLandmark>();
            double controlSum = 0d, holdoutSum = 0d, largest = 0d;
            foreach (var item in pairs)
            {
                if (item == null)
                {
                    Error(issues, "REG_NULL", "", "Landmark must not be null.");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id))
                    Error(issues, "REG_ID", item.Id,
                        "Landmark needs a unique stable identifier.");
                var map = mapping.ForRight(item.RightStructureId);
                if (map == null ||
                    !string.Equals(map.LeftId, item.LeftStructureId,
                        StringComparison.Ordinal) ||
                    map.Kind == AtlasVariationKind.LeftOnly ||
                    map.Kind == AtlasVariationKind.RightOnly)
                    Error(issues, "REG_PAIR", item.Id,
                        "Landmark structure pair must exist in the explicit variation mapping.");
                if (string.IsNullOrWhiteSpace(item.AnatomicalJustification))
                    Error(issues, "REG_NOTE", item.Id,
                        "Each landmark must explain the human-chosen correspondence.");
                double error;
                try
                {
                    var transformed = transform.Apply(item.Right);
                    double dx = transformed.X - item.Left.X;
                    double dy = transformed.Y - item.Left.Y;
                    double dz = transformed.Z - item.Left.Z;
                    error = Math.Sqrt(dx * dx + dy * dy + dz * dz) * scale;
                    if (!Finite(error))
                        throw new ArithmeticException("Nonfinite error.");
                }
                catch (Exception ex) when (ex is ArithmeticException ||
                                          ex is ArgumentOutOfRangeException)
                {
                    Error(issues, "REG_OVERFLOW", item.Id,
                        "Landmark transform exceeded the numeric range.");
                    continue;
                }
                if (item.IndependentHoldout)
                {
                    holdouts.Add(item);
                    holdoutSum += error * error;
                }
                else
                {
                    controls.Add(item);
                    controlSum += error * error;
                }
                largest = Math.Max(largest, error);
            }

            if (controls.Count < 3 || holdouts.Count < 1)
                Error(issues, "REG_SPLIT", "",
                    "Use at least three controls and one independent holdout.");
            if (controls.Count >= 3 &&
                !HasNonCollinearControlPoints(controls))
                Error(issues, "REG_DEGENERATE", "",
                    "Control landmarks are coincident or collinear.");
            double controlRms = controls.Count > 0 ?
                Math.Sqrt(controlSum / controls.Count) : double.NaN;
            double holdoutRms = holdouts.Count > 0 ?
                Math.Sqrt(holdoutSum / holdouts.Count) : double.NaN;
            if (Finite(authorToleranceMillimeters) &&
                authorToleranceMillimeters > 0)
            {
                if (Finite(controlRms) && controlRms > authorToleranceMillimeters)
                    Error(issues, "REG_CONTROL_ERROR", "",
                        "Control RMS exceeds declared tolerance; do not author scene.");
                if (Finite(holdoutRms) && holdoutRms > authorToleranceMillimeters)
                    Error(issues, "REG_HOLDOUT_ERROR", "",
                        "Independent holdout RMS exceeds declared tolerance.");
                if (largest > authorToleranceMillimeters)
                    Error(issues, "REG_MAX_ERROR", "",
                        "A landmark residual exceeds declared tolerance.");
            }

            return new AtlasRegistrationAssessment(
                new AtlasContentReport(issues), controls.Count,
                holdouts.Count, controlRms, holdoutRms, largest);
        }

        private static bool HasNonCollinearControlPoints(
            IReadOnlyList<AtlasRegistrationLandmark> controls)
        {
            // Require a triangle with sufficient area in BOTH coordinate sets.
            return NonCollinear(controls, true) &&
                NonCollinear(controls, false);
        }

        private static bool NonCollinear(
            IReadOnlyList<AtlasRegistrationLandmark> controls, bool source)
        {
            var a = source ? controls[0].Right : controls[0].Left;
            for (int i = 1; i < controls.Count; i++)
            for (int j = i + 1; j < controls.Count; j++)
            {
                var b = source ? controls[i].Right : controls[i].Left;
                var c = source ? controls[j].Right : controls[j].Left;
                double x1 = b.X - a.X, y1 = b.Y - a.Y, z1 = b.Z - a.Z;
                double x2 = c.X - a.X, y2 = c.Y - a.Y, z2 = c.Z - a.Z;
                double d1 = x1*x1+y1*y1+z1*z1;
                double d2 = x2*x2+y2*y2+z2*z2;
                double cx = y1*z2-z1*y2;
                double cy = z1*x2-x1*z2;
                double cz = x1*y2-y1*x2;
                double area2 = cx*cx+cy*cy+cz*cz;
                if (d1 > 1e-12 && d2 > 1e-12 &&
                    area2 > 1e-8 * d1 * d2)
                    return true;
            }
            return false;
        }

        private static bool Finite(double v) =>
            !double.IsNaN(v) && !double.IsInfinity(v);

        private static void Error(List<AtlasContentIssue> target,
            string code, string id, string message) =>
            target.Add(new AtlasContentIssue(
                AtlasContentSeverity.Error, code, id, message));
    }
}
