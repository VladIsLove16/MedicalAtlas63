using System;
using System.Collections.Generic;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    public sealed class AtlasAnatomyGraphTests
    {
        private static AtlasContentSource Source() =>
            new AtlasContentSource("Synthetic geometry", "Generated locally",
                "", "Internal demonstration only", "Medical Atlas demo");

        private static AtlasGeometryMetadata Geometry() =>
            new AtlasGeometryMetadata(AtlasSpatialUnit.Meter,
                "Unity Y-up", 1d, "Editor primitive", "v1");

        private static AtlasAnatomyRecord Group(string id, string parent = "") =>
            new AtlasAnatomyRecord(id, parent, AtlasAnatomyKind.Group,
                id, "Grouping node (synthetic)", "", AtlasContentReview.Draft,
                "", "", null, null, null);

        private static AtlasAnatomyRecord Shape(string id, string parent = "sample.root",
            AtlasContentReview review = AtlasContentReview.Draft,
            AtlasContentSource source = null, string reviewer = "", string reviewDate = "",
            AtlasGeometryMetadata geometry = null,
            IEnumerable<AtlasAnatomyRelation> links = null,
            string name = null) =>
            new AtlasAnatomyRecord(id, parent, AtlasAnatomyKind.Structure,
                name ?? id, "Synthetic test geometry", "shape marker", review,
                reviewer, reviewDate, source ?? Source(), geometry ?? Geometry(), links);

        private static List<AtlasAnatomyRecord> Valid() => new List<AtlasAnatomyRecord>
        {
            Group("sample.root"),
            Group("sample.sub", "sample.root"),
            Shape("sample.a", "sample.sub", links: new[]
            {
                new AtlasAnatomyRelation(AtlasRelationType.AdjacentTo, "sample.b")
            }),
            Shape("sample.b", "sample.sub"),
            Shape("sample.c", "sample.root")
        };

        private static bool Has(AtlasContentReport report, string code)
        {
            foreach (var issue in report.Issues)
                if (issue.Code == code) return true;
            return false;
        }

        [Test] public void ValidSyntheticGraphIsAccepted()
        {
            var report = AtlasAnatomyGraph.Validate(Valid());
            Assert.That(report.IsValid, Is.True);
            Assert.That(report.Errors, Is.Zero);
        }

        [Test] public void RootGroupHasExpectedChildren()
        {
            var graph = AtlasAnatomyGraph.Create(Valid());
            Assert.That(graph.ChildrenOf(null).Count, Is.EqualTo(1));
            Assert.That(graph.ChildrenOf("sample.root").Count, Is.EqualTo(2));
        }

        [Test] public void AncestorsAreReturnedRootFirst()
        {
            var graph = AtlasAnatomyGraph.Create(Valid());
            var chain = graph.AncestorsOf("sample.a");
            Assert.That(chain.Count, Is.EqualTo(2));
            Assert.That(chain[0].Id, Is.EqualTo("sample.root"));
            Assert.That(chain[1].Id, Is.EqualTo("sample.sub"));
        }

        [Test] public void RelationsAreDirectedAndTyped()
        {
            var graph = AtlasAnatomyGraph.Create(Valid());
            Assert.That(graph.RelatedTo("sample.a", AtlasRelationType.AdjacentTo).Count,
                Is.EqualTo(1));
            Assert.That(graph.RelatedTo("sample.b").Count, Is.Zero);
            Assert.That(graph.RelatedTo("sample.a", AtlasRelationType.ConnectedTo).Count,
                Is.Zero);
        }

        [Test] public void SelectableCatalogExcludesGroupNodes()
        {
            var catalog = AtlasAnatomyGraph.Create(Valid()).ToCatalog();
            Assert.That(catalog.Entries.Count, Is.EqualTo(3));
            Assert.That(catalog.Find("sample.root"), Is.Null);
            Assert.That(catalog.Find("sample.a").Group, Is.EqualTo("sample.sub"));
            Assert.That(catalog.Find("sample.c").Group, Is.EqualTo("sample.root"));
        }

        [Test] public void ToCatalogSupportsKeywordSearch()
        {
            var catalog = AtlasAnatomyGraph.Create(Valid()).ToCatalog();
            Assert.That(catalog.Filter("MARKER", null, false, null).Count, Is.EqualTo(3));
        }

        [Test] public void UnknownNodeHasEmptyNavigation()
        {
            var graph = AtlasAnatomyGraph.Create(Valid());
            Assert.That(graph.Find("missing"), Is.Null);
            Assert.That(graph.AncestorsOf("missing").Count, Is.Zero);
            Assert.That(graph.RelatedTo("missing").Count, Is.Zero);
        }

        [Test] public void DuplicateIdsAreRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.a"));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "DUPLICATE_ID"), Is.True);
        }

        [Test] public void MissingParentsAreRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.d", "unknown"));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "UNKNOWN_PARENT"), Is.True);
        }

        [Test] public void SelfParentIsRejected()
        {
            var records = Valid();
            records.Add(Group("sample.self", "sample.self"));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "PARENT_CYCLE"), Is.True);
        }

        [Test] public void MultiNodeParentCycleIsRejected()
        {
            var records = Valid();
            records.Add(Group("cycle.a", "cycle.b"));
            records.Add(Group("cycle.b", "cycle.a"));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "PARENT_CYCLE"), Is.True);
        }

        [Test] public void MissingRelationTargetIsRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.x", links: new[]
            {
                new AtlasAnatomyRelation(AtlasRelationType.ConnectedTo, "missing")
            }));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "UNKNOWN_TARGET"), Is.True);
        }

        [Test] public void SelfRelationIsRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.x", links: new[]
            {
                new AtlasAnatomyRelation(AtlasRelationType.AssociatedWith, "sample.x")
            }));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "SELF_RELATION"), Is.True);
        }

        [Test] public void DuplicateRelationsAreRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.x", links: new[]
            {
                new AtlasAnatomyRelation(AtlasRelationType.AdjacentTo, "sample.a"),
                new AtlasAnatomyRelation(AtlasRelationType.AdjacentTo, "sample.a")
            }));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "DUPLICATE_RELATION"), Is.True);
        }

        [Test] public void NoSelectableStructureIsRejected()
        {
            Assert.That(Has(AtlasAnatomyGraph.Validate(new[]
            { Group("sample.root") }), "NO_STRUCTURES"), Is.True);
        }

        [Test] public void EmptyIdAndNullRecordsAreRejected()
        {
            var records = Valid();
            records.Add(Shape(""));
            records.Add(null);
            var report = AtlasAnatomyGraph.Validate(records);
            Assert.That(Has(report, "MISSING_ID"), Is.True);
            Assert.That(Has(report, "NULL_RECORD"), Is.True);
        }

        [Test] public void BlankDisplayNameIsRejected()
        {
            var records = Valid();
            records.Add(new AtlasAnatomyRecord("sample.blank", "sample.root",
                AtlasAnatomyKind.Structure, " ", "", "", AtlasContentReview.Draft,
                "", "", Source(), Geometry(), null));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "MISSING_NAME"), Is.True);
        }

        [Test] public void InvalidGeometryScaleIsRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.bad", geometry:
                new AtlasGeometryMetadata(AtlasSpatialUnit.Millimeter,
                    "LPS", double.NaN, "Synthetic", "1")));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "GEOMETRY_UNITS"), Is.True);
        }

        [Test] public void UnknownSpatialUnitsAreRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.unknown", geometry:
                new AtlasGeometryMetadata(AtlasSpatialUnit.Unknown,
                    "?", 1, "", "")));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records), "GEOMETRY_UNITS"), Is.True);
        }

        [Test] public void DraftWithoutSourceIsOnlyAWarning()
        {
            var records = Valid();
            records.Add(new AtlasAnatomyRecord("sample.unsourced", "sample.root",
                AtlasAnatomyKind.Structure, "Unsourced", "", "",
                AtlasContentReview.Draft, "", "", null, Geometry(), null));
            var report = AtlasAnatomyGraph.Validate(records);
            Assert.That(report.IsValid, Is.True);
            Assert.That(Has(report, "SOURCE_MISSING"), Is.True);
            Assert.That(report.Warnings, Is.GreaterThan(0));
        }

        [Test] public void ApprovedWithoutLicenseAndCitationIsRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.approved", review: AtlasContentReview.Approved,
                source: new AtlasContentSource("Source", "", "", "", ""),
                reviewer: "Reviewer", reviewDate: "2026-11-06"));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records),
                "APPROVAL_PROVENANCE"), Is.True);
        }

        [Test] public void ApprovedWithoutReviewerIsRejected()
        {
            var records = Valid();
            records.Add(Shape("sample.approved", review: AtlasContentReview.Approved));
            Assert.That(Has(AtlasAnatomyGraph.Validate(records),
                "APPROVAL_REVIEW"), Is.True);
        }

        [Test] public void ApprovalMetadataAllowsButDoesNotProveReview()
        {
            var records = Valid();
            records.Add(Shape("sample.approved", review: AtlasContentReview.Approved,
                reviewer: "Named reviewer", reviewDate: "2026-11-06"));
            Assert.That(AtlasAnatomyGraph.Validate(records).IsValid, Is.True);
        }

        [Test] public void CreateThrowsInsteadOfSilentlyLoadingInvalidContent()
        {
            var records = Valid();
            records.Add(Shape("sample.a"));
            Assert.That(() => AtlasAnatomyGraph.Create(records),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void RelationsAreCopiedFromMutableSourceList()
        {
            var link = new List<AtlasAnatomyRelation>
            {
                new AtlasAnatomyRelation(AtlasRelationType.AssociatedWith, "sample.a")
            };
            var item = Shape("sample.x", links: link);
            link.Clear();
            Assert.That(item.Relations.Count, Is.EqualTo(1));
        }
    }
}
