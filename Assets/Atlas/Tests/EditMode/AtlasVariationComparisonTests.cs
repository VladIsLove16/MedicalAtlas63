using System;
using System.Collections.Generic;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Pure .NET tests; no Unity Editor, meshes or real anatomical claims.
    /// Keep execution deferred until the consolidated Unity verification pass.
    /// </summary>
    public sealed class AtlasVariationComparisonTests
    {
        private static AtlasGeometryMetadata Geometry(string frame = "Unity Y-up",
            double scale = 1d) =>
            new AtlasGeometryMetadata(AtlasSpatialUnit.Meter, frame,
                scale, "Synthetic primitive", "v1");

        private static AtlasAnatomyRecord Group(string id, string parent = "") =>
            new AtlasAnatomyRecord(id, parent, AtlasAnatomyKind.Group, id,
                "Synthetic group", "", AtlasContentReview.Draft,
                "", "", null, null, null);

        private static AtlasAnatomyRecord Shape(string id, string parent = "demo.region",
            AtlasGeometryMetadata geometry = null) =>
            new AtlasAnatomyRecord(id, parent, AtlasAnatomyKind.Structure, id,
                "Synthetic object", "test primitive", AtlasContentReview.Draft,
                "", "", null, geometry ?? Geometry(), null);

        private static AtlasAnatomyGraph Left() =>
            AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Group("demo.sub", "demo.region"),
                Shape("demo.anchor", "demo.sub"),
                Shape("demo.route", "demo.sub"),
                Shape("demo.left-only")
            });

        private static AtlasAnatomyGraph Right() =>
            AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Shape("demo.anchor"),
                Shape("demo.route-b"),
                Shape("demo.right-only")
            });

        private static AtlasVariationMapping Map(string left, string right,
            AtlasVariationKind kind = AtlasVariationKind.Corresponding,
            string note = "") => new AtlasVariationMapping(left, right, kind, note);

        private static List<AtlasVariationMapping> Valid() =>
            new List<AtlasVariationMapping>
            {
                Map("demo.anchor", "demo.anchor"),
                Map("demo.route", "demo.route-b", AtlasVariationKind.Changed,
                    "Synthetic capsule geometry changed"),
                Map("demo.left-only", "", AtlasVariationKind.LeftOnly),
                Map("", "demo.right-only", AtlasVariationKind.RightOnly)
            };

        private static AtlasVariationComparison Study() =>
            AtlasVariationComparison.Create(Left(), Right(), "demo.region", Valid());

        private static bool Has(AtlasContentReport report, string code)
        {
            foreach (var issue in report.Issues)
                if (issue.Code == code) return true;
            return false;
        }

        [Test] public void ValidManualPairingIsAccepted()
        {
            var result = AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", Valid());
            Assert.That(result.IsValid, Is.True);
        }

        [Test] public void ComparisonKeepsDeclaredOrderAndStableIds()
        {
            var result = Study();
            Assert.That(result.Mappings.Count, Is.EqualTo(4));
            Assert.That(result.Mappings[0].LeftId, Is.EqualTo("demo.anchor"));
            Assert.That(result.Mappings[1].RightId, Is.EqualTo("demo.route-b"));
        }

        [Test] public void LookupWorksFromEitherVariant()
        {
            var result = Study();
            Assert.That(result.ForRight("demo.route-b").LeftId, Is.EqualTo("demo.route"));
            Assert.That(result.ForLeft("demo.route").RightId, Is.EqualTo("demo.route-b"));
            Assert.That(result.ForLeft("missing"), Is.Null);
            Assert.That(result.ForRight(null), Is.Null);
        }

        [Test] public void DifferenceFilterDoesNotLabelUnchangedCounterpart()
        {
            var differences = Study().Differences();
            Assert.That(differences.Count, Is.EqualTo(3));
            Assert.That(differences[0].Kind, Is.EqualTo(AtlasVariationKind.Changed));
            Assert.That(differences[1].Kind, Is.EqualTo(AtlasVariationKind.LeftOnly));
        }

        [Test] public void InputListMutationDoesNotAlterStudy()
        {
            var maps = Valid();
            var study = AtlasVariationComparison.Create(Left(), Right(),
                "demo.region", maps);
            maps.Clear();
            Assert.That(study.Mappings.Count, Is.EqualTo(4));
        }

        [Test] public void DuplicateLeftIdIsRejected()
        {
            var maps = Valid();
            maps.Add(Map("demo.anchor", "demo.route-b"));
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "DUPLICATE_LEFT"), Is.True);
        }

        [Test] public void DuplicateRightIdIsRejected()
        {
            var maps = Valid();
            maps.Add(Map("demo.left-only", "demo.anchor"));
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "DUPLICATE_RIGHT"), Is.True);
        }

        [Test] public void MissingLeftCoverageIsRejected()
        {
            var maps = Valid();
            maps.RemoveAt(2);
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "UNMAPPED_LEFT"), Is.True);
        }

        [Test] public void MissingRightCoverageIsRejected()
        {
            var maps = Valid();
            maps.RemoveAt(3);
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "UNMAPPED_RIGHT"), Is.True);
        }

        [Test] public void IncorrectLeftOnlyShapeIsRejected()
        {
            var maps = Valid();
            maps[2] = Map("demo.left-only", "demo.route-b",
                AtlasVariationKind.LeftOnly);
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "MAPPING_SHAPE"), Is.True);
        }

        [Test] public void ChangedWithoutEditorialNoteIsRejected()
        {
            var maps = Valid();
            maps[1] = Map("demo.route", "demo.route-b",
                AtlasVariationKind.Changed);
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "MISSING_CHANGE_NOTE"), Is.True);
        }

        [Test] public void UnknownStructureIsRejected()
        {
            var maps = Valid();
            maps[1] = Map("missing", "demo.route-b", AtlasVariationKind.Changed,
                "Synthetic comparison");
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "UNKNOWN_LEFT"), Is.True);
        }

        [Test] public void GroupCannotBeMappedAsStructure()
        {
            var maps = Valid();
            maps[0] = Map("demo.sub", "demo.anchor");
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "UNKNOWN_LEFT"), Is.True);
        }

        [Test] public void RegionMustExistInBothGraphs()
        {
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.another-region", Valid()), "REGION_MISMATCH"), Is.True);
        }

        [Test] public void UnmatchedNestedStructureIsDetected()
        {
            var maps = Valid();
            maps.RemoveAt(1);
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "UNMAPPED_LEFT"), Is.True);
        }

        [Test] public void CoordinateMismatchIsRejected()
        {
            var differentRight = AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Shape("demo.anchor"),
                Shape("demo.route-b", geometry: Geometry("LPS", 0.001d)),
                Shape("demo.right-only")
            });
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), differentRight,
                "demo.region", Valid()), "COORDINATE_MISMATCH"), Is.True);
        }

        [Test] public void NullMappingAndNullSetAreRejected()
        {
            var maps = Valid();
            maps.Add(null);
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "NULL_MAPPING"), Is.True);
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", null), "NO_MAPPINGS"), Is.True);
        }

        [Test] public void InvalidEnumIsRejected()
        {
            var maps = Valid();
            maps[0] = Map("demo.anchor", "demo.anchor", (AtlasVariationKind)99);
            Assert.That(Has(AtlasVariationComparison.Validate(Left(), Right(),
                "demo.region", maps), "INVALID_KIND"), Is.True);
        }

        [Test] public void InvalidComparisonCannotBeCreated()
        {
            var maps = Valid();
            maps.RemoveAt(0);
            Assert.That(() => AtlasVariationComparison.Create(Left(), Right(),
                "demo.region", maps), Throws.TypeOf<ArgumentException>());
        }
    }
}
