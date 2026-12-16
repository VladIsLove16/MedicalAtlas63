using System;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Prepared for the one combined Unity 6.3 EditMode acceptance run.
    /// No tests in this fixture were executed during implementation.
    /// </summary>
    public sealed class AtlasClippingCoreTests
    {
        private static AtlasClippingSession Session(double range = 10d,
            double cx = 0d, double cy = 0d, double cz = 0d) =>
            new AtlasClippingSession(new AtlasPoint3(cx, cy, cz), range);

        [Test] public void DefaultPlaneIsYAtSceneCenterAndIsDisabled()
        {
            var s = Session();
            Assert.That(s.Axis, Is.EqualTo(AtlasClipAxis.Y));
            Assert.That(s.OffsetNormalized, Is.Zero);
            Assert.That(s.Inverted, Is.False);
            Assert.That(s.Enabled, Is.False);
            Assert.That(s.Equation().X, Is.Zero);
            Assert.That(s.Equation().Y, Is.EqualTo(1d));
            Assert.That(s.Equation().D, Is.Zero);
        }

        [Test] public void DisabledPlaneNeverRemovesGeometry()
        {
            var s = Session();
            Assert.That(s.Keeps(new AtlasPoint3(0, -10000, 0)), Is.True);
            Assert.That(s.Keeps(new AtlasPoint3(0, 10000, 0)), Is.True);
        }

        [Test] public void DefaultPlaneKeepsPositiveY()
        {
            var s = Session();
            s.SetEnabled(true);
            Assert.That(s.Keeps(new AtlasPoint3(0, 1, 0)), Is.True);
            Assert.That(s.Keeps(new AtlasPoint3(0, -1, 0)), Is.False);
        }

        [Test] public void PointsExactlyOnPlaneAreKept()
        {
            var s = Session();
            s.SetEnabled(true);
            Assert.That(s.Keeps(new AtlasPoint3(8, 0, 9)), Is.True);
            Assert.That(s.Equation().SignedDistance(
                new AtlasPoint3(8, 0, 9)), Is.Zero);
        }

        [Test] public void XAxisUsesFirstCoordinateOnly()
        {
            var s = Session();
            s.SetAxis(AtlasClipAxis.X);
            s.SetEnabled(true);
            Assert.That(s.Keeps(new AtlasPoint3(1, -999, -999)), Is.True);
            Assert.That(s.Keeps(new AtlasPoint3(-1, 999, 999)), Is.False);
            Assert.That(s.Equation().X, Is.EqualTo(1d));
        }

        [Test] public void ZAxisUsesThirdCoordinateOnly()
        {
            var s = Session();
            s.SetAxis(AtlasClipAxis.Z);
            s.SetEnabled(true);
            Assert.That(s.Keeps(new AtlasPoint3(-9, -9, 1)), Is.True);
            Assert.That(s.Keeps(new AtlasPoint3(9, 9, -1)), Is.False);
            Assert.That(s.Equation().Z, Is.EqualTo(1d));
        }

        [Test] public void OffsetPositiveMovesPlaneAlongSelectedAxis()
        {
            var s = Session(10d);
            s.SetOffsetNormalized(0.5d);
            s.SetEnabled(true);
            Assert.That(s.OffsetUnityUnits, Is.EqualTo(5d));
            Assert.That(s.Keeps(new AtlasPoint3(0, 4.999d, 0)), Is.False);
            Assert.That(s.Keeps(new AtlasPoint3(0, 5d, 0)), Is.True);
            Assert.That(s.Equation().D, Is.EqualTo(-5d));
        }

        [Test] public void NegativeOffsetMovesPlaneBackwards()
        {
            var s = Session();
            s.SetOffsetNormalized(-0.2d);
            s.SetEnabled(true);
            Assert.That(s.Keeps(new AtlasPoint3(0, -2.01, 0)), Is.False);
            Assert.That(s.Keeps(new AtlasPoint3(0, -2d, 0)), Is.True);
        }

        [Test] public void OffsetIncludesNonzeroWorldCenter()
        {
            var s = Session(10d, 20d, 50d, 30d);
            s.SetOffsetNormalized(.25d);
            s.SetEnabled(true);
            Assert.That(s.PlaneCenter().Y, Is.EqualTo(52.5d));
            Assert.That(s.Equation().D, Is.EqualTo(-52.5d));
            Assert.That(s.Keeps(new AtlasPoint3(20, 52.4d, 30)), Is.False);
        }

        [Test] public void ChangingAxisKeepsNormalizedOffset()
        {
            var s = Session(8d, 10d, 20d, 30d);
            s.SetOffsetNormalized(.5d);
            s.SetAxis(AtlasClipAxis.X);
            Assert.That(s.PlaneCenter().X, Is.EqualTo(14d));
            Assert.That(s.PlaneCenter().Y, Is.EqualTo(20d));
            s.SetAxis(AtlasClipAxis.Z);
            Assert.That(s.PlaneCenter().Z, Is.EqualTo(34d));
            Assert.That(s.OffsetNormalized, Is.EqualTo(.5d));
        }

        [Test] public void FlippingReversesVisibleHalfspaceWithoutMovingThePlane()
        {
            var s = Session(10d, 0d, 3d, 0d);
            s.SetOffsetNormalized(.4d);
            s.SetEnabled(true);
            var position = s.PlaneCenter();
            var before = s.Equation();
            Assert.That(s.Keeps(new AtlasPoint3(0d, 8d, 0d)), Is.True);
            Assert.That(s.Keeps(new AtlasPoint3(0d, 6d, 0d)), Is.False);
            s.Flip();
            Assert.That(s.PlaneCenter().Y, Is.EqualTo(position.Y));
            Assert.That(s.Equation().D, Is.EqualTo(-before.D));
            Assert.That(s.Keeps(new AtlasPoint3(0d, 8d, 0d)), Is.False);
            Assert.That(s.Keeps(new AtlasPoint3(0d, 6d, 0d)), Is.True);
        }

        [Test] public void FlippingTwiceRestoresOriginalEquation()
        {
            var s = Session();
            s.SetAxis(AtlasClipAxis.Z);
            var initial = s.Equation();
            s.Flip();
            s.Flip();
            Assert.That(s.Equation().Z, Is.EqualTo(initial.Z));
            Assert.That(s.Equation().D, Is.EqualTo(initial.D));
            Assert.That(s.Inverted, Is.False);
        }

        [Test] public void ResetRestoresFullViewAndDefaultAxis()
        {
            var s = Session();
            s.SetEnabled(true);
            s.SetAxis(AtlasClipAxis.X);
            s.SetOffsetNormalized(.75d);
            s.Flip();
            s.Reset();
            Assert.That(s.Enabled, Is.False);
            Assert.That(s.Axis, Is.EqualTo(AtlasClipAxis.Y));
            Assert.That(s.Inverted, Is.False);
            Assert.That(s.OffsetNormalized, Is.Zero);
            Assert.That(s.Keeps(new AtlasPoint3(-999, -999, -999)), Is.True);
        }

        [Test] public void ReEnablingRetainsPreviousPlanePosition()
        {
            var s = Session();
            s.SetOffsetNormalized(.75d);
            s.SetEnabled(true);
            s.SetEnabled(false);
            s.SetEnabled(true);
            Assert.That(s.OffsetNormalized, Is.EqualTo(.75d));
            Assert.That(s.Keeps(new AtlasPoint3(0d, 0d, 0d)), Is.False);
        }

        [Test] public void OffsetMinusOneAndPlusOneAreValid()
        {
            var s = Session();
            Assert.DoesNotThrow(() => s.SetOffsetNormalized(-1d));
            Assert.That(s.OffsetNormalized, Is.EqualTo(-1d));
            Assert.DoesNotThrow(() => s.SetOffsetNormalized(1d));
            Assert.That(s.OffsetNormalized, Is.EqualTo(1d));
        }

        [TestCase(-1.00001d)]
        [TestCase(1.00001d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        public void InvalidOffsetsCannotBeSet(double value)
        {
            var s = Session();
            Assert.That(() => s.SetOffsetNormalized(value),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(s.OffsetNormalized, Is.Zero);
        }

        [TestCase(0d)]
        [TestCase(-1d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(1e10d)]
        public void InvalidSceneControlRangesAreRejected(double value)
        {
            Assert.That(() => Session(value),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void InvalidAxisIsRejectedWithoutChangingPreviousAxis()
        {
            var s = Session();
            Assert.That(() => s.SetAxis((AtlasClipAxis)999),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(s.Axis, Is.EqualTo(AtlasClipAxis.Y));
        }

        [Test] public void NonfiniteWorldCoordinatesCannotBeCreated()
        {
            Assert.That(() => new AtlasPoint3(double.NaN, 0d, 0d),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => new AtlasPoint3(0d, double.PositiveInfinity, 0d),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void NonfiniteCoefficientsCannotBeUsedInPlaneEquation()
        {
            Assert.That(() => new AtlasClipPlaneEquation(
                0d, 1d, 0d, double.NaN),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void OrthogonalCoordinatesDoNotChangeSignedDistance()
        {
            var s = Session();
            s.SetAxis(AtlasClipAxis.X);
            var plane = s.Equation();
            Assert.That(plane.SignedDistance(
                new AtlasPoint3(5d, 7d, -9d)), Is.EqualTo(5d));
            Assert.That(plane.SignedDistance(
                new AtlasPoint3(5d, 70d, 90d)), Is.EqualTo(5d));
        }

        [Test] public void ShaderHalfspaceConventionMatchesCoreEquation()
        {
            var s = Session(12d, 5d, -7d, 9d);
            s.SetAxis(AtlasClipAxis.Z);
            s.SetOffsetNormalized(.25d);
            s.Flip();
            var equation = s.Equation();
            var p = new AtlasPoint3(3d, 2d, 11d);
            var shaderDot = equation.X * p.X + equation.Y * p.Y +
                equation.Z * p.Z + equation.D;
            Assert.That(equation.SignedDistance(p), Is.EqualTo(shaderDot));
            Assert.That(equation.Keeps(p), Is.EqualTo(shaderDot >= 0d));
        }

        [Test] public void IndependentSessionsDoNotShareMutableState()
        {
            var first = Session();
            var second = Session();
            first.SetAxis(AtlasClipAxis.X);
            first.SetOffsetNormalized(.8d);
            first.Flip();
            first.SetEnabled(true);
            Assert.That(second.Axis, Is.EqualTo(AtlasClipAxis.Y));
            Assert.That(second.OffsetNormalized, Is.Zero);
            Assert.That(second.Inverted, Is.False);
            Assert.That(second.Enabled, Is.False);
        }
    }
}
