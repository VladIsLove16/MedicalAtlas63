using System;
using System.Collections.Generic;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Pure EditMode test definitions for the first 2-element cardiovascular
    /// source intake. Do NOT run until the agreed consolidated test pass.
    /// These tests check bookkeeping, not a medical review or license audit.
    /// </summary>
    public sealed class AtlasBodyParts3DIntakeTests
    {
        private const string ArchiveSha =
            "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        private const string ObjectSha =
            "abc123abc123abc123abc123abc123abc123abc123abc123abc123abc123abcd";

        private static AtlasBodyParts3DEvidence Evidence(
            int index,
            string stableId = null, string fma = null, string element = null,
            string path = null, string sha = null,
            AtlasSpatialUnit units = AtlasSpatialUnit.Millimeter,
            string frame = "Unity world Y-up, origin documented from imported OBJ",
            double scale = 0.001d,
            string calibration = "Imported mesh scaling verified against an external reference.")
        {
            var expected = AtlasBodyParts3DIntakePolicy.FirstRegion[index];
            return new AtlasBodyParts3DEvidence(
                stableId ?? expected.StructureId,
                fma ?? expected.FmaId,
                element ?? expected.FJElementId,
                path ?? ("Assets/Atlas/Content/MedicalImports/BodyParts3D_4_PARTOF/" +
                    expected.FJElementId + ".obj"),
                sha ?? ObjectSha, units, frame, scale, calibration);
        }

        private static AtlasContentReport Report(
            string archiveSha = ArchiveSha,
            params AtlasBodyParts3DEvidence[] rows)
        {
            if (rows.Length == 0) rows = new[] { Evidence(0), Evidence(1) };
            return AtlasBodyParts3DIntakePolicy.Validate(archiveSha, rows);
        }

        private static bool Has(AtlasContentReport report, string code)
        {
            foreach (var issue in report.Issues)
                if (issue.Code == code) return true;
            return false;
        }

        [Test] public void OfficialElementMappingUsesDocumentedAtomicFJIds()
        {
            var items = AtlasBodyParts3DIntakePolicy.FirstRegion;
            Assert.That(items.Count, Is.EqualTo(2));
            Assert.That(items[0].FmaId, Is.EqualTo("FMA3736"));
            Assert.That(items[0].FJElementId, Is.EqualTo("FJ3413"));
            Assert.That(items[1].FmaId, Is.EqualTo("FMA3768"));
            Assert.That(items[1].FJElementId, Is.EqualTo("FJ3411"));
        }

        [Test] public void SourceLicenseAndAttributionAreExplicit()
        {
            Assert.That(AtlasBodyParts3DIntakePolicy.License, Is.EqualTo("CC BY 4.0"));
            Assert.That(AtlasBodyParts3DIntakePolicy.Attribution,
                Does.Contain("Database Center for Life Science"));
            Assert.That(AtlasBodyParts3DIntakePolicy.LicenseUrl,
                Does.Contain("dbarchive.biosciencedbc.jp"));
            Assert.That(AtlasBodyParts3DIntakePolicy.LicenseNoticeUrl,
                Does.Contain("180"));
        }

        [Test] public void CompleteAuthorRecordedManifestCanPassMetadataGate()
        {
            Assert.That(Report().IsValid, Is.True);
        }

        [Test] public void MissingArchiveHashFailsClosed()
        {
            Assert.That(Has(Report(""), "SOURCE_ARCHIVE_HASH"), Is.True);
        }

        [Test] public void InvalidArchiveHashFailsClosed()
        {
            Assert.That(Has(Report("not-sha256"), "SOURCE_ARCHIVE_HASH"), Is.True);
        }

        [Test] public void MalformedObjHashFailsClosed()
        {
            Assert.That(Has(Report(ArchiveSha, Evidence(0, sha: "xyz"), Evidence(1)),
                "SOURCE_OBJ_HASH"), Is.True);
        }

        [Test] public void MissingElementCannotBeSilentlyDropped()
        {
            Assert.That(Has(Report(ArchiveSha, Evidence(0)),
                "SOURCE_MISSING_ELEMENT"), Is.True);
        }

        [Test] public void NullRowIsReported()
        {
            Assert.That(Has(Report(ArchiveSha, Evidence(0), null, Evidence(1)),
                "SOURCE_NULL_ENTRY"), Is.True);
        }

        [Test] public void EntirelyMissingEntrySetFailsClosed()
        {
            Assert.That(Has(AtlasBodyParts3DIntakePolicy.Validate(
                ArchiveSha, null), "SOURCE_ENTRIES"), Is.True);
        }

        [Test] public void DuplicateStableIdCannotBeAccepted()
        {
            Assert.That(Has(Report(ArchiveSha, Evidence(0), Evidence(0),
                Evidence(1)), "SOURCE_DUPLICATE_ID"), Is.True);
        }

        [Test] public void SourceFileBelongingToDifferentFmaIdIsRejected()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, fma: "FMA3768"), Evidence(1)),
                "SOURCE_WRONG_ID"), Is.True);
        }

        [Test] public void WrongAtomicMeshIdIsRejected()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, element: "FJ3411"), Evidence(1)),
                "SOURCE_WRONG_ID"), Is.True);
        }

        [Test] public void WrongObjFilenameCannotImpersonateArchSegment()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, path: "Assets/MedicalImports/FJ9999.obj"), Evidence(1)),
                "SOURCE_BAD_PATH"), Is.True);
        }

        [Test] public void PathTraversalIsRejected()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, path: "Assets/Outside/../FJ3413.obj"), Evidence(1)),
                "SOURCE_BAD_PATH"), Is.True);
        }

        [Test] public void AbsoluteOrBackslashPathsAreRejected()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, path: "C:\\unsafe\\FJ3413.obj"), Evidence(1)),
                "SOURCE_BAD_PATH"), Is.True);
        }

        [Test] public void MissingExplicitPhysicalUnitsAreRejected()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, units: AtlasSpatialUnit.Unknown), Evidence(1)),
                "SOURCE_SCALE"), Is.True);
        }

        [Test] public void ZeroAndNonfiniteScalingAreRejected()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, scale: 0), Evidence(1)), "SOURCE_SCALE"), Is.True);
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, scale: double.NaN), Evidence(1)),
                "SOURCE_SCALE"), Is.True);
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, scale: double.PositiveInfinity), Evidence(1)),
                "SOURCE_SCALE"), Is.True);
        }

        [Test] public void UndocumentedWorldAxesAndOriginAreRejected()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, frame: ""), Evidence(1)),
                "SOURCE_FRAME"), Is.True);
        }

        [Test] public void EmptyCalibrationEvidenceIsRejected()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, calibration: ""), Evidence(1)),
                "SOURCE_SCALE_EVIDENCE"), Is.True);
        }

        [Test] public void DifferentCoordinateFramesCannotShareOneRegion()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, frame: "World Y-up, origin at model"), Evidence(1)),
                "SOURCE_MIXED_FRAMES"), Is.True);
        }

        [Test] public void DifferentPhysicalScalesCannotShareOneRegion()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, scale: .001d), Evidence(1, scale: .002d)),
                "SOURCE_MIXED_FRAMES"), Is.True);
        }

        [Test] public void DifferentDeclaredUnitsCannotShareOneRegion()
        {
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0, units: AtlasSpatialUnit.Centimeter), Evidence(1)),
                "SOURCE_MIXED_FRAMES"), Is.True);
        }

        [Test] public void UnknownExtraFmaElementIsBlockedForFirstCuratedRegion()
        {
            var extra = new AtlasBodyParts3DEvidence(
                "other", "FMA9999", "FJ9999",
                "Assets/MedicalImports/FJ9999.obj", ObjectSha,
                AtlasSpatialUnit.Millimeter,
                "Unity world Y-up origin documented", .001d,
                "External scale verified in reference OBJ.");
            Assert.That(Has(Report(ArchiveSha,
                Evidence(0), Evidence(1), extra),
                "SOURCE_UNEXPECTED_ENTRY"), Is.True);
        }

        [Test] public void SourceRowsHaveNoAutoApprovalFlagOrDiagnosis()
        {
            Assert.That(typeof(AtlasBodyParts3DEvidence)
                .GetProperty("Reviewer"), Is.Null);
            Assert.That(typeof(AtlasBodyParts3DEvidence)
                .GetProperty("ClinicallyApproved"), Is.Null);
            Assert.That(AtlasBodyParts3DIntakePolicy.PackId,
                Does.Contain("reference"));
        }
    }
}
