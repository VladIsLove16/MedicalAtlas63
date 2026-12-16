using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>
    /// Validates parent hierarchy, directed relations and content provenance before
    /// the Unity scene is authored. This class has NO UnityEngine dependency.
    /// </summary>
    public sealed class AtlasAnatomyGraph
    {
        private readonly Dictionary<string, AtlasAnatomyRecord> byId;
        private readonly IReadOnlyList<AtlasAnatomyRecord> records;
        public IReadOnlyList<AtlasAnatomyRecord> Records => records;

        private AtlasAnatomyGraph(IReadOnlyList<AtlasAnatomyRecord> records)
        {
            this.records = records;
            byId = new Dictionary<string, AtlasAnatomyRecord>(StringComparer.Ordinal);
            foreach (var record in records) byId.Add(record.Id, record);
        }

        public AtlasAnatomyRecord Find(string id) =>
            !string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var item) ? item : null;

        public IReadOnlyList<AtlasAnatomyRecord> ChildrenOf(string parentId)
        {
            var result = new List<AtlasAnatomyRecord>();
            var desired = parentId ?? string.Empty;
            foreach (var record in records)
                if (string.Equals(record.ParentId, desired, StringComparison.Ordinal))
                    result.Add(record);
            return result.AsReadOnly();
        }

        /// <summary>Root-to-parent path, excluding the record itself.</summary>
        public IReadOnlyList<AtlasAnatomyRecord> AncestorsOf(string id)
        {
            var item = Find(id);
            var result = new List<AtlasAnatomyRecord>();
            if (item == null) return result.AsReadOnly();
            while (!string.IsNullOrEmpty(item.ParentId))
            {
                item = byId[item.ParentId];
                result.Add(item);
            }
            result.Reverse();
            return result.AsReadOnly();
        }

        public IReadOnlyList<AtlasAnatomyRecord> RelatedTo(string id,
            AtlasRelationType? type = null)
        {
            var item = Find(id);
            var result = new List<AtlasAnatomyRecord>();
            if (item == null) return result.AsReadOnly();
            foreach (var relation in item.Relations)
                if (!type.HasValue || type.Value == relation.Type)
                    result.Add(byId[relation.TargetId]);
            return result.AsReadOnly();
        }

        public AtlasCatalog ToCatalog()
        {
            var entries = new List<AtlasCatalogEntry>();
            foreach (var item in records)
            {
                if (item.Kind != AtlasAnatomyKind.Structure) continue;
                var group = "Без группы";
                var parents = AncestorsOf(item.Id);
                foreach (var parent in parents)
                    if (parent.Kind == AtlasAnatomyKind.Group) group = parent.Name;
                entries.Add(new AtlasCatalogEntry(item.Id, item.Name, item.Description,
                    group, item.Keywords));
            }
            return new AtlasCatalog(entries);
        }

        public static AtlasAnatomyGraph Create(IEnumerable<AtlasAnatomyRecord> source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var copy = new List<AtlasAnatomyRecord>(source);
            var report = Validate(copy);
            if (!report.IsValid)
                throw new ArgumentException("Anatomy graph is invalid: " +
                    report.Issues[0], nameof(source));
            return new AtlasAnatomyGraph(copy.AsReadOnly());
        }

        public static AtlasContentReport Validate(IEnumerable<AtlasAnatomyRecord> source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var items = new List<AtlasAnatomyRecord>(source);
            var issues = new List<AtlasContentIssue>();
            var map = new Dictionary<string, AtlasAnatomyRecord>(StringComparer.Ordinal);
            var selectable = 0;

            foreach (var item in items)
            {
                if (item == null)
                {
                    Add(issues, "NULL_RECORD", "", "Catalog contains a null record.");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(item.Id))
                {
                    Add(issues, "MISSING_ID", "", "Record has no stable ID.");
                    continue;
                }
                if (map.ContainsKey(item.Id))
                {
                    Add(issues, "DUPLICATE_ID", item.Id, "Duplicate stable structure ID.");
                    continue;
                }
                map.Add(item.Id, item);
                if (item.Kind == AtlasAnatomyKind.Structure) selectable++;
                if (string.IsNullOrWhiteSpace(item.Name))
                    Add(issues, "MISSING_NAME", item.Id, "A display name is required.");

                if (item.Kind == AtlasAnatomyKind.Structure)
                {
                    if (item.Geometry == null || item.Geometry.Unit == AtlasSpatialUnit.Unknown ||
                        double.IsNaN(item.Geometry.MetersPerUnityUnit) ||
                        double.IsInfinity(item.Geometry.MetersPerUnityUnit) ||
                        item.Geometry.MetersPerUnityUnit <= 0)
                        Add(issues, "GEOMETRY_UNITS", item.Id,
                            "Explicit physical unit and positive meters-per-Unity-unit are required.");

                    if (item.Source == null ||
                        string.IsNullOrWhiteSpace(item.Source.Title))
                        Warn(issues, "SOURCE_MISSING", item.Id, "Model source is not recorded.");
                    if (item.Review == AtlasContentReview.Approved)
                    {
                        if (item.Source == null ||
                            string.IsNullOrWhiteSpace(item.Source.Title) ||
                            string.IsNullOrWhiteSpace(item.Source.Citation) ||
                            string.IsNullOrWhiteSpace(item.Source.License))
                            Add(issues, "APPROVAL_PROVENANCE", item.Id,
                                "Approved content must have source, citation and license.");
                        if (string.IsNullOrWhiteSpace(item.Reviewer) ||
                            string.IsNullOrWhiteSpace(item.ReviewDate))
                            Add(issues, "APPROVAL_REVIEW", item.Id,
                                "Approved content must identify reviewer and review date.");
                    }
                }
            }
            if (selectable == 0)
                Add(issues, "NO_STRUCTURES", "", "Catalog must contain a selectable structure.");

            foreach (var item in items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Id) ||
                    !map.TryGetValue(item.Id, out var canonical) ||
                    !ReferenceEquals(canonical, item)) continue;

                if (!string.IsNullOrEmpty(item.ParentId))
                {
                    if (item.ParentId == item.Id)
                        Add(issues, "PARENT_CYCLE", item.Id, "A record cannot parent itself.");
                    else if (!map.ContainsKey(item.ParentId))
                        Add(issues, "UNKNOWN_PARENT", item.Id, "Parent ID not found: " + item.ParentId);
                }

                var linkKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var relation in item.Relations)
                {
                    if (relation == null)
                    {
                        Add(issues, "NULL_RELATION", item.Id, "Null relation in record.");
                        continue;
                    }
                    if (relation.TargetId == item.Id)
                        Add(issues, "SELF_RELATION", item.Id, "A relation cannot point to itself.");
                    else if (!map.ContainsKey(relation.TargetId))
                        Add(issues, "UNKNOWN_TARGET", item.Id,
                            "Related target ID not found: " + relation.TargetId);
                    var key = ((int)relation.Type).ToString() + ":" + relation.TargetId;
                    if (!linkKeys.Add(key))
                        Add(issues, "DUPLICATE_RELATION", item.Id,
                            "Duplicate relation kind and target.");
                }

                // Walk a parent chain only while it points to existing IDs.
                // Record a single cycle diagnostic for any loop discovered.
                var visited = new HashSet<string>(StringComparer.Ordinal) { item.Id };
                var cursor = item;
                while (!string.IsNullOrEmpty(cursor.ParentId))
                {
                    if (!map.TryGetValue(cursor.ParentId, out var parent)) break;
                    if (!visited.Add(parent.Id))
                    {
                        if (parent.Id != item.Id || item.ParentId != item.Id)
                            Add(issues, "PARENT_CYCLE", item.Id, "Cycle in hierarchy.");
                        break;
                    }
                    cursor = parent;
                }
            }

            return new AtlasContentReport(issues);
        }

        private static void Add(List<AtlasContentIssue> issues,
            string code, string id, string message) =>
            issues.Add(new AtlasContentIssue(AtlasContentSeverity.Error, code, id, message));

        private static void Warn(List<AtlasContentIssue> issues,
            string code, string id, string message) =>
            issues.Add(new AtlasContentIssue(AtlasContentSeverity.Warning, code, id, message));
    }
}
