using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Atlas.Content;
using Atlas.Core;
using UnityEditor;
using UnityEngine;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Read-only evaluation and non-overwriting provenance report export.
    /// A low residual is NOT proof of clinical or anatomical validity.
    /// </summary>
    public static class AtlasRegistrationAuditEditor
    {
        private const string ReportsFolder =
            "Assets/Atlas/Content/RegistrationReports";

        [MenuItem("Tools/Medical Atlas/Content/Evaluate Selected Registration Audit")]
        public static void Evaluate()
        {
            var asset = Selection.activeObject as AtlasRegistrationAuditAsset;
            if (asset == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a Registration Audit (Draft) asset.", "OK");
                return;
            }
            try
            {
                var audit = asset.Evaluate();
                Debug.Log(FormatSummary(asset, audit), asset);
            }
            catch (Exception ex)
            {
                Debug.LogError("Atlas registration evaluation rejected: " +
                    ex.GetType().Name + ": " + ex.Message, asset);
            }
        }

        [MenuItem("Tools/Medical Atlas/Content/Export Selected Registration Audit Report")]
        public static void ExportReport()
        {
            var asset = Selection.activeObject as AtlasRegistrationAuditAsset;
            if (asset == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a Registration Audit (Draft) asset.", "OK");
                return;
            }
            if (!Regex.IsMatch(asset.AuditId ?? "",
                @"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$"))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Set a stable filename-safe Audit ID before export.", "OK");
                return;
            }
            AtlasRegistrationAudit audit;
            try { audit = asset.Evaluate(); }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Registration audit is invalid:\n" + ex.Message, "OK");
                return;
            }

            var target = ReportsFolder + "/" + asset.AuditId + ".md";
            if (AssetDatabase.LoadMainAssetAtPath(target) != null ||
                File.Exists(Path.GetFullPath(
                    Path.Combine(Application.dataPath, "..", target))))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Report already exists and will NOT be overwritten:\n" +
                    target, "OK");
                return;
            }
            if (!AssetDatabase.IsValidFolder(ReportsFolder))
                AssetDatabase.CreateFolder("Assets/Atlas/Content",
                    "RegistrationReports");

            var report = new StringBuilder();
            report.AppendLine("# Manual landmark registration assessment — DRAFT");
            report.AppendLine();
            report.AppendLine("Audit ID: " + asset.AuditId);
            report.AppendLine("Study: " + asset.Study.StudyId);
            report.AppendLine("Left pack: " + asset.Study.LeftPack.PackId);
            report.AppendLine("Right pack: " + asset.Study.RightPack.PackId);
            report.AppendLine("Generated UTC: " +
                DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ",
                    System.Globalization.CultureInfo.InvariantCulture));
            report.AppendLine();
            report.AppendLine("**Technical residual only. NOT an anatomical registration approval.**");
            report.AppendLine("No automatic fit, clinical validation, independent held-out " +
                "validation or expert approval has been performed.");
            report.AppendLine();
            report.AppendLine("Author's protocol:");
            report.AppendLine(asset.Protocol);
            report.AppendLine();
            report.AppendLine("Author/reviewer notes:");
            report.AppendLine(asset.ReviewerNotes);
            report.AppendLine();
            var q = asset.RightToLeftRotation;
            var t = asset.RightToLeftTranslation;
            report.AppendLine("Right-to-left quaternion (x,y,z,w): " +
                F(q.x) + ", " + F(q.y) + ", " + F(q.z) + ", " + F(q.w));
            report.AppendLine("Right-to-left translation (Unity world units): " +
                F(t.x) + ", " + F(t.y) + ", " + F(t.z));
            report.AppendLine();
            report.AppendLine("Landmarks: " + audit.Count);
            report.AppendLine("RMS residual (mm, author-declared scale): " +
                F(audit.RootMeanSquareMillimeters));
            report.AppendLine("Maximum residual (mm): " +
                F(audit.MaximumMillimeters));
            report.AppendLine("Declared technical tolerance (mm): " +
                F(audit.ToleranceMillimeters));
            report.AppendLine("All within declared tolerance: " +
                (audit.WithinDeclaredTolerance ? "YES" : "NO"));
            report.AppendLine();
            report.AppendLine("| Landmark | Left structure | Right structure | Residual (mm) | Method |");
            report.AppendLine("|---|---|---|---:|---|");
            for (int i = 0; i < audit.Count; i++)
            {
                var row = asset.Landmarks[i];
                var reading = audit.Residuals[i];
                report.AppendLine("| " + Safe(row.label) + " | " +
                    Safe(row.leftStructureId) + " | " +
                    Safe(row.rightStructureId) + " | " +
                    F(reading.Millimeters) + " | " +
                    Safe(row.methodNote) + " |");
            }
            report.AppendLine();
            report.AppendLine("Limitations: matching labels and low training-point " +
                "residuals do not prove correspondence, mesh registration, " +
                "accuracy elsewhere on the organs, or true anatomy. " +
                "Use independent expert-selected validation points and " +
                "a spatial scale reference before research claims.");

            var full = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", target));
            File.WriteAllText(full, report.ToString(), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(target);
            Debug.Log("Medical Atlas: new DRAFT registration audit report: " +
                target + ". No geometry or content approval changed.", asset);
        }

        private static string FormatSummary(
            AtlasRegistrationAuditAsset asset, AtlasRegistrationAudit result) =>
            "Medical Atlas registration technical audit " + asset.AuditId +
            ": " + result.Count + " landmarks, RMS=" +
            F(result.RootMeanSquareMillimeters) + " mm, max=" +
            F(result.MaximumMillimeters) + " mm, author-tolerance=" +
            F(result.ToleranceMillimeters) + " mm, all-within=" +
            result.WithinDeclaredTolerance + ". NO medical approval inferred.";

        private static string F(double value) =>
            value.ToString("G9",
                System.Globalization.CultureInfo.InvariantCulture);

        private static string Safe(string value) =>
            (value ?? "").Replace("|", "\\|").Replace("\r", " ")
                .Replace("\n", " ");
    }
}
