using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>
    /// Two separately authored anatomy graphs using ONE world-space clipping
    /// equation, not an automatically guessed left/right geometry transform.
    ///
    /// Compatibility is a metadata gate only. It cannot certify anatomical
    /// registration, correspondence, physical dimensions or clinical accuracy.
    /// </summary>
    public sealed class AtlasSynchronizedClipping
    {
        public AtlasClippingSession SharedPlane { get; }
        public string RegionId { get; }

        private AtlasSynchronizedClipping(string region,
            AtlasClippingSession shared)
        {
            RegionId = region;
            SharedPlane = shared;
        }

        public AtlasClipPlaneEquation LeftEquation => SharedPlane.Equation();
        public AtlasClipPlaneEquation RightEquation => SharedPlane.Equation();

        public static AtlasSynchronizedClipping Create(
            AtlasAnatomyGraph left, AtlasAnatomyGraph right,
            string regionId, AtlasPoint3 center, double rangeUnityUnits)
        {
            var report = Validate(left, right, regionId);
            if (!report.IsValid)
                throw new ArgumentException("Cannot synchronize clipping: " +
                    report.Issues[0].Code, nameof(regionId));
            return new AtlasSynchronizedClipping(regionId,
                new AtlasClippingSession(center, rangeUnityUnits));
        }

        /// <summary>
        /// Require independently valid graphs, the same explicitly named
        /// group region and matching frame, units and scale in both packs.
        /// Not a geometric alignment algorithm.
        /// </summary>
        public static AtlasContentReport Validate(
            AtlasAnatomyGraph left, AtlasAnatomyGraph right, string regionId)
        {
            if (left == null) throw new ArgumentNullException(nameof(left));
            if (right == null) throw new ArgumentNullException(nameof(right));
            var issues = new List<AtlasContentIssue>();
            var lRegion = left.Find(regionId);
            var rRegion = right.Find(regionId);
            if (string.IsNullOrWhiteSpace(regionId) ||
                lRegion == null || rRegion == null ||
                lRegion.Kind != AtlasAnatomyKind.Group ||
                rRegion.Kind != AtlasAnatomyKind.Group)
                Add(issues, "CLIP_REGION", regionId,
                    "Both variants require the same explicitly identified region group.");

            if (!HasStructureInRegion(left, regionId) ||
                !HasStructureInRegion(right, regionId))
                Add(issues, "CLIP_EMPTY_REGION", regionId,
                    "Both regions must contain at least one selectable structure.");

            // This checks the whole pack, not only mapped structures: clipping
            // also affects LeftOnly/RightOnly and non-selected visible geometry.
            var lc = AtlasMeasurementCalibration.ForGraph(left);
            var rc = AtlasMeasurementCalibration.ForGraph(right);
            if (!lc.IsUsable)
                Add(issues, "CLIP_LEFT_SCALE", regionId, lc.Diagnostic);
            if (!rc.IsUsable)
                Add(issues, "CLIP_RIGHT_SCALE", regionId, rc.Diagnostic);

            if (lc.IsUsable && rc.IsUsable &&
                (lc.DeclaredUnit != rc.DeclaredUnit ||
                 !string.Equals(lc.CoordinateFrame, rc.CoordinateFrame,
                     StringComparison.Ordinal) ||
                 !SameScale(lc.MetersPerUnityUnit, rc.MetersPerUnityUnit)))
                Add(issues, "CLIP_FRAME_MISMATCH", regionId,
                    "Different authored scales, units or world coordinate frames.");

            return new AtlasContentReport(issues);
        }

        private static bool SameScale(double a, double b) =>
            Math.Abs(a - b) <= Math.Max(1e-12, 1e-8 * Math.Max(a, b));

        private static bool HasStructureInRegion(
            AtlasAnatomyGraph graph, string regionId)
        {
            if (string.IsNullOrWhiteSpace(regionId)) return false;
            foreach (var record in graph.Records)
            {
                if (record.Kind != AtlasAnatomyKind.Structure) continue;
                foreach (var ancestor in graph.AncestorsOf(record.Id))
                    if (ancestor.Id == regionId) return true;
            }
            return false;
        }

        private static void Add(List<AtlasContentIssue> issues,
            string code, string id, string message)
        {
            issues.Add(new AtlasContentIssue(AtlasContentSeverity.Error,
                code, id, message));
        }
    }
}
