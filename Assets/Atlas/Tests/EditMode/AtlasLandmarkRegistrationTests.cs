using System;
using System.Collections.Generic;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Prepared for one combined Unity 6.3 EditMode run. These cases measure
    /// mathematical residuals, not anatomically confirmed alignment.
    /// </summary>
    public sealed class AtlasLandmarkRegistrationTests
    {
        private static AtlasGeometryMetadata Geometry(string frame = "Unity Y up",
            double scale = 0.001d) =>
            new AtlasGeometryMetadata(AtlasSpatialUnit.Millimeter, frame,
                scale, "Synthetic primitive", "v1");

        private static AtlasAnatomyRecord Group(string id) =>
            new AtlasAnatomyRecord(id, "", AtlasAnatomyKind.Group, id,
                "SYNTHETIC", "", AtlasContentReview.Draft,
                "", "", null, null, null);

        private static AtlasAnatomyRecord Structure(
            string id, string frame = "Unity Y up", double scale = 0.001d) =>
            new AtlasAnatomyRecord(id, "demo.region",
                AtlasAnatomyKind.Structure, id, "SYNTHETIC", "",
                AtlasContentReview.Draft, "", "", null,
                Geometry(frame, scale), null);

        private static AtlasAnatomyGraph Graph(
            string frame = "Unity Y up", double scale = 0.001d) =>
            AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Structure("demo.anchor", frame, scale),
                Structure("demo.route", frame, scale)
            });

        private static AtlasVariationComparison Mapping(
            AtlasAnatomyGraph left, AtlasAnatomyGraph right) =>
            AtlasVariationComparison.Create(left, right, "demo.region",
                new[]
                {
                    new AtlasVariationMapping("demo.anchor", "demo.anchor",
                        AtlasVariationKind.Corresponding, "Synthetic match"),
                    new AtlasVariationMapping("demo.route", "demo.route",
                        AtlasVariationKind.Changed, "Synthetic change")
                });

        private static AtlasRigidRegistrationTransform Identity() =>
            new AtlasRigidRegistrationTransform(
                new AtlasUnitQuaternion(1d, 0d, 0d, 0d),
                new AtlasPoint3(0d, 0d, 0d));

        private static AtlasRigidRegistrationTransform QuarterTurn() =>
            new AtlasRigidRegistrationTransform(
                new AtlasUnitQuaternion(Math.Sqrt(0.5d),
                    0d, 0d, Math.Sqrt(0.5d)),
                new AtlasPoint3(1d, 2d, 3d));

        private static List<AtlasRegistrationLandmark> Points(
            AtlasRigidRegistrationTransform transform = null)
        {
            var tf = transform ?? Identity();
            var a = new AtlasPoint3(0d, 0d, 0d);
            var b = new AtlasPoint3(10d, 0d, 0d);
            var c = new AtlasPoint3(0d, 10d, 0d);
            var d = new AtlasPoint3(0d, 0d, 10d);
            return new List<AtlasRegistrationLandmark>
            {
                Point("P0", "demo.anchor", tf.Apply(a), a, false),
                Point("P1", "demo.route", tf.Apply(b), b, false),
                Point("P2", "demo.anchor", tf.Apply(c), c, false),
                Point("H0", "demo.route", tf.Apply(d), d, true)
            };
        }

        private static AtlasRegistrationLandmark Point(
            string id, string structureId, AtlasPoint3 left,
            AtlasPoint3 right, bool holdout, string explanation = "SYNTHETIC") =>
            new AtlasRegistrationLandmark(id, structureId, structureId,
                left, right, holdout, explanation);

        private static AtlasRegistrationAssessment Assess(
            AtlasRigidRegistrationTransform tf = null,
            List<AtlasRegistrationLandmark> points = null,
            double tolerance = 0.1d)
        {
            var l = Graph();
            var r = Graph();
            return AtlasLandmarkRegistration.Assess(
                l, r, Mapping(l, r), "demo.region",
                tf ?? Identity(), points ?? Points(tf),
                tolerance);
        }

        private static bool Has(AtlasRegistrationAssessment a, string code)
        {
            foreach (var issue in a.Report.Issues)
                if (issue.Code == code) return true;
            return false;
        }

        [Test] public void IdentityTransformKeepsAllPoints()
        {
            var tf = Identity();
            var p = new AtlasPoint3(1d, -5d, 3d);
            var result = tf.Apply(p);
            Assert.That(result.X, Is.EqualTo(p.X).Within(1e-12));
            Assert.That(result.Y, Is.EqualTo(p.Y).Within(1e-12));
            Assert.That(result.Z, Is.EqualTo(p.Z).Within(1e-12));
        }

        [Test] public void QuaternionQuarterTurnTransformsRightToLeft()
        {
            var rotated = QuarterTurn().Apply(new AtlasPoint3(1, 0, 0));
            Assert.That(rotated.X, Is.EqualTo(1d).Within(1e-10));
            Assert.That(rotated.Y, Is.EqualTo(3d).Within(1e-10));
            Assert.That(rotated.Z, Is.EqualTo(3d).Within(1e-10));
        }

        [Test] public void UnitQuaternionPreservesPairwiseDistance()
        {
            var q = QuarterTurn().Rotation;
            var a = q.Rotate(new AtlasPoint3(1, 2, 0));
            var b = q.Rotate(new AtlasPoint3(1, 6, 3));
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var dz = b.Z - a.Z;
            Assert.That(Math.Sqrt(dx*dx+dy*dy+dz*dz),
                Is.EqualTo(5d).Within(1e-10));
        }

        [Test] public void QuaternionWithSmallNormalizationDriftIsAccepted()
        {
            var q = new AtlasUnitQuaternion(1.001d, 0d, 0d, 0d);
            Assert.That(q.W, Is.EqualTo(1d).Within(1e-12));
        }

        [TestCase(0d)]
        [TestCase(0.5d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void InvalidQuaternionMagnitudeOrNumbersAreRejected(double scalar)
        {
            Assert.That(() => new AtlasUnitQuaternion(scalar, 0d, 0d, 0d),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void NullRotationCannotDefineTransform()
        {
            Assert.That(() => new AtlasRigidRegistrationTransform(
                null, new AtlasPoint3(0,0,0)),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test] public void IdentityRegistrationWithControlAndHoldoutPasses()
        {
            var result = Assess();
            Assert.That(result.IsAcceptable, Is.True);
            Assert.That(result.ControlPointCount, Is.EqualTo(3));
            Assert.That(result.HoldoutPointCount, Is.EqualTo(1));
            Assert.That(result.ControlRmsMillimeters, Is.Zero);
            Assert.That(result.HoldoutRmsMillimeters, Is.Zero);
            Assert.That(result.MaximumErrorMillimeters, Is.Zero);
        }

        [Test] public void ProperRigidRotationAndTranslationCanPass()
        {
            var transform = QuarterTurn();
            var result = Assess(transform, Points(transform));
            Assert.That(result.IsAcceptable, Is.True);
            Assert.That(result.HoldoutRmsMillimeters, Is.LessThan(1e-8));
        }

        [Test] public void WrongTranslationRefusesRegistration()
        {
            var wrong = new AtlasRigidRegistrationTransform(
                Identity().Rotation, new AtlasPoint3(20d, 0d, 0d));
            var result = Assess(wrong, Points(), 1d);
            Assert.That(result.IsAcceptable, Is.False);
            Assert.That(Has(result, "REG_CONTROL_ERROR"), Is.True);
        }

        [Test] public void IndependentHoldoutResidualRefusesRegistration()
        {
            var points = Points();
            points[3] = Point("H0", "demo.route",
                new AtlasPoint3(0, 0, 15),
                new AtlasPoint3(0, 0, 10), true);
            var result = Assess(points: points, tolerance: 1d);
            Assert.That(Has(result, "REG_HOLDOUT_ERROR"), Is.True);
            Assert.That(result.ControlRmsMillimeters, Is.Zero);
            Assert.That(result.HoldoutRmsMillimeters, Is.EqualTo(5d).Within(1e-10));
        }

        [Test] public void MaximumResidualCheckRejectsSingleBadLandmark()
        {
            var points = Points();
            points[1] = Point("P1", "demo.route",
                new AtlasPoint3(10.2d, 0, 0),
                new AtlasPoint3(10, 0, 0), false);
            var result = Assess(points: points, tolerance: .15d);
            Assert.That(Has(result, "REG_MAX_ERROR"), Is.True);
            Assert.That(result.ControlRmsMillimeters, Is.LessThan(.15d));
        }

        [Test] public void UnknownLandmarkStructurePairFails()
        {
            var points = Points();
            points[0] = Point("P0", "demo.not-registered",
                new AtlasPoint3(0,0,0),
                new AtlasPoint3(0,0,0), false);
            Assert.That(Has(Assess(points: points), "REG_PAIR"), Is.True);
        }

        [Test] public void MissingExplanationFails()
        {
            var points = Points();
            points[0] = Point("P0", "demo.anchor",
                new AtlasPoint3(0,0,0),
                new AtlasPoint3(0,0,0), false, "");
            Assert.That(Has(Assess(points: points), "REG_NOTE"), Is.True);
        }

        [Test] public void DuplicateLandmarkIdFails()
        {
            var points = Points();
            points[2] = Point("P0", "demo.anchor",
                new AtlasPoint3(0,10,0),
                new AtlasPoint3(0,10,0), false);
            Assert.That(Has(Assess(points: points), "REG_ID"), Is.True);
        }

        [Test] public void ThreeCollinearControlPointsFail()
        {
            var points = Points();
            points[2] = Point("P2", "demo.anchor",
                new AtlasPoint3(20,0,0),
                new AtlasPoint3(20,0,0), false);
            Assert.That(Has(Assess(points: points), "REG_DEGENERATE"), Is.True);
        }

        [Test] public void NoncollinearRightButCollinearLeftPointsFail()
        {
            var points = Points();
            points[2] = Point("P2", "demo.anchor",
                new AtlasPoint3(20,0,0),
                new AtlasPoint3(0,10,0), false);
            Assert.That(Has(Assess(points: points), "REG_DEGENERATE"), Is.True);
        }

        [Test] public void ThreePointsWithoutIndependentHoldoutFail()
        {
            var points = Points();
            points.RemoveAt(3);
            Assert.That(Has(Assess(points: points), "REG_COUNT"), Is.True);
        }

        [Test] public void FourControlsWithoutHoldoutFail()
        {
            var points = Points();
            points[3] = Point("P3", "demo.route",
                new AtlasPoint3(0,0,10),
                new AtlasPoint3(0,0,10), false);
            Assert.That(Has(Assess(points: points), "REG_SPLIT"), Is.True);
        }

        [Test] public void NullLandmarkInListIsNotSilentlySkipped()
        {
            var points = Points();
            points[1] = null;
            Assert.That(Has(Assess(points: points), "REG_NULL"), Is.True);
        }

        [Test] public void DifferentWorldFrameFailsBeforeResidualApproval()
        {
            var left = Graph();
            var right = Graph("Different world");
            var mapping = Mapping(left, left);
            var result = AtlasLandmarkRegistration.Assess(
                left, right, mapping, "demo.region",
                Identity(), Points(), .1d);
            Assert.That(result.IsAcceptable, Is.False);
            Assert.That(Has(result, "CLIP_FRAME_MISMATCH"), Is.True);
        }

        [Test] public void DifferentSourceScaleFails()
        {
            var left = Graph();
            var right = Graph(scale: 0.002d);
            var mapping = Mapping(left, left);
            var result = AtlasLandmarkRegistration.Assess(
                left, right, mapping, "demo.region",
                Identity(), Points(), .1d);
            Assert.That(Has(result, "CLIP_FRAME_MISMATCH"), Is.True);
        }

        [TestCase(-1d)]
        [TestCase(0d)]
        [TestCase(51d)]
        [TestCase(double.NaN)]
        public void InvalidAuthorToleranceFails(double mm)
        {
            Assert.That(Has(Assess(tolerance: mm), "REG_TOLERANCE"), Is.True);
        }

        [Test] public void DifferentRegionFromMappingFails()
        {
            var left = Graph();
            var right = Graph();
            var result = AtlasLandmarkRegistration.Assess(
                left, right, Mapping(left, right), "unrelated.region",
                Identity(), Points(), .1d);
            Assert.That(Has(result, "REG_MAPPING"), Is.True);
        }

        [Test] public void LimitOfLandmarkCountIsChecked()
        {
            var points = Points();
            for (int i = 0; i < 128; i++)
                points.Add(Point("extra." + i, "demo.route",
                    new AtlasPoint3(i,0,0), new AtlasPoint3(i,0,0), false));
            Assert.That(Has(Assess(points: points), "REG_COUNT"), Is.True);
        }

        [Test] public void IndependentPointsDoNotCountAsFitControls()
        {
            var points = Points();
            points[2] = Point("H1", "demo.anchor",
                new AtlasPoint3(0,10,0),
                new AtlasPoint3(0,10,0), true);
            Assert.That(Has(Assess(points: points), "REG_SPLIT"), Is.True);
        }

        [Test] public void PerfectResidualIsNotTheSameAsMedicalApproval()
        {
            var result = Assess();
            Assert.That(result.IsAcceptable, Is.True);
            Assert.That(result.Report.Errors, Is.Zero);
            // No Approved or reviewer property exists in the result.
            Assert.That(result.GetType().GetProperty("IsMedicallyApproved"),
                Is.Null);
        }
    }
}
