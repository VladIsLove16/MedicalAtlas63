using System;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Prepared provenance/rights/unit gating tests. The full suite will be
    /// executed later together in the Unity Editor, as requested by owner.
    /// No test here claims to validate external source licences or anatomy.
    /// </summary>
    public sealed class AtlasModelIntakeValidationTests
    {
        private static AtlasModelIntakeRecord Row(
            string id = "heart.structure1", string name = "Draft placeholder",
            string path = "Assets/External/heart.fbx",
            string title = "Published model", string citation = "Author, 2024",
            string url = "https://example.org/model",
            string license = "CC BY 4.0", string attribution = "Author",
            string date = "2024-01-30", bool rights = true, bool privacy = true,
            string revision = "r1", string method = "Static segmented mesh") =>
            new AtlasModelIntakeRecord(id, name, path, title, citation,
                url, license, attribution, date, rights, privacy,
                revision, method);

        private static AtlasContentReport Check(
            AtlasModelIntakeRecord[] entries = null,
            string intake = "heart.intake.v1", string region = "heart.region",
            AtlasSpatialUnit unit = AtlasSpatialUnit.Millimeter,
            string frame = "Unity RAS, Y up", double scale = 0.001d,
            int schema = 1) =>
            AtlasModelIntakeValidation.Validate(schema, intake, region,
                "Unapproved cardiovascular draft", unit, frame, scale,
                entries ?? new[] { Row() });

        private static bool Has(AtlasContentReport report, string code)
        {
            foreach (var issue in report.Issues)
                if (issue.Code == code) return true;
            return false;
        }

        [Test] public void CompleteHumanDeclaredIntakePassesMetadataPreflight()
        {
            Assert.That(Check().IsValid, Is.True);
        }

        [Test] public void MissingRightsAttestationIsNotIgnored()
        {
            Assert.That(Has(Check(new[] { Row(rights: false) }),
                "INTAKE_RIGHTS"), Is.True);
        }

        [Test] public void MissingPrivacyAttestationIsNotIgnored()
        {
            Assert.That(Has(Check(new[] { Row(privacy: false) }),
                "INTAKE_PRIVACY"), Is.True);
        }

        [Test] public void MissingExactLicenceIsRejected()
        {
            Assert.That(Has(Check(new[] { Row(license: "") }),
                "INTAKE_PROVENANCE"), Is.True);
        }

        [Test] public void MissingCitationAndAttributionAreRejected()
        {
            Assert.That(Has(Check(new[] { Row(citation: "", attribution: "") }),
                "INTAKE_PROVENANCE"), Is.True);
        }

        [Test] public void MissingOrRelativeSourceUrlIsRejected()
        {
            Assert.That(Has(Check(new[] { Row(url: "") }),
                "INTAKE_SOURCE_URL"), Is.True);
            Assert.That(Has(Check(new[] { Row(url: "relative/path") }),
                "INTAKE_SOURCE_URL"), Is.True);
        }

        [Test] public void SourceUrlMustBeHttpOrHttps()
        {
            Assert.That(Has(Check(new[] { Row(url: "file:///patient") }),
                "INTAKE_SOURCE_URL"), Is.True);
            Assert.That(Check(new[] { Row(url: "https://example.org/data") }).IsValid,
                Is.True);
        }

        [Test] public void AuditDateMustHaveIsoFormatAndNotBeFuture()
        {
            Assert.That(Has(Check(new[] { Row(date: "yesterday") }),
                "INTAKE_RIGHTS_DATE"), Is.True);
            Assert.That(Has(Check(new[] { Row(date: "2099-12-01") }),
                "INTAKE_RIGHTS_DATE"), Is.True);
        }

        [Test] public void UnknownPhysicalUnitsAreRejected()
        {
            Assert.That(Has(Check(unit: AtlasSpatialUnit.Unknown),
                "INTAKE_CALIBRATION"), Is.True);
        }

        [Test] public void MissingFrameIsRejected()
        {
            Assert.That(Has(Check(frame: ""), "INTAKE_CALIBRATION"), Is.True);
        }

        [TestCase(0d)]
        [TestCase(-1d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(1001d)]
        public void InvalidPhysicalScaleIsRejected(double scale)
        {
            Assert.That(Has(Check(scale: scale), "INTAKE_CALIBRATION"), Is.True);
        }

        [Test] public void DuplicateStableIdsAreRejected()
        {
            Assert.That(Has(Check(new[] {
                Row(path: "Assets/External/a.fbx"),
                Row(path: "Assets/External/b.fbx")
            }), "INTAKE_DUPLICATE_ID"), Is.True);
        }

        [Test] public void SameSourceAssignedToDifferentEntriesIsRejected()
        {
            Assert.That(Has(Check(new[] {
                Row(id: "heart.one"), Row(id: "heart.two")
            }), "INTAKE_DUPLICATE_MODEL"), Is.True);
        }

        [Test] public void GroupIdCannotBeUsedAsStructureId()
        {
            Assert.That(Has(Check(new[] { Row(id: "heart.region") }),
                "INTAKE_STRUCTURE_ID"), Is.True);
        }

        [Test] public void UnsupportedOrExternalFilePathIsRejected()
        {
            Assert.That(Has(Check(new[] { Row(path: "../../patient.stl") }),
                "INTAKE_MODEL_PATH"), Is.True);
            Assert.That(Has(Check(new[] { Row(path: "Assets/heart.stl") }),
                "INTAKE_MODEL_PATH"), Is.True);
        }

        [Test] public void ValidFormatsSupportFbxObjAndSavedPrefab()
        {
            foreach (var path in new[] {
                "Assets/heart.FBX", "Assets/model.obj", "Assets/prefab.prefab"
            })
                Assert.That(Check(new[] { Row(path: path) }).IsValid, Is.True,
                    "Expected accepted input format: " + path);
        }

        [Test] public void MissingRevisionOrAcquisitionIsRejected()
        {
            Assert.That(Has(Check(new[] { Row(revision: "", method: "") }),
                "INTAKE_REVISION"), Is.True);
        }

        [Test] public void DuplicateOrMissingRowsAreRejected()
        {
            Assert.That(Has(Check(Array.Empty<AtlasModelIntakeRecord>()),
                "INTAKE_COUNT"), Is.True);
            Assert.That(Has(Check(new AtlasModelIntakeRecord[] { null }),
                "INTAKE_NULL_ROW"), Is.True);
        }

        [Test] public void IntakeIdMustBeFilenameSafe()
        {
            Assert.That(Has(Check(intake: "../heart"), "INTAKE_ID"), Is.True);
        }

        [Test] public void SchemaCannotSilentlyUpgrade()
        {
            Assert.That(Has(Check(schema: 99), "INTAKE_SCHEMA"), Is.True);
        }

        [Test] public void ChecksumHelperRecognizesOnlyFullSha256()
        {
            Assert.That(AtlasModelIntakeValidation.IsSha256(
                new string('a', 64)), Is.True);
            Assert.That(AtlasModelIntakeValidation.IsSha256(
                new string('g', 64)), Is.False);
            Assert.That(AtlasModelIntakeValidation.IsSha256("abc"), Is.False);
            Assert.That(AtlasModelIntakeValidation.IsSha256(null), Is.False);
        }
    }
}
