using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>
    /// An EXPLICIT editorial classification, not an algorithmic diagnosis.
    /// Two morphologically different meshes cannot be inferred merely from IDs.
    /// </summary>
    public enum AtlasVariationKind
    {
        Corresponding = 0,
        Changed = 1,
        LeftOnly = 2,
        RightOnly = 3
    }

    /// <summary>
    /// Matches one authored structure in each variant, or marks one-sided
    /// presence. Different IDs may refer to a manually confirmed counterpart.
    /// </summary>
    public sealed class AtlasVariationMapping
    {
        public string LeftId { get; }
        public string RightId { get; }
        public AtlasVariationKind Kind { get; }
        public string Note { get; }
        public bool IsDifference => Kind != AtlasVariationKind.Corresponding;

        public AtlasVariationMapping(string leftId, string rightId,
            AtlasVariationKind kind, string note)
        {
            LeftId = leftId ?? string.Empty;
            RightId = rightId ?? string.Empty;
            Kind = kind;
            Note = note ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure .NET comparison plan for two separately validated anatomy graphs.
    /// Validates author-declared mappings. No UnityEngine, rendering, clinical
    /// inference, mesh matching, or silent ID-based guesswork.
    /// </summary>
    public sealed class AtlasVariationComparison
    {
        private readonly Dictionary<string, AtlasVariationMapping> byLeft;
        private readonly Dictionary<string, AtlasVariationMapping> byRight;
        private readonly IReadOnlyList<AtlasVariationMapping> mappings;

        public string RegionId { get; }
        public IReadOnlyList<AtlasVariationMapping> Mappings => mappings;

        private AtlasVariationComparison(string regionId,
            IReadOnlyList<AtlasVariationMapping> entries)
        {
            RegionId = regionId;
            mappings = entries;
            byLeft = new Dictionary<string, AtlasVariationMapping>(StringComparer.Ordinal);
            byRight = new Dictionary<string, AtlasVariationMapping>(StringComparer.Ordinal);
            foreach (var item in entries)
            {
                if (item.LeftId.Length > 0) byLeft.Add(item.LeftId, item);
                if (item.RightId.Length > 0) byRight.Add(item.RightId, item);
            }
        }

        public AtlasVariationMapping ForLeft(string id) =>
            id != null && byLeft.TryGetValue(id, out var item) ? item : null;

        public AtlasVariationMapping ForRight(string id) =>
            id != null && byRight.TryGetValue(id, out var item) ? item : null;

        public IReadOnlyList<AtlasVariationMapping> Differences()
        {
            var result = new List<AtlasVariationMapping>();
            foreach (var item in mappings)
                if (item.IsDifference) result.Add(item);
            return result.AsReadOnly();
        }

        public static AtlasVariationComparison Create(AtlasAnatomyGraph left,
            AtlasAnatomyGraph right, string regionId,
            IEnumerable<AtlasVariationMapping> mappings)
        {
            var copy = mappings == null
                ? new List<AtlasVariationMapping>()
                : new List<AtlasVariationMapping>(mappings);
            var report = Validate(left, right, regionId, copy);
            if (!report.IsValid)
                throw new ArgumentException("Variation mapping invalid: " +
                    report.Issues[0].Code, nameof(mappings));
            return new AtlasVariationComparison(regionId, copy.AsReadOnly());
        }

        public static AtlasContentReport Validate(AtlasAnatomyGraph left,
            AtlasAnatomyGraph right, string regionId,
            IEnumerable<AtlasVariationMapping> mappings)
        {
            if (left == null) throw new ArgumentNullException(nameof(left));
            if (right == null) throw new ArgumentNullException(nameof(right));
            var issues = new List<AtlasContentIssue>();
            var leftRegion = left.Find(regionId);
            var rightRegion = right.Find(regionId);
            if (string.IsNullOrWhiteSpace(regionId) ||
                leftRegion == null || rightRegion == null ||
                leftRegion.Kind != AtlasAnatomyKind.Group ||
                rightRegion.Kind != AtlasAnatomyKind.Group)
                Error(issues, "REGION_MISMATCH", regionId,
                    "Both packs must contain the same declared region group.");

            var seenLeft = new HashSet<string>(StringComparer.Ordinal);
            var seenRight = new HashSet<string>(StringComparer.Ordinal);
            int pairs = 0;
            if (mappings == null)
                Error(issues, "NO_MAPPINGS", "", "Declare explicit structure mappings.");
            else
            {
                foreach (var map in mappings)
                {
                    if (map == null)
                    {
                        Error(issues, "NULL_MAPPING", "", "A mapping is null.");
                        continue;
                    }
                    pairs++;
                    var hasLeft = !string.IsNullOrWhiteSpace(map.LeftId);
                    var hasRight = !string.IsNullOrWhiteSpace(map.RightId);
                    if (!Enum.IsDefined(typeof(AtlasVariationKind), map.Kind))
                        Error(issues, "INVALID_KIND", "", "Unknown variation classification.");
                    if (map.Kind == AtlasVariationKind.LeftOnly)
                    {
                        if (!hasLeft || hasRight)
                            Error(issues, "MAPPING_SHAPE", map.LeftId,
                                "LeftOnly must refer only to a left structure.");
                    }
                    else if (map.Kind == AtlasVariationKind.RightOnly)
                    {
                        if (hasLeft || !hasRight)
                            Error(issues, "MAPPING_SHAPE", map.RightId,
                                "RightOnly must refer only to a right structure.");
                    }
                    else if (!hasLeft || !hasRight)
                        Error(issues, "MAPPING_SHAPE", map.LeftId,
                            "Corresponding/Changed requires both structure IDs.");

                    if (map.Kind == AtlasVariationKind.Changed &&
                        string.IsNullOrWhiteSpace(map.Note))
                        Error(issues, "MISSING_CHANGE_NOTE", map.LeftId,
                            "An explicitly marked change must have an editorial note.");

                    AtlasAnatomyRecord leftRecord = null;
                    AtlasAnatomyRecord rightRecord = null;
                    if (hasLeft)
                    {
                        if (!seenLeft.Add(map.LeftId))
                            Error(issues, "DUPLICATE_LEFT", map.LeftId,
                                "Left structure mapped more than once.");
                        leftRecord = left.Find(map.LeftId);
                        if (!IsInRegion(left, leftRecord, regionId))
                            Error(issues, "UNKNOWN_LEFT", map.LeftId,
                                "Left mapping must refer to a structure in the region.");
                    }
                    if (hasRight)
                    {
                        if (!seenRight.Add(map.RightId))
                            Error(issues, "DUPLICATE_RIGHT", map.RightId,
                                "Right structure mapped more than once.");
                        rightRecord = right.Find(map.RightId);
                        if (!IsInRegion(right, rightRecord, regionId))
                            Error(issues, "UNKNOWN_RIGHT", map.RightId,
                                "Right mapping must refer to a structure in the region.");
                    }
                    // Synchronized 3D views need compatible physical coordinates.
                    // This is a technical check only; it does not certify geometric registration.
                    if (leftRecord != null && rightRecord != null &&
                        leftRecord.Geometry != null && rightRecord.Geometry != null &&
                        (leftRecord.Geometry.Unit != rightRecord.Geometry.Unit ||
                         !string.Equals(leftRecord.Geometry.CoordinateFrame,
                             rightRecord.Geometry.CoordinateFrame,
                             StringComparison.Ordinal) ||
                         Math.Abs(leftRecord.Geometry.MetersPerUnityUnit -
                             rightRecord.Geometry.MetersPerUnityUnit) > 1e-8))
                        Error(issues, "COORDINATE_MISMATCH", map.LeftId,
                            "Mapped structures use different coordinate assumptions.");
                }
            }

            if (pairs == 0)
                Error(issues, "NO_MAPPINGS", "", "Comparison has no mapping entries.");
            foreach (var record in left.Records)
                if (IsInRegion(left, record, regionId) && !seenLeft.Contains(record.Id))
                    Error(issues, "UNMAPPED_LEFT", record.Id,
                        "Explicitly match or mark the left structure as LeftOnly.");
            foreach (var record in right.Records)
                if (IsInRegion(right, record, regionId) && !seenRight.Contains(record.Id))
                    Error(issues, "UNMAPPED_RIGHT", record.Id,
                        "Explicitly match or mark the right structure as RightOnly.");

            return new AtlasContentReport(issues);
        }

        private static bool IsInRegion(AtlasAnatomyGraph graph,
            AtlasAnatomyRecord record, string regionId)
        {
            if (record == null || record.Kind != AtlasAnatomyKind.Structure ||
                string.IsNullOrWhiteSpace(regionId)) return false;
            foreach (var parent in graph.AncestorsOf(record.Id))
                if (parent.Id == regionId) return true;
            return false;
        }

        private static void Error(List<AtlasContentIssue> issues, string code,
            string id, string message)
        {
            issues.Add(new AtlasContentIssue(AtlasContentSeverity.Error,
                code, id, message));
        }
    }
}
