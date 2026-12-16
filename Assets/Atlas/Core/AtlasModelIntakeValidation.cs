using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Atlas.Core
{
    /// <summary>
    /// Human-entered provenance for a single imported visual mesh. The fields
    /// are evidence CLAIMS until a human checks the original publication.
    /// No licence, medical approval, registration or de-identification is
    /// automatically inferred from an URL, an image or an STL/FBX filename.
    /// </summary>
    public sealed class AtlasModelIntakeRecord
    {
        public string StructureId { get; }
        public string DisplayName { get; }
        public string ModelAssetPath { get; }
        public string SourceTitle { get; }
        public string Citation { get; }
        public string SourceUrl { get; }
        public string LicenseText { get; }
        public string Attribution { get; }
        public string LicenseCheckedDate { get; }
        public bool ReuseRightsAttested { get; }
        public bool NoPatientDataAttested { get; }
        public string ModelRevision { get; }
        public string AcquisitionMethod { get; }

        public AtlasModelIntakeRecord(string structureId, string displayName,
            string modelAssetPath, string sourceTitle, string citation,
            string sourceUrl, string licenseText, string attribution,
            string licenseCheckedDate, bool reuseRightsAttested,
            bool noPatientDataAttested, string modelRevision,
            string acquisitionMethod)
        {
            StructureId = structureId ?? "";
            DisplayName = displayName ?? "";
            ModelAssetPath = modelAssetPath ?? "";
            SourceTitle = sourceTitle ?? "";
            Citation = citation ?? "";
            SourceUrl = sourceUrl ?? "";
            LicenseText = licenseText ?? "";
            Attribution = attribution ?? "";
            LicenseCheckedDate = licenseCheckedDate ?? "";
            ReuseRightsAttested = reuseRightsAttested;
            NoPatientDataAttested = noPatientDataAttested;
            ModelRevision = modelRevision ?? "";
            AcquisitionMethod = acquisitionMethod ?? "";
        }
    }

    /// <summary>
    /// Source intake gate for the first cardiovascular region. It validates
    /// metadata BEFORE an Editor tool creates any Assets. It deliberately does
    /// not mark content Approved or certify a medical or legal judgement.
    /// Does not use UnityEngine.
    /// </summary>
    public static class AtlasModelIntakeValidation
    {
        public const int CurrentSchema = 1;
        public const int MaxStructures = 80;
        private static readonly Regex Identifier =
            new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$");
        private static readonly Regex Sha256 =
            new Regex(@"^[A-Fa-f0-9]{64}$");

        public static AtlasContentReport Validate(int schemaVersion,
            string intakeId, string regionId, string regionName,
            AtlasSpatialUnit unit, string coordinateFrame,
            double metersPerUnityUnit, IEnumerable<AtlasModelIntakeRecord> rows)
        {
            var issues = new List<AtlasContentIssue>();
            if (schemaVersion != CurrentSchema)
                Error(issues, "INTAKE_SCHEMA", "", "Unknown content intake schema.");
            if (!ValidId(intakeId))
                Error(issues, "INTAKE_ID", "", "A stable ASCII intake ID is required.");
            if (!ValidId(regionId))
                Error(issues, "INTAKE_REGION_ID", "", "A stable group ID is required.");
            if (string.IsNullOrWhiteSpace(regionName))
                Error(issues, "INTAKE_REGION_NAME", regionId,
                    "Region title must be entered by the author.");
            if (unit == AtlasSpatialUnit.Unknown ||
                !Enum.IsDefined(typeof(AtlasSpatialUnit), unit) ||
                string.IsNullOrWhiteSpace(coordinateFrame) ||
                !Finite(metersPerUnityUnit) || metersPerUnityUnit <= 0 ||
                metersPerUnityUnit > 1000)
                Error(issues, "INTAKE_CALIBRATION", regionId,
                    "Explicit source unit, world frame and verified positive scale are required.");

            if (rows == null)
            {
                Error(issues, "INTAKE_NO_ROWS", "", "An intake needs source models.");
                return new AtlasContentReport(issues);
            }
            var entries = new List<AtlasModelIntakeRecord>(rows);
            if (entries.Count == 0 || entries.Count > MaxStructures)
                Error(issues, "INTAKE_COUNT", "",
                    "An intake must contain 1.." + MaxStructures + " structures.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var assets = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < entries.Count; i++)
            {
                var item = entries[i];
                if (item == null)
                {
                    Error(issues, "INTAKE_NULL_ROW", "",
                        "A model row must not be null.");
                    continue;
                }
                var id = item.StructureId;
                if (!ValidId(id) || id == regionId)
                    Error(issues, "INTAKE_STRUCTURE_ID", id,
                        "A stable, region-distinct structure ID is required.");
                if (!ids.Add(id))
                    Error(issues, "INTAKE_DUPLICATE_ID", id,
                        "Structure identifiers must be unique.");
                if (string.IsNullOrWhiteSpace(item.DisplayName))
                    Error(issues, "INTAKE_NAME", id, "Structure title is missing.");
                var path = item.ModelAssetPath;
                if (string.IsNullOrEmpty(path) ||
                    !path.StartsWith("Assets/", StringComparison.Ordinal) ||
                    path.Contains("..") || path.Contains("\\") ||
                    !(path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ||
                      path.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) ||
                      path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)))
                    Error(issues, "INTAKE_MODEL_PATH", id,
                        "Use an imported Unity FBX, OBJ or Prefab inside Assets/.");
                if (!assets.Add(path))
                    Error(issues, "INTAKE_DUPLICATE_MODEL", id,
                        "One model cannot be used for two distinct structure IDs.");
                if (string.IsNullOrWhiteSpace(item.SourceTitle) ||
                    string.IsNullOrWhiteSpace(item.Citation) ||
                    string.IsNullOrWhiteSpace(item.LicenseText) ||
                    string.IsNullOrWhiteSpace(item.Attribution))
                    Error(issues, "INTAKE_PROVENANCE", id,
                        "Exact title, citation, licence and attribution are required.");
                if (!Uri.TryCreate(item.SourceUrl, UriKind.Absolute, out var url) ||
                    (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
                    Error(issues, "INTAKE_SOURCE_URL", id,
                        "Source record must contain an absolute http(s) URL.");
                if (!DateTime.TryParseExact(item.LicenseCheckedDate, "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var date) ||
                    date.Date > DateTime.UtcNow.Date)
                    Error(issues, "INTAKE_RIGHTS_DATE", id,
                        "Enter an actual completed licence-review date (yyyy-MM-dd).");
                if (!item.ReuseRightsAttested)
                    Error(issues, "INTAKE_RIGHTS", id,
                        "A human must confirm that this use and redistribution is allowed.");
                if (!item.NoPatientDataAttested)
                    Error(issues, "INTAKE_PRIVACY", id,
                        "A human must confirm this input contains no patient identifiers.");
                if (string.IsNullOrWhiteSpace(item.ModelRevision) ||
                    string.IsNullOrWhiteSpace(item.AcquisitionMethod))
                    Error(issues, "INTAKE_REVISION", id,
                        "Describe source mesh revision and acquisition/derivation.");
            }
            return new AtlasContentReport(issues);
        }

        public static bool IsSha256(string value) =>
            !string.IsNullOrEmpty(value) && Sha256.IsMatch(value);

        private static bool ValidId(string value) =>
            !string.IsNullOrEmpty(value) && Identifier.IsMatch(value);

        private static bool Finite(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value);

        private static void Error(List<AtlasContentIssue> errors,
            string code, string id, string message) =>
            errors.Add(new AtlasContentIssue(
                AtlasContentSeverity.Error, code, id, message));
    }
}
