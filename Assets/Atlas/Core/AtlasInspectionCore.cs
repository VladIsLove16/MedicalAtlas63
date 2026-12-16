using System;
using System.Collections.Generic;
using System.Globalization;

namespace Atlas.Core
{
    /// <summary>
    /// A finite 3D location in a common Unity world coordinate frame.
    /// The physical scale comes exclusively from authored content metadata.
    /// </summary>
    public readonly struct AtlasPoint3
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public AtlasPoint3(double x, double y, double z)
        {
            if (!Finite(x) || !Finite(y) || !Finite(z))
                throw new ArgumentOutOfRangeException(nameof(x),
                    "Measurement coordinates must be finite.");
            X = x;
            Y = y;
            Z = z;
        }

        internal static bool Finite(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value);
    }

    /// <summary>
    /// Shared scale check for a single Content Pack. A common frame and
    /// meters-per-Unity-unit are PRECONDITIONS, not proof of actual model
    /// registration or medical accuracy. This gate intentionally fails closed.
    /// </summary>
    public sealed class AtlasMeasurementCalibration
    {
        public bool IsUsable { get; }
        public double MetersPerUnityUnit { get; }
        public string CoordinateFrame { get; }
        public AtlasSpatialUnit DeclaredUnit { get; }
        public string Diagnostic { get; }

        private AtlasMeasurementCalibration(bool usable, double scale,
            string frame, AtlasSpatialUnit unit, string diagnostic)
        {
            IsUsable = usable;
            MetersPerUnityUnit = scale;
            CoordinateFrame = frame ?? string.Empty;
            DeclaredUnit = unit;
            Diagnostic = diagnostic;
        }

        public static AtlasMeasurementCalibration ForGraph(AtlasAnatomyGraph graph)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            AtlasGeometryMetadata first = null;
            int structures = 0;
            foreach (var record in graph.Records)
            {
                if (record.Kind != AtlasAnatomyKind.Structure) continue;
                structures++;
                var current = record.Geometry;
                if (current == null || current.Unit == AtlasSpatialUnit.Unknown ||
                    string.IsNullOrWhiteSpace(current.CoordinateFrame) ||
                    !AtlasPoint3.Finite(current.MetersPerUnityUnit) ||
                    current.MetersPerUnityUnit <= 0)
                    return Invalid("Missing/invalid physical scale or coordinate frame.");
                if (first == null) first = current;
                else if (current.Unit != first.Unit ||
                    !string.Equals(current.CoordinateFrame, first.CoordinateFrame,
                        StringComparison.Ordinal) ||
                    Math.Abs(current.MetersPerUnityUnit - first.MetersPerUnityUnit) >
                    Math.Max(1e-12, 1e-8 * first.MetersPerUnityUnit))
                    return Invalid("Structures use incompatible authored coordinate metadata.");
            }
            if (structures == 0) return Invalid("No measurable structures.");
            return new AtlasMeasurementCalibration(true,
                first.MetersPerUnityUnit, first.CoordinateFrame,
                first.Unit, "Author-declared reference scale; not clinically calibrated.");
        }

        private static AtlasMeasurementCalibration Invalid(string reason) =>
            new AtlasMeasurementCalibration(false, 0, "",
                AtlasSpatialUnit.Unknown, reason);
    }

    /// <summary>
    /// The straight-line Euclidean distance between two collider-hit locations.
    /// Not a path length, lumen diameter, or clinical measurement.
    /// </summary>
    public sealed class AtlasDistanceReading
    {
        public string FirstStructureId { get; }
        public string SecondStructureId { get; }
        public AtlasPoint3 First { get; }
        public AtlasPoint3 Second { get; }
        public double DistanceMeters { get; }
        public double DistanceMillimeters => DistanceMeters * 1000d;
        public double DistanceCentimeters => DistanceMeters * 100d;

        internal AtlasDistanceReading(string firstId, AtlasPoint3 first,
            string secondId, AtlasPoint3 second, double metersPerUnit)
        {
            FirstStructureId = firstId;
            SecondStructureId = secondId;
            First = first;
            Second = second;
            double dx = second.X - first.X;
            double dy = second.Y - first.Y;
            double dz = second.Z - first.Z;
            // Scale the largest component first to avoid overflow in dx*dx.
            double maximum = Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dz)));
            double worldDistance = maximum == 0 ? 0 :
                maximum * Math.Sqrt(Math.Pow(dx / maximum, 2) +
                                    Math.Pow(dy / maximum, 2) +
                                    Math.Pow(dz / maximum, 2));
            DistanceMeters = worldDistance * metersPerUnit;
            if (!AtlasPoint3.Finite(DistanceMeters) || DistanceMeters < 0 ||
                !AtlasPoint3.Finite(DistanceMillimeters))
                throw new ArgumentOutOfRangeException(nameof(second),
                    "Computed distance is outside the supported numeric range.");
        }

        public string FormatMillimeters(int decimals = 2)
        {
            if (decimals < 0 || decimals > 6)
                throw new ArgumentOutOfRangeException(nameof(decimals));
            return DistanceMillimeters.ToString("F" + decimals,
                CultureInfo.InvariantCulture) + " mm";
        }
    }

    /// <summary>
    /// Stateful two-click ruler, with authored calibration and structure-ID
    /// validation. A third click starts a fresh measurement, never appends one.
    /// </summary>
    public sealed class AtlasMeasurementSession
    {
        private readonly AtlasAnatomyGraph graph;
        private readonly AtlasMeasurementCalibration calibration;
        private string pendingId;
        private AtlasPoint3 pending;
        private bool hasFirst;

        public bool HasFirstPoint => hasFirst;
        public string FirstStructureId => hasFirst ? pendingId : null;
        public AtlasPoint3 FirstPoint => pending;
        public AtlasDistanceReading LastReading { get; private set; }
        public AtlasMeasurementCalibration Calibration => calibration;

        public AtlasMeasurementSession(AtlasAnatomyGraph graph)
        {
            this.graph = graph ?? throw new ArgumentNullException(nameof(graph));
            calibration = AtlasMeasurementCalibration.ForGraph(graph);
        }

        /// <summary>
        /// Returns true only for the second valid point (completed reading).
        /// Rejected IDs leave the pending point and previous reading unchanged.
        /// </summary>
        public bool AddPoint(string structureId, AtlasPoint3 worldPosition)
        {
            var record = graph.Find(structureId);
            if (!calibration.IsUsable || record == null ||
                record.Kind != AtlasAnatomyKind.Structure) return false;
            if (!hasFirst || LastReading != null)
            {
                pending = worldPosition;
                pendingId = structureId;
                hasFirst = true;
                LastReading = null;
                return false;
            }

            var reading = new AtlasDistanceReading(pendingId, pending,
                structureId, worldPosition, calibration.MetersPerUnityUnit);
            LastReading = reading;
            return true;
        }

        public void Clear()
        {
            hasFirst = false;
            pendingId = null;
            pending = default(AtlasPoint3);
            LastReading = null;
        }
    }

    /// <summary>
    /// Independent, editor-authored hierarchy visibility masks for anatomical
    /// groups. Does not mutate user favorites, Workspace, or source pack data.
    /// </summary>
    public sealed class AtlasInspectionLayers
    {
        private readonly AtlasAnatomyGraph graph;
        private readonly Dictionary<string, bool> groupMask =
            new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly List<AtlasAnatomyRecord> groups =
            new List<AtlasAnatomyRecord>();

        public IReadOnlyList<AtlasAnatomyRecord> Groups => groups.AsReadOnly();

        public AtlasInspectionLayers(AtlasAnatomyGraph graph)
        {
            this.graph = graph ?? throw new ArgumentNullException(nameof(graph));
            foreach (var record in graph.Records)
                if (record.Kind == AtlasAnatomyKind.Group)
                {
                    groups.Add(record);
                    groupMask.Add(record.Id, true);
                }
        }

        public bool IsGroupVisible(string id) =>
            id != null && groupMask.TryGetValue(id, out var shown) && shown;

        public bool SetGroupVisible(string groupId, bool visible)
        {
            if (groupId == null || !groupMask.ContainsKey(groupId)) return false;
            groupMask[groupId] = visible;
            return true;
        }

        public bool IsStructureVisible(string id)
        {
            var structure = graph.Find(id);
            if (structure == null || structure.Kind != AtlasAnatomyKind.Structure)
                return false;
            foreach (var parent in graph.AncestorsOf(id))
                if (parent.Kind == AtlasAnatomyKind.Group &&
                    !groupMask[parent.Id]) return false;
            return true;
        }

        /// <summary>
        /// Reveals one hierarchy branch, including ancestor group masks.
        /// Works for nested groups; does not change catalog/session visibility.
        /// </summary>
        public bool ShowGroupOnly(string groupId)
        {
            var group = graph.Find(groupId);
            if (group == null || group.Kind != AtlasAnatomyKind.Group) return false;
            foreach (var id in new List<string>(groupMask.Keys))
                groupMask[id] = false;
            groupMask[groupId] = true;
            foreach (var parent in graph.AncestorsOf(groupId))
                if (parent.Kind == AtlasAnatomyKind.Group)
                    groupMask[parent.Id] = true;
            // Nested child groups must be enabled to reveal the whole branch.
            foreach (var other in groups)
                foreach (var parent in graph.AncestorsOf(other.Id))
                    if (parent.Id == groupId)
                    {
                        groupMask[other.Id] = true;
                        break;
                    }
            return true;
        }

        public void ShowAll()
        {
            foreach (var id in new List<string>(groupMask.Keys))
                groupMask[id] = true;
        }

        public int CountVisibleStructures()
        {
            int visible = 0;
            foreach (var record in graph.Records)
                if (record.Kind == AtlasAnatomyKind.Structure &&
                    IsStructureVisible(record.Id)) visible++;
            return visible;
        }
    }
}
