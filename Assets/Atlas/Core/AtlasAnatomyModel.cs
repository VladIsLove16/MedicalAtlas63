using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    // These labels describe content metadata; they are not clinical assertions.
    public enum AtlasAnatomyKind { Group = 0, Structure = 1 }
    public enum AtlasContentReview { Draft = 0, AwaitingReview = 1, Approved = 2 }
    public enum AtlasSpatialUnit { Unknown = 0, Meter = 1, Centimeter = 2, Millimeter = 3 }
    public enum AtlasRelationType { AssociatedWith = 0, AdjacentTo = 1, ConnectedTo = 2 }

    /// <summary>Source provenance, attribution and explicit reuse permission.</summary>
    public sealed class AtlasContentSource
    {
        public string Title { get; }
        public string Citation { get; }
        public string Uri { get; }
        public string License { get; }
        public string Attribution { get; }

        public AtlasContentSource(string title, string citation, string uri,
            string license, string attribution)
        {
            Title = title ?? string.Empty;
            Citation = citation ?? string.Empty;
            Uri = uri ?? string.Empty;
            License = license ?? string.Empty;
            Attribution = attribution ?? string.Empty;
        }
    }

    /// <summary>Explicit units and transform assumptions for imported models.</summary>
    public sealed class AtlasGeometryMetadata
    {
        public AtlasSpatialUnit Unit { get; }
        public string CoordinateFrame { get; }
        public double MetersPerUnityUnit { get; }
        public string AcquisitionMethod { get; }
        public string ModelRevision { get; }

        public AtlasGeometryMetadata(AtlasSpatialUnit unit, string coordinateFrame,
            double metersPerUnityUnit, string acquisitionMethod, string modelRevision)
        {
            Unit = unit;
            CoordinateFrame = coordinateFrame ?? string.Empty;
            MetersPerUnityUnit = metersPerUnityUnit;
            AcquisitionMethod = acquisitionMethod ?? string.Empty;
            ModelRevision = modelRevision ?? string.Empty;
        }
    }

    /// <summary>Directed semantic link between two stable structure IDs.</summary>
    public sealed class AtlasAnatomyRelation
    {
        public AtlasRelationType Type { get; }
        public string TargetId { get; }
        public string Note { get; }

        public AtlasAnatomyRelation(AtlasRelationType type, string targetId, string note = null)
        {
            Type = type;
            TargetId = targetId ?? string.Empty;
            Note = note ?? string.Empty;
        }
    }

    /// <summary>
    /// Immutable content record; groups have no geometry, structures are selectable.
    /// Medical review is a claimed content workflow status, never inferred by code.
    /// </summary>
    public sealed class AtlasAnatomyRecord
    {
        public string Id { get; }
        public string ParentId { get; }
        public AtlasAnatomyKind Kind { get; }
        public string Name { get; }
        public string Description { get; }
        public string Keywords { get; }
        public AtlasContentReview Review { get; }
        public string Reviewer { get; }
        public string ReviewDate { get; }
        public AtlasContentSource Source { get; }
        public AtlasGeometryMetadata Geometry { get; }
        public IReadOnlyList<AtlasAnatomyRelation> Relations { get; }

        public AtlasAnatomyRecord(string id, string parentId, AtlasAnatomyKind kind,
            string name, string description, string keywords, AtlasContentReview review,
            string reviewer, string reviewDate, AtlasContentSource source,
            AtlasGeometryMetadata geometry, IEnumerable<AtlasAnatomyRelation> relations)
        {
            Id = id ?? string.Empty;
            ParentId = parentId ?? string.Empty;
            Kind = kind;
            Name = name ?? string.Empty;
            Description = description ?? string.Empty;
            Keywords = keywords ?? string.Empty;
            Review = review;
            Reviewer = reviewer ?? string.Empty;
            ReviewDate = reviewDate ?? string.Empty;
            Source = source;
            Geometry = geometry;
            var copy = new List<AtlasAnatomyRelation>();
            if (relations != null)
                foreach (var relation in relations) copy.Add(relation);
            Relations = copy.AsReadOnly();
        }
    }

    public enum AtlasContentSeverity { Warning = 0, Error = 1 }

    public sealed class AtlasContentIssue
    {
        public AtlasContentSeverity Severity { get; }
        public string Code { get; }
        public string StructureId { get; }
        public string Message { get; }

        public AtlasContentIssue(AtlasContentSeverity severity, string code,
            string structureId, string message)
        {
            Severity = severity;
            Code = code;
            StructureId = structureId ?? string.Empty;
            Message = message;
        }

        public override string ToString() =>
            Severity + " " + Code + " [" + StructureId + "]: " + Message;
    }

    public sealed class AtlasContentReport
    {
        public IReadOnlyList<AtlasContentIssue> Issues { get; }
        public bool IsValid { get; }
        public int Errors { get; }
        public int Warnings { get; }

        public AtlasContentReport(IEnumerable<AtlasContentIssue> issues)
        {
            var copy = new List<AtlasContentIssue>(issues);
            Issues = copy.AsReadOnly();
            var errors = 0;
            foreach (var issue in copy)
                if (issue.Severity == AtlasContentSeverity.Error) errors++;
            Errors = errors;
            Warnings = copy.Count - errors;
            IsValid = errors == 0;
        }
    }
}
