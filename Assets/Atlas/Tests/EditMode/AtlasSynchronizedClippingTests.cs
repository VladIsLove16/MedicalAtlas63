using System;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Pure EditMode test scenarios for TWO independent authored anatomy graphs.
    /// Deferred until the agreed consolidated Unity verification run.
    /// They verify metadata compatibility, NOT medical registration.
    /// </summary>
    public sealed class AtlasSynchronizedClippingTests
    {
        private static AtlasGeometryMetadata Geometry(
            double scale = 1d, string frame = "Unity world, Y up",
            AtlasSpatialUnit units = AtlasSpatialUnit.Meter) =>
            new AtlasGeometryMetadata(units, frame, scale,
                "Synthetic generator", "draft-1");

        private static AtlasAnatomyRecord Group(
            string id, string parent = "") =>
            new AtlasAnatomyRecord(id, parent, AtlasAnatomyKind.Group, id,
                "Synthetic grouping", "", AtlasContentReview.Draft,
                "", "", null, null, null);

        private static AtlasAnatomyRecord Shape(
            string id, string parent, AtlasGeometryMetadata geom) =>
            new AtlasAnatomyRecord(id, parent, AtlasAnatomyKind.Structure,
                id, "Generated dummy primitive only", "",
                AtlasContentReview.Draft, "", "", null, geom, null);

        private static AtlasAnatomyGraph Left(
            AtlasGeometryMetadata alternate = null) =>
            AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Group("demo.nested", "demo.region"),
                Shape("demo.anchor", "demo.region", Geometry()),
                Shape("demo.leftExtra", "demo.nested",
                    alternate ?? Geometry())
            });

        private static AtlasAnatomyGraph Right(
            AtlasGeometryMetadata altered = null,
            string region = "demo.region") =>
            AtlasAnatomyGraph.Create(new[]
            {
                Group(region),
                Shape("demo.anchorRight", region,
                    altered ?? Geometry()),
                Shape("demo.rightExtra", region, Geometry())
            });

        private static AtlasSynchronizedClipping Valid() =>
            AtlasSynchronizedClipping.Create(
                Left(), Right(), "demo.region",
                new AtlasPoint3(1d, -2d, 3d), 8d);

        private static bool Has(AtlasContentReport report, string code)
        {
            foreach (var issue in report.Issues)
                if (issue.Code == code) return true;
            return false;
        }

        [Test] public void CompatibleIndependentGraphsAllowCommonPlane()
        {
            var report = AtlasSynchronizedClipping.Validate(
                Left(), Right(), "demo.region");
            Assert.That(report.IsValid, Is.True);
        }

        [Test] public void DistinctStructureIdsDoNotRequireGuessingCounterparts()
        {
            var s = Valid();
            Assert.That(s.RegionId, Is.EqualTo("demo.region"));
            Assert.That(s.SharedPlane.Enabled, Is.False);
            Assert.That(s.SharedPlane.Axis, Is.EqualTo(AtlasClipAxis.Y));
        }

        [Test] public void TwoSidesReadIdenticalWorldPlaneEquation()
        {
            var s = Valid();
            s.SharedPlane.SetAxis(AtlasClipAxis.Z);
            s.SharedPlane.SetOffsetNormalized(0.375d);
            s.SharedPlane.SetEnabled(true);
            var left = s.LeftEquation;
            var right = s.RightEquation;
            Assert.That(left.X, Is.EqualTo(right.X));
            Assert.That(left.Y, Is.EqualTo(right.Y));
            Assert.That(left.Z, Is.EqualTo(right.Z));
            Assert.That(left.D, Is.EqualTo(right.D));
        }

        [Test] public void MovingSharedPlaneChangesBothSidesTogether()
        {
            var s = Valid();
            s.SharedPlane.SetAxis(AtlasClipAxis.X);
            var initial = s.LeftEquation;
            s.SharedPlane.SetOffsetNormalized(0.5d);
            Assert.That(s.LeftEquation.D, Is.Not.EqualTo(initial.D));
            Assert.That(s.RightEquation.D, Is.EqualTo(s.LeftEquation.D));
        }

        [Test] public void FlipChangesBothSidesWithoutMovingThePlane()
        {
            var s = Valid();
            s.SharedPlane.SetOffsetNormalized(-.25d);
            var originalCenter = s.SharedPlane.PlaneCenter();
            var initial = s.LeftEquation;
            s.SharedPlane.Flip();
            Assert.That(s.SharedPlane.PlaneCenter().Y,
                Is.EqualTo(originalCenter.Y));
            Assert.That(s.RightEquation.Y, Is.EqualTo(-initial.Y));
            Assert.That(s.RightEquation.D, Is.EqualTo(-initial.D));
        }

        [Test] public void ResetDisablesBothSidesAndRestoresDefaultAxis()
        {
            var s = Valid();
            s.SharedPlane.SetAxis(AtlasClipAxis.X);
            s.SharedPlane.SetOffsetNormalized(.7);
            s.SharedPlane.SetEnabled(true);
            s.SharedPlane.Flip();
            s.SharedPlane.Reset();
            Assert.That(s.SharedPlane.Enabled, Is.False);
            Assert.That(s.SharedPlane.Axis, Is.EqualTo(AtlasClipAxis.Y));
            Assert.That(s.SharedPlane.OffsetNormalized, Is.Zero);
            Assert.That(s.SharedPlane.Inverted, Is.False);
        }

        [Test] public void RightAndLeftUseCommonWorldCenter()
        {
            var s = Valid();
            Assert.That(s.LeftEquation.D, Is.EqualTo(2d));
            Assert.That(s.RightEquation.D, Is.EqualTo(2d));
        }

        [Test] public void MissingRightRegionIsRejected()
        {
            var report = AtlasSynchronizedClipping.Validate(
                Left(), Right(region: "another.region"), "demo.region");
            Assert.That(Has(report, "CLIP_REGION"), Is.True);
        }

        [Test] public void RegionMustNameGroupNotStructure()
        {
            var report = AtlasSynchronizedClipping.Validate(
                Left(), Right(), "demo.anchor");
            Assert.That(Has(report, "CLIP_REGION"), Is.True);
        }

        [Test] public void EmptyRegionDoesNotCountUnrelatedStructures()
        {
            var left = AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Group("another.region"),
                Shape("another.region.shape", "another.region", Geometry())
            });
            var report = AtlasSynchronizedClipping.Validate(
                left, Right(), "demo.region");
            Assert.That(Has(report, "CLIP_EMPTY_REGION"), Is.True);
        }

        [Test] public void NestedStructuresCountAsInsideTheirRegion()
        {
            var left = AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Group("demo.nested", "demo.region"),
                Shape("demo.nested.structure", "demo.nested", Geometry())
            });
            Assert.That(AtlasSynchronizedClipping.Validate(
                left, Right(), "demo.region").IsValid, Is.True);
        }

        [Test] public void CrossPackCoordinateFrameMismatchIsRejected()
        {
            var report = AtlasSynchronizedClipping.Validate(
                Left(), Right(Geometry(frame: "DICOM LPS")), "demo.region");
            Assert.That(Has(report, "CLIP_RIGHT_SCALE"), Is.True,
                "A mismatching right-side internal frame is invalid before comparison.");
        }

        [Test] public void ConsistentButDifferentWorldFramesAreRejected()
        {
            var right = AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Shape("demo.rightOne", "demo.region", Geometry(frame: "LPS")),
                Shape("demo.rightTwo", "demo.region", Geometry(frame: "LPS"))
            });
            Assert.That(Has(AtlasSynchronizedClipping.Validate(
                Left(), right, "demo.region"), "CLIP_FRAME_MISMATCH"), Is.True);
        }

        [Test] public void InternalScaleMismatchOnLeftFailsClosed()
        {
            var report = AtlasSynchronizedClipping.Validate(
                Left(Geometry(scale: 0.001d)), Right(), "demo.region");
            Assert.That(Has(report, "CLIP_LEFT_SCALE"), Is.True);
        }

        [Test] public void InternalScaleMismatchOnRightFailsClosed()
        {
            var report = AtlasSynchronizedClipping.Validate(
                Left(), Right(Geometry(scale: 0.001d)), "demo.region");
            Assert.That(Has(report, "CLIP_RIGHT_SCALE"), Is.True);
        }

        [Test] public void CrossPackUnitMismatchFailsClosed()
        {
            var right = AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Shape("demo.rightOne", "demo.region",
                    Geometry(units: AtlasSpatialUnit.Millimeter)),
                Shape("demo.rightTwo", "demo.region",
                    Geometry(units: AtlasSpatialUnit.Millimeter))
            });
            Assert.That(Has(AtlasSynchronizedClipping.Validate(
                Left(), right, "demo.region"), "CLIP_FRAME_MISMATCH"), Is.True);
        }

        [Test] public void CrossPackScaleMismatchFailsClosed()
        {
            var right = AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Shape("demo.rightOne", "demo.region", Geometry(scale: 0.001d)),
                Shape("demo.rightTwo", "demo.region", Geometry(scale: 0.001d))
            });
            Assert.That(Has(AtlasSynchronizedClipping.Validate(
                Left(), right, "demo.region"), "CLIP_FRAME_MISMATCH"), Is.True);
        }

        [Test] public void MissingGeometryIsRefusedAtGraphCreationBeforeClipping()
        {
            // The anatomy graph itself has a fail-closed geometry-units gate.
            // A malformed graph cannot be passed to synchronized clipping.
            Assert.That(() => AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Shape("demo.rightOne", "demo.region", null)
            }), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void EmptyFrameStringFailsClosed()
        {
            var right = AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Shape("demo.rightOne", "demo.region", Geometry(frame: "")),
                Shape("demo.rightTwo", "demo.region", Geometry(frame: ""))
            });
            Assert.That(Has(AtlasSynchronizedClipping.Validate(
                Left(), right, "demo.region"), "CLIP_RIGHT_SCALE"), Is.True);
        }

        [Test] public void UnmatchedOneSidedStructuresAreNotIgnoredByCalibration()
        {
            // The invalid second structure is not an explicitly matched pair,
            // but still participates in clipping, so it must block unsafe output.
            var badLeft = Left(Geometry(scale: .2));
            Assert.That(AtlasSynchronizedClipping.Validate(
                badLeft, Right(), "demo.region").IsValid, Is.False);
        }

        [Test] public void CreatingInvalidSharedSessionThrowsBeforeAnyRendering()
        {
            Assert.That(() => AtlasSynchronizedClipping.Create(
                Left(), Right(Geometry(scale: .2)),
                "demo.region", new AtlasPoint3(0, 0, 0), 5d),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void InvalidSharedRangeIsRejected()
        {
            Assert.That(() => AtlasSynchronizedClipping.Create(
                Left(), Right(), "demo.region",
                new AtlasPoint3(0, 0, 0), double.NaN),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void NullGraphsAreExplicitlyRejected()
        {
            Assert.That(() => AtlasSynchronizedClipping.Validate(
                null, Right(), "demo.region"),
                Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => AtlasSynchronizedClipping.Validate(
                Left(), null, "demo.region"),
                Throws.TypeOf<ArgumentNullException>());
        }

        [TestCase(AtlasClipAxis.X)]
        [TestCase(AtlasClipAxis.Y)]
        [TestCase(AtlasClipAxis.Z)]
        public void AxisSwitchAffectsBothViewsEqually(AtlasClipAxis axis)
        {
            var s = Valid();
            s.SharedPlane.SetAxis(axis);
            s.SharedPlane.SetOffsetNormalized(.25d);
            Assert.That(s.LeftEquation.D, Is.EqualTo(s.RightEquation.D));
            Assert.That(s.LeftEquation.X, Is.EqualTo(s.RightEquation.X));
            Assert.That(s.LeftEquation.Y, Is.EqualTo(s.RightEquation.Y));
            Assert.That(s.LeftEquation.Z, Is.EqualTo(s.RightEquation.Z));
        }

        [Test] public void IndependentStudySessionsNeverShareState()
        {
            var first = Valid();
            var second = Valid();
            first.SharedPlane.SetEnabled(true);
            first.SharedPlane.SetAxis(AtlasClipAxis.Z);
            first.SharedPlane.SetOffsetNormalized(.2);
            Assert.That(second.SharedPlane.Enabled, Is.False);
            Assert.That(second.SharedPlane.Axis, Is.EqualTo(AtlasClipAxis.Y));
            Assert.That(second.SharedPlane.OffsetNormalized, Is.Zero);
        }
    }
}
