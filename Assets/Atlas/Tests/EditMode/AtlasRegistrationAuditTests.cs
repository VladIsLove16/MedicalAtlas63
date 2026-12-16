using System;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Prepared pure-geometry checks. They do NOT confirm real clinical
    /// anatomy, registration correctness or independent expert assessment.
    /// Deferred to the one consolidated Unity acceptance run.
    /// </summary>
    public sealed class AtlasRegistrationAuditTests
    {
        private static AtlasGeometryMetadata Geometry(string frame = "Unity RAS", double scale = .001d) =>
            new AtlasGeometryMetadata(AtlasSpatialUnit.Millimeter, frame,
                scale, "Synthetic geometry only", "draft-1");

        private static AtlasAnatomyRecord Group() =>
            new AtlasAnatomyRecord("heart.region", "",
                AtlasAnatomyKind.Group, "Synthetic region", "", "",
                AtlasContentReview.Draft, "", "", null, null, null);

        private static AtlasAnatomyRecord Structure(
            string id, AtlasGeometryMetadata geometry = null) =>
            new AtlasAnatomyRecord(id, "heart.region",
                AtlasAnatomyKind.Structure, id, "Synthetic shape", "",
                AtlasContentReview.Draft, "", "", null,
                geometry ?? Geometry(), null);

        private static AtlasAnatomyGraph Left(
            AtlasGeometryMetadata geo = null) =>
            AtlasAnatomyGraph.Create(new[] { Group(), Structure("heart.left", geo) });

        private static AtlasAnatomyGraph Right(
            AtlasGeometryMetadata geo = null) =>
            AtlasAnatomyGraph.Create(new[] { Group(), Structure("heart.right", geo) });

        private static AtlasVariationComparison Mapping(
            AtlasAnatomyGraph left, AtlasAnatomyGraph right,
            AtlasVariationKind kind = AtlasVariationKind.Corresponding) =>
            AtlasVariationComparison.Create(left, right, "heart.region",
                new[] { new AtlasVariationMapping(
                    "heart.left", "heart.right", kind, kind ==
                        AtlasVariationKind.Changed ? "Explicit draft change" : "") });

        private static AtlasRigidRegistrationPose Identity() =>
            new AtlasRigidRegistrationPose(0, 0, 0, 1,
                new AtlasPoint3(0, 0, 0));

        private static AtlasRegistrationLandmark[] Points(
            double rightShiftX = 0d) =>
            new[]
            {
                new AtlasRegistrationLandmark("A", "heart.left", "heart.right",
                    new AtlasPoint3(0,0,0), new AtlasPoint3(rightShiftX,0,0)),
                new AtlasRegistrationLandmark("B", "heart.left", "heart.right",
                    new AtlasPoint3(10,0,0), new AtlasPoint3(10+rightShiftX,0,0)),
                new AtlasRegistrationLandmark("C", "heart.left", "heart.right",
                    new AtlasPoint3(0,10,0), new AtlasPoint3(rightShiftX,10,0))
            };

        private static AtlasRegistrationAudit Audit(
            AtlasRegistrationLandmark[] landmarks = null,
            AtlasRigidRegistrationPose pose = null,
            double tolerance = 2d)
        {
            var left = Left();
            var right = Right();
            return AtlasRegistrationAudit.Evaluate(left, right,
                Mapping(left, right), pose ?? Identity(),
                landmarks ?? Points(), tolerance);
        }

        [Test] public void IdenticalLandmarksYieldZeroResidual()
        {
            var report = Audit();
            Assert.That(report.Count, Is.EqualTo(3));
            Assert.That(report.MaximumMillimeters, Is.Zero);
            Assert.That(report.RootMeanSquareMillimeters, Is.Zero);
            Assert.That(report.WithinDeclaredTolerance, Is.True);
        }

        [Test] public void KnownTranslationCancelsRightWorldOffset()
        {
            var pose = new AtlasRigidRegistrationPose(0,0,0,1,
                new AtlasPoint3(-3,0,0));
            var report = Audit(Points(3), pose);
            Assert.That(report.RootMeanSquareMillimeters,
                Is.EqualTo(0).Within(1e-10));
        }

        [Test] public void MissingTranslationProducesExpectedMillimeters()
        {
            var report = Audit(Points(3d), tolerance: 2d);
            Assert.That(report.MaximumMillimeters,
                Is.EqualTo(3d).Within(1e-10));
            Assert.That(report.WithinDeclaredTolerance, Is.False);
        }

        [Test] public void MaximumResidualControlsAcceptanceNotOnlyMean()
        {
            var points = Points();
            points[2] = new AtlasRegistrationLandmark(
                "C", "heart.left", "heart.right",
                new AtlasPoint3(0,10,0), new AtlasPoint3(3,10,0));
            var report = Audit(points, tolerance: 2d);
            Assert.That(report.MaximumMillimeters, Is.EqualTo(3).Within(1e-10));
            Assert.That(report.RootMeanSquareMillimeters,
                Is.EqualTo(Math.Sqrt(3)).Within(1e-10));
            Assert.That(report.WithinDeclaredTolerance, Is.False);
        }

        [Test] public void ExactToleranceIsAccepted()
        {
            Assert.That(Audit(Points(2d), tolerance: 2d).
                WithinDeclaredTolerance, Is.True);
        }

        [Test] public void NormalizedQuaternionRotatesRightIntoLeft()
        {
            // 90-degree Z rotation: (1,0) -> (0,1), (0,1) -> (-1,0).
            var q = Math.Sqrt(.5d);
            var pose = new AtlasRigidRegistrationPose(0d, 0d, q, q,
                new AtlasPoint3(0,0,0));
            var pts = new[]
            {
                new AtlasRegistrationLandmark("A", "heart.left", "heart.right",
                    new AtlasPoint3(0,0,0), new AtlasPoint3(0,0,0)),
                new AtlasRegistrationLandmark("B", "heart.left", "heart.right",
                    new AtlasPoint3(0,1,0), new AtlasPoint3(1,0,0)),
                new AtlasRegistrationLandmark("C", "heart.left", "heart.right",
                    new AtlasPoint3(-1,0,0), new AtlasPoint3(0,1,0))
            };
            Assert.That(Audit(pts, pose).MaximumMillimeters,
                Is.EqualTo(0).Within(1e-9));
        }

        [Test] public void NonUnitQuaternionIsRejectedBeforeAssessment()
        {
            Assert.That(() => new AtlasRigidRegistrationPose(0,0,0,2,
                new AtlasPoint3(0,0,0)), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void NaNQuaternionIsRejected()
        {
            Assert.That(() => new AtlasRigidRegistrationPose(0,0,double.NaN,1,
                new AtlasPoint3(0,0,0)),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void MissingThreeLandmarksIsRejected()
        {
            Assert.That(() => Audit(new[] { Points()[0], Points()[1] }),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void DuplicateLabelsAreRejected()
        {
            var p = Points();
            p[1] = new AtlasRegistrationLandmark("A", "heart.left",
                "heart.right", p[1].LeftWorld, p[1].RightWorld);
            Assert.That(() => Audit(p), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void WrongAnatomicalMappingIsRejected()
        {
            var p = Points();
            p[2] = new AtlasRegistrationLandmark("C", "heart.left",
                "heart.unknown", p[2].LeftWorld, p[2].RightWorld);
            Assert.That(() => Audit(p), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void CollinearLeftLandmarksAreRejected()
        {
            var p = Points();
            p[2] = new AtlasRegistrationLandmark("C", "heart.left",
                "heart.right", new AtlasPoint3(20,0,0),
                p[2].RightWorld);
            Assert.That(() => Audit(p), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void CollinearRightLandmarksAreRejected()
        {
            var p = Points();
            p[2] = new AtlasRegistrationLandmark("C", "heart.left",
                "heart.right", p[2].LeftWorld, new AtlasPoint3(20,0,0));
            Assert.That(() => Audit(p), Throws.TypeOf<ArgumentException>());
        }

        [TestCase(0d)]
        [TestCase(-1d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(1001d)]
        public void InvalidToleranceIsRejected(double tolerance)
        {
            Assert.That(() => Audit(tolerance: tolerance),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void CrossPackFrameMismatchBlocksResidualMath()
        {
            var l = Left();
            var r = Right(Geometry("DICOM LPS"));
            // Mapping was authored for compatible study variants. Audit must
            // independently reject a subsequently changed source graph.
            var mapping = Mapping(Left(), Right());
            Assert.That(() => AtlasRegistrationAudit.Evaluate(
                l, r, mapping, Identity(), Points(), 2d),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void CrossPackScaleMismatchBlocksResidualMath()
        {
            var l = Left();
            var r = Right(Geometry(scale: .002d));
            // Mapping was authored for compatible study variants. Audit must
            // independently reject a subsequently changed source graph.
            var mapping = Mapping(Left(), Right());
            Assert.That(() => AtlasRegistrationAudit.Evaluate(
                l, r, mapping, Identity(), Points(), 2d),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void NullPoseOrMappingIsRejected()
        {
            var l = Left();
            var r = Right();
            Assert.That(() => AtlasRegistrationAudit.Evaluate(l,r,
                Mapping(l,r),null,Points(),2d),
                Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => AtlasRegistrationAudit.Evaluate(l,r,
                null,Identity(),Points(),2d),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test] public void NamedResidualRowsRetainAuthorInputOrder()
        {
            var result = Audit();
            Assert.That(result.Residuals[0].Label, Is.EqualTo("A"));
            Assert.That(result.Residuals[1].Label, Is.EqualTo("B"));
            Assert.That(result.Residuals[2].Label, Is.EqualTo("C"));
        }
    }
}
