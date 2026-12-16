using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Atlas.Core
{
    /// <summary>
    /// Curated, source-backed FIRST region only. FMA concept/atomic FJ element
    /// IDs are from the OFFICIAL BodyParts3D 4.0 PART-OF element table, not
    /// guessed from anatomical English names or OBJ archive filenames.
    /// No anatomical variant is inferred from this reference atlas.
    /// </summary>
    public sealed class AtlasBodyParts3DElement
    {
        public string StructureId { get; }
        public string FmaId { get; }
        public string FJElementId { get; }
        public string EnglishName { get; }
        public string RussianWorkingName { get; }

        public AtlasBodyParts3DElement(string structureId, string fmaId,
            string fjElementId, string englishName, string russianWorkingName)
        {
            StructureId = structureId;
            FmaId = fmaId;
            FJElementId = fjElementId;
            EnglishName = englishName;
            RussianWorkingName = russianWorkingName;
        }
    }

    /// <summary>
    /// Evidence required to take a locally imported source OBJ into a DRAFT
    /// (never clinically approved) Unity Content Pack. Hashes identify local
    /// bytes; they do not prove that the ZIP was fetched from the official site.
    /// </summary>
    public sealed class AtlasBodyParts3DEvidence
    {
        public string StructureId { get; }
        public string FmaId { get; }
        public string ElementId { get; }
        public string AssetPath { get; }
        public string ObjSha256 { get; }
        public AtlasSpatialUnit DeclaredUnit { get; }
        public string CoordinateFrame { get; }
        public double MetersPerUnityUnit { get; }
        public string CalibrationEvidence { get; }

        public AtlasBodyParts3DEvidence(string structureId, string fmaId,
            string elementId, string assetPath, string objSha256,
            AtlasSpatialUnit declaredUnit, string coordinateFrame,
            double metersPerUnityUnit, string calibrationEvidence)
        {
            StructureId = structureId ?? "";
            FmaId = fmaId ?? "";
            ElementId = elementId ?? "";
            AssetPath = assetPath ?? "";
            ObjSha256 = objSha256 ?? "";
            DeclaredUnit = declaredUnit;
            CoordinateFrame = coordinateFrame ?? "";
            MetersPerUnityUnit = metersPerUnityUnit;
            CalibrationEvidence = calibrationEvidence ?? "";
        }
    }

    public static class AtlasBodyParts3DIntakePolicy
    {
        public const string Dataset = "BodyParts3D 4.0 — PART-OF 99% polygon-reduced OBJ";
        public const string ArchiveName = "partof_BP3D_4.0_obj_99.zip";
        public const string ArchiveUrl =
            "https://dbarchive.biosciencedbc.jp/data/bodyparts3d/LATEST/partof_BP3D_4.0_obj_99.zip";
        public const string ElementsUrl =
            "https://dbarchive.biosciencedbc.jp/data/bodyparts3d/LATEST/partof_element_parts.txt";
        public const string LicenseUrl =
            "https://dbarchive.biosciencedbc.jp/en/bodyparts3d/lic.html";
        public const string LicenseNoticeUrl =
            "https://dbarchive.biosciencedbc.jp/update_histories/180";
        public const string License = "CC BY 4.0";
        public const string Attribution =
            "BodyParts3D, © The Database Center for Life Science licensed under CC Attribution 4.0 International";
        public const string PackId = "bodyparts3d.aorta.reference.v1";
        public const string RegionId = "bodyparts3d.aorta.region";

        private static readonly IReadOnlyList<AtlasBodyParts3DElement> firstElements =
            new List<AtlasBodyParts3DElement>
            {
                new AtlasBodyParts3DElement(
                    "bodyparts3d.fma3736", "FMA3736", "FJ3413",
                    "ascending aorta", "Восходящая аорта"),
                new AtlasBodyParts3DElement(
                    "bodyparts3d.fma3768", "FMA3768", "FJ3411",
                    "arch of aorta", "Дуга аорты")
            }.AsReadOnly();

        public static IReadOnlyList<AtlasBodyParts3DElement> FirstRegion =>
            firstElements;

        public static bool IsSha256(string text) =>
            !string.IsNullOrEmpty(text) &&
            Regex.IsMatch(text, @"\A[a-fA-F0-9]{64}\z");

        public static AtlasContentReport Validate(
            string localArchiveSha256, IEnumerable<AtlasBodyParts3DEvidence> rows)
        {
            var issues = new List<AtlasContentIssue>();
            if (!IsSha256(localArchiveSha256))
                Error(issues, "SOURCE_ARCHIVE_HASH", "",
                    "Record SHA256 of the locally obtained OFFICIAL PART-OF 4.0 ZIP.");

            if (rows == null)
            {
                Error(issues, "SOURCE_ENTRIES", "", "Two curated FMA/FJ elements are required.");
                return new AtlasContentReport(issues);
            }
            var byId = new Dictionary<string, AtlasBodyParts3DEvidence>(
                StringComparer.Ordinal);
            foreach (var row in rows)
            {
                if (row == null)
                {
                    Error(issues, "SOURCE_NULL_ENTRY", "", "Null model source row.");
                    continue;
                }
                if (!byId.TryAdd(row.StructureId, row))
                    Error(issues, "SOURCE_DUPLICATE_ID", row.StructureId,
                        "Same source structure appears twice.");
            }

            foreach (var expected in firstElements)
            {
                if (!byId.TryGetValue(expected.StructureId, out var row))
                {
                    Error(issues, "SOURCE_MISSING_ELEMENT", expected.StructureId,
                        "An official FMA-to-FJ element binding is missing.");
                    continue;
                }
                if (row.FmaId != expected.FmaId ||
                    row.ElementId != expected.FJElementId)
                    Error(issues, "SOURCE_WRONG_ID", expected.StructureId,
                        "FMA concept and atomic FJ mesh ID must match the official table.");

                string intended = "FJ" + expected.FJElementId.Substring(2) + ".obj";
                if (row.AssetPath.Length == 0 ||
                    !row.AssetPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                    !row.AssetPath.EndsWith("/" + intended,
                        StringComparison.OrdinalIgnoreCase) ||
                    row.AssetPath.Contains("..") || row.AssetPath.Contains("\\"))
                    Error(issues, "SOURCE_BAD_PATH", expected.StructureId,
                        "Imported OBJ asset must be the exact atomic FJ filename in Assets.");

                if (!IsSha256(row.ObjSha256))
                    Error(issues, "SOURCE_OBJ_HASH", expected.StructureId,
                        "Record and independently verify the imported source OBJ SHA256.");
                if (row.DeclaredUnit == AtlasSpatialUnit.Unknown ||
                    !Enum.IsDefined(typeof(AtlasSpatialUnit), row.DeclaredUnit) ||
                    !AtlasPoint3.Finite(row.MetersPerUnityUnit) ||
                    row.MetersPerUnityUnit <= 0 ||
                    row.MetersPerUnityUnit > 1000)
                    Error(issues, "SOURCE_SCALE", expected.StructureId,
                        "Imported physical unit/positive meters per UNITY unit are required.");

                if (string.IsNullOrWhiteSpace(row.CoordinateFrame) ||
                    row.CoordinateFrame.Trim().Length < 12)
                    Error(issues, "SOURCE_FRAME", expected.StructureId,
                        "Explicitly document the imported world axes, origin and orientation.");
                if (string.IsNullOrWhiteSpace(row.CalibrationEvidence) ||
                    row.CalibrationEvidence.Trim().Length < 24)
                    Error(issues, "SOURCE_SCALE_EVIDENCE", expected.StructureId,
                        "Document how import scaling and orientation were independently checked.");
            }
            // The first anatomical region must be internally coherent for
            // the already implemented synchronized camera/measurement tools.
            AtlasBodyParts3DEvidence reference = null;
            foreach (var expected in firstElements)
            {
                if (!byId.TryGetValue(expected.StructureId, out var item))
                    continue;
                if (reference == null) { reference = item; continue; }
                if (item.DeclaredUnit != reference.DeclaredUnit ||
                    !string.Equals(item.CoordinateFrame, reference.CoordinateFrame,
                        StringComparison.Ordinal) ||
                    !AtlasPoint3.Finite(item.MetersPerUnityUnit) ||
                    !AtlasPoint3.Finite(reference.MetersPerUnityUnit) ||
                    Math.Abs(item.MetersPerUnityUnit -
                        reference.MetersPerUnityUnit) >
                    Math.Max(1e-12, 1e-8 * Math.Max(
                        Math.Abs(item.MetersPerUnityUnit),
                        Math.Abs(reference.MetersPerUnityUnit))))
                    Error(issues, "SOURCE_MIXED_FRAMES", expected.StructureId,
                        "Two elements of the same reference region must share imported world frame, physical scale and units.");
            }
            foreach (var id in byId.Keys)
            {
                bool known = false;
                foreach (var expected in firstElements)
                    if (expected.StructureId == id) { known = true; break; }
                if (!known)
                    Error(issues, "SOURCE_UNEXPECTED_ENTRY", id,
                        "This first-region template is limited to two source-backed elements.");
            }
            return new AtlasContentReport(issues);
        }

        private static void Error(List<AtlasContentIssue> issues,
            string code, string id, string message)
        {
            issues.Add(new AtlasContentIssue(
                AtlasContentSeverity.Error, code, id, message));
        }
    }
}
