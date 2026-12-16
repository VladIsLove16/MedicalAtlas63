using System;
using System.Collections.Generic;
using System.Globalization;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Prepared only; execution is deferred to the agreed combined Unity pass.
    /// No anatomical, clinical or geometric registration claims in these tests.
    /// </summary>
    public sealed class AtlasInspectionCoreTests
    {
        private static AtlasGeometryMetadata Geometry(
            string frame = "Unity world, Y up", double metersPerUnit = .001,
            AtlasSpatialUnit unit = AtlasSpatialUnit.Millimeter)
        {
            return new AtlasGeometryMetadata(unit, frame, metersPerUnit,
                "Synthetic mesh", "draft-1");
        }

        private static AtlasAnatomyRecord Group(string id, string parent = "")
        {
            return new AtlasAnatomyRecord(id, parent, AtlasAnatomyKind.Group, id,
                "Synthetic grouping", "", AtlasContentReview.Draft,
                "", "", null, null, null);
        }

        private static AtlasAnatomyRecord Shape(string id, string parent,
            AtlasGeometryMetadata geometry = null)
        {
            return new AtlasAnatomyRecord(id, parent, AtlasAnatomyKind.Structure,
                id, "Synthetic geometry only", "", AtlasContentReview.Draft,
                "", "", null, geometry ?? Geometry(), null);
        }

        private static AtlasAnatomyGraph Graph(
            AtlasGeometryMetadata secondGeometry = null)
        {
            return AtlasAnatomyGraph.Create(new[]
            {
                Group("demo.region"),
                Group("demo.sub", "demo.region"),
                Group("demo.other"),
                Shape("demo.anchor", "demo.region"),
                Shape("demo.child", "demo.sub", secondGeometry),
                Shape("demo.outside", "demo.other")
            });
        }

        [Test] public void DeclaredScaleCanBeReadFromValidConsistentMetadata()
        {
            var c = AtlasMeasurementCalibration.ForGraph(Graph());
            Assert.That(c.IsUsable, Is.True);
            Assert.That(c.MetersPerUnityUnit, Is.EqualTo(.001));
            Assert.That(c.DeclaredUnit, Is.EqualTo(AtlasSpatialUnit.Millimeter));
            Assert.That(c.Diagnostic, Does.Contain("not clinically"));
        }

        [Test] public void MismatchedWorldFrameDisablesMeasurements()
        {
            var c = AtlasMeasurementCalibration.ForGraph(Graph(Geometry("LPS")));
            Assert.That(c.IsUsable, Is.False);
            Assert.That(c.Diagnostic, Does.Contain("incompatible"));
        }

        [Test] public void MismatchedAuthoredScaleDisablesMeasurements()
        {
            var c = AtlasMeasurementCalibration.ForGraph(
                Graph(Geometry(metersPerUnit: .002)));
            Assert.That(c.IsUsable, Is.False);
        }

        [Test] public void MismatchedDeclaredUnitDisablesMeasurements()
        {
            var c = AtlasMeasurementCalibration.ForGraph(
                Graph(Geometry(unit: AtlasSpatialUnit.Centimeter)));
            Assert.That(c.IsUsable, Is.False);
        }

        [Test] public void MissingFrameDisablesMeasurements()
        {
            var c = AtlasMeasurementCalibration.ForGraph(Graph(Geometry("")));
            Assert.That(c.IsUsable, Is.False);
        }

        [Test] public void NullGraphIsRejected()
        {
            Assert.That(() => AtlasMeasurementCalibration.ForGraph(null),
                Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => new AtlasMeasurementSession(null),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test] public void TwoValidClickedPointsProduceFiveMillimeters()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            Assert.That(ruler.AddPoint("demo.anchor", new AtlasPoint3(0, 0, 0)),
                Is.False);
            Assert.That(ruler.AddPoint("demo.child", new AtlasPoint3(3, 4, 0)),
                Is.True);
            Assert.That(ruler.LastReading.DistanceMillimeters, Is.EqualTo(5).Within(1e-8));
            Assert.That(ruler.LastReading.DistanceCentimeters, Is.EqualTo(.5).Within(1e-8));
            Assert.That(ruler.LastReading.FirstStructureId, Is.EqualTo("demo.anchor"));
            Assert.That(ruler.LastReading.SecondStructureId, Is.EqualTo("demo.child"));
        }

        [Test] public void SamePositionGivesZeroDistance()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            ruler.AddPoint("demo.anchor", new AtlasPoint3(1, 2, 3));
            ruler.AddPoint("demo.anchor", new AtlasPoint3(1, 2, 3));
            Assert.That(ruler.LastReading.DistanceMeters, Is.Zero);
        }

        [Test] public void InvalidIdDoesNotConsumeFirstPoint()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            ruler.AddPoint("demo.anchor", new AtlasPoint3(1, 2, 3));
            Assert.That(ruler.AddPoint("unknown", new AtlasPoint3(0, 0, 0)),
                Is.False);
            Assert.That(ruler.HasFirstPoint, Is.True);
            Assert.That(ruler.FirstStructureId, Is.EqualTo("demo.anchor"));
            Assert.That(ruler.LastReading, Is.Null);
        }

        [Test] public void NonSelectableGroupCannotBeMeasured()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            Assert.That(ruler.AddPoint("demo.region", new AtlasPoint3(1, 0, 0)),
                Is.False);
            Assert.That(ruler.HasFirstPoint, Is.False);
        }

        [Test] public void UncalibratedGraphRejectsPoint()
        {
            var ruler = new AtlasMeasurementSession(Graph(Geometry("LPS")));
            Assert.That(ruler.AddPoint("demo.anchor", new AtlasPoint3(0, 0, 0)),
                Is.False);
            Assert.That(ruler.HasFirstPoint, Is.False);
        }

        [Test] public void ThirdClickBeginsNewTwoPointMeasurement()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            ruler.AddPoint("demo.anchor", new AtlasPoint3(0, 0, 0));
            ruler.AddPoint("demo.child", new AtlasPoint3(3, 4, 0));
            Assert.That(ruler.AddPoint("demo.outside", new AtlasPoint3(8, 0, 0)),
                Is.False);
            Assert.That(ruler.LastReading, Is.Null);
            Assert.That(ruler.FirstStructureId, Is.EqualTo("demo.outside"));
        }

        [Test] public void ClearResetsMarkersAndReading()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            ruler.AddPoint("demo.anchor", new AtlasPoint3(0, 0, 0));
            ruler.AddPoint("demo.child", new AtlasPoint3(3, 4, 0));
            ruler.Clear();
            Assert.That(ruler.HasFirstPoint, Is.False);
            Assert.That(ruler.FirstStructureId, Is.Null);
            Assert.That(ruler.LastReading, Is.Null);
        }

        [Test] public void NaNInfinityCoordinatesCannotBeEntered()
        {
            Assert.That(() => new AtlasPoint3(double.NaN, 0, 0),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => new AtlasPoint3(0, double.PositiveInfinity, 0),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void OverflowedLargeDistanceIsRefused()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            ruler.AddPoint("demo.anchor", new AtlasPoint3(-1e308, 0, 0));
            Assert.That(() => ruler.AddPoint(
                "demo.child", new AtlasPoint3(1e308, 0, 0)),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(ruler.LastReading, Is.Null);
        }

        [Test] public void DistanceDisplayDoesNotDependOnSystemCulture()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            ruler.AddPoint("demo.anchor", new AtlasPoint3(0, 0, 0));
            ruler.AddPoint("demo.child", new AtlasPoint3(0, 1.2345, 0));
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                Assert.That(ruler.LastReading.FormatMillimeters(2),
                    Is.EqualTo("1.23 mm"));
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Test] public void InvalidDisplayPrecisionIsRejected()
        {
            var ruler = new AtlasMeasurementSession(Graph());
            ruler.AddPoint("demo.anchor", new AtlasPoint3(0, 0, 0));
            ruler.AddPoint("demo.child", new AtlasPoint3(0, 1, 0));
            Assert.That(() => ruler.LastReading.FormatMillimeters(8),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void AllGroupsAndStructuresAreVisibleInitially()
        {
            var layers = new AtlasInspectionLayers(Graph());
            Assert.That(layers.Groups.Count, Is.EqualTo(3));
            Assert.That(layers.CountVisibleStructures(), Is.EqualTo(3));
            Assert.That(layers.IsStructureVisible("demo.child"), Is.True);
        }

        [Test] public void HidingParentGroupAlsoHidesItsNestedChildren()
        {
            var layers = new AtlasInspectionLayers(Graph());
            Assert.That(layers.SetGroupVisible("demo.region", false), Is.True);
            Assert.That(layers.IsStructureVisible("demo.anchor"), Is.False);
            Assert.That(layers.IsStructureVisible("demo.child"), Is.False);
            Assert.That(layers.IsStructureVisible("demo.outside"), Is.True);
        }

        [Test] public void NestedGroupCanBeHiddenWithoutHidingOtherSiblings()
        {
            var layers = new AtlasInspectionLayers(Graph());
            layers.SetGroupVisible("demo.sub", false);
            Assert.That(layers.IsStructureVisible("demo.child"), Is.False);
            Assert.That(layers.IsStructureVisible("demo.anchor"), Is.True);
            Assert.That(layers.CountVisibleStructures(), Is.EqualTo(2));
        }

        [Test] public void IsolatingParentShowsItsNestedChildBranch()
        {
            var layers = new AtlasInspectionLayers(Graph());
            Assert.That(layers.ShowGroupOnly("demo.region"), Is.True);
            Assert.That(layers.IsGroupVisible("demo.sub"), Is.True);
            Assert.That(layers.IsStructureVisible("demo.anchor"), Is.True);
            Assert.That(layers.IsStructureVisible("demo.child"), Is.True);
            Assert.That(layers.IsStructureVisible("demo.outside"), Is.False);
        }

        [Test] public void IsolatingNestedGroupReenablesRequiredParentGroup()
        {
            var layers = new AtlasInspectionLayers(Graph());
            layers.SetGroupVisible("demo.region", false);
            Assert.That(layers.ShowGroupOnly("demo.sub"), Is.True);
            Assert.That(layers.IsGroupVisible("demo.region"), Is.True);
            Assert.That(layers.IsStructureVisible("demo.child"), Is.True);
            Assert.That(layers.IsStructureVisible("demo.anchor"), Is.True);
            // Branch masks apply to groups, not individual structures sharing
            // an ancestor; the parent group's immediate structures stay shown.
            Assert.That(layers.IsStructureVisible("demo.outside"), Is.False);
        }

        [Test] public void UnknownAndStructureIdsCannotBeUsedAsGroupIds()
        {
            var layers = new AtlasInspectionLayers(Graph());
            Assert.That(layers.SetGroupVisible("missing", false), Is.False);
            Assert.That(layers.ShowGroupOnly("demo.anchor"), Is.False);
            Assert.That(layers.CountVisibleStructures(), Is.EqualTo(3));
        }

        [Test] public void ShowAllClearsLayerFilters()
        {
            var layers = new AtlasInspectionLayers(Graph());
            layers.ShowGroupOnly("demo.other");
            Assert.That(layers.CountVisibleStructures(), Is.EqualTo(1));
            layers.ShowAll();
            Assert.That(layers.CountVisibleStructures(), Is.EqualTo(3));
        }

        [Test] public void UnknownStructureIsNeverConsideredVisible()
        {
            var layers = new AtlasInspectionLayers(Graph());
            Assert.That(layers.IsStructureVisible("unknown"), Is.False);
            Assert.That(layers.IsStructureVisible("demo.region"), Is.False);
        }

        [Test] public void InspectionNeverMutatesAnatomicalMetadata()
        {
            var graph = Graph();
            var before = graph.Find("demo.child").Geometry.MetersPerUnityUnit;
            var layers = new AtlasInspectionLayers(graph);
            layers.ShowGroupOnly("demo.other");
            var measurement = new AtlasMeasurementSession(graph);
            measurement.AddPoint("demo.anchor", new AtlasPoint3(0, 0, 0));
            Assert.That(graph.Find("demo.child").Geometry.MetersPerUnityUnit,
                Is.EqualTo(before));
            Assert.That(graph.Find("demo.anchor"), Is.Not.Null);
        }
    }
}
