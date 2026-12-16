using System;
using System.Collections.Generic;
using Atlas.Content;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEngine;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Checks BOTH the pure metadata graph and the actual saved Unity prefab bindings.
    /// All checks are non-mutating. Approval metadata alone is never a clinical review.
    /// </summary>
    public static class AtlasContentValidation
    {
        public static IReadOnlyList<string> Check(AtlasAnatomyPack pack)
        {
            var result = new List<string>();
            if (pack == null)
            {
                result.Add("ERROR NULL_PACK: Select an AnatomyPack asset.");
                return result;
            }
            if (pack.SchemaVersion != AtlasAnatomyPack.CurrentSchema)
                result.Add("ERROR SCHEMA: Unsupported content schema " + pack.SchemaVersion);
            if (string.IsNullOrWhiteSpace(pack.PackId) || pack.PackId.Length > 80 ||
                !System.Text.RegularExpressions.Regex.IsMatch(pack.PackId,
                    "^[a-zA-Z0-9][a-zA-Z0-9._-]*$"))
                result.Add("ERROR PACK_ID: Use a stable 1..80 character ASCII ID " +
                    "(letters, digits, dots, hyphens, underscores).");

            var report = pack.Validate();
            foreach (var issue in report.Issues)
                result.Add(issue.Severity == AtlasContentSeverity.Error
                    ? "ERROR " + issue.Code + " [" + issue.StructureId + "]: " + issue.Message
                    : "WARNING " + issue.Code + " [" + issue.StructureId + "]: " + issue.Message);

            var seen = new HashSet<AtlasAnatomyAsset>();
            foreach (var item in pack.Entries)
            {
                if (item == null)
                {
                    result.Add("ERROR NULL_ASSET: A content pack contains an empty asset reference.");
                    continue;
                }
                if (!seen.Add(item))
                    result.Add("ERROR DUPLICATE_ASSET: " + item.name +
                        " is referenced more than once.");
                if (item.Kind == AtlasAnatomyKind.Group)
                {
                    if (item.Prefab != null)
                        result.Add("WARNING GROUP_PREFAB [" + item.Id +
                            "]: grouping nodes should not have a visible 3D prefab.");
                    continue;
                }

                var record = item.ToRecord();
                if (pack.IsSynthetic && record.Review == AtlasContentReview.Approved)
                    result.Add("ERROR SYNTHETIC_APPROVAL [" + item.Id +
                        "]: a synthetic demo must not be marked medically approved.");
                if (!pack.IsSynthetic &&
                    (record.Source == null ||
                     string.IsNullOrWhiteSpace(record.Source.Title) ||
                     string.IsNullOrWhiteSpace(record.Source.Citation) ||
                     string.IsNullOrWhiteSpace(record.Source.License)))
                    result.Add("ERROR RIGHTS_NOT_DECLARED [" + item.Id +
                        "]: real content requires a source, citation and explicit license.");
                if (record.Geometry == null ||
                    string.IsNullOrWhiteSpace(record.Geometry.CoordinateFrame))
                    result.Add("ERROR COORDINATE_FRAME [" + item.Id +
                        "]: record a coordinate frame before authoring 3D content.");

                if (item.Prefab == null)
                {
                    result.Add("ERROR MISSING_PREFAB [" + item.Id +
                        "]: a selectable structure requires an authored prefab.");
                    continue;
                }
                if (!PrefabUtility.IsPartOfPrefabAsset(item.Prefab))
                    result.Add("ERROR PREFAB_NOT_ASSET [" + item.Id +
                        "]: assign a saved prefab asset, not a scene object.");

                var binding = item.Prefab.GetComponent<AtlasStandObject>();
                if (binding == null || binding.StructureId != item.Id)
                    result.Add("ERROR PREFAB_ID [" + item.Id +
                        "]: AtlasStandObject on the prefab root must match its stable ID.");
                if (item.Prefab.GetComponentInChildren<Collider>(true) == null)
                    result.Add("ERROR COLLIDER [" + item.Id +
                        "]: 3D picking needs at least one Collider.");
                if (item.Prefab.GetComponentInChildren<Renderer>(true) == null)
                    result.Add("WARNING RENDERER [" + item.Id +
                        "]: the prefab has no visible Renderer.");
            }
            return result;
        }

        public static bool HasErrors(IReadOnlyList<string> lines)
        {
            foreach (var line in lines)
                if (line.StartsWith("ERROR ", StringComparison.Ordinal)) return true;
            return false;
        }

        [MenuItem("Tools/Medical Atlas/Content/Validate Selected Pack")]
        public static void ValidateSelected()
        {
            var pack = Selection.activeObject as AtlasAnatomyPack;
            if (pack == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select an AnatomyPack asset in Project, then validate it.", "OK");
                return;
            }
            PrintPack(pack);
        }

        [MenuItem("Tools/Medical Atlas/Content/Validate All Packs")]
        public static void ValidateAll()
        {
            var guids = AssetDatabase.FindAssets("t:AtlasAnatomyPack");
            Array.Sort(guids, StringComparer.Ordinal);
            if (guids.Length == 0)
            {
                Debug.LogWarning("Medical Atlas: no AnatomyPack assets were found.");
                return;
            }
            var bad = 0;
            foreach (var guid in guids)
            {
                var pack = AssetDatabase.LoadAssetAtPath<AtlasAnatomyPack>(
                    AssetDatabase.GUIDToAssetPath(guid));
                if (!PrintPack(pack)) bad++;
            }
            Debug.Log("Medical Atlas: validated " + guids.Length +
                " content packs; invalid=" + bad +
                ". Human medical review is required independently.");
        }

        private static bool PrintPack(AtlasAnatomyPack pack)
        {
            var lines = Check(pack);
            foreach (var line in lines)
            {
                if (line.StartsWith("ERROR ", StringComparison.Ordinal))
                    Debug.LogError("Medical Atlas [" + pack.name + "] " + line, pack);
                else Debug.LogWarning("Medical Atlas [" + pack.name + "] " + line, pack);
            }
            var valid = !HasErrors(lines);
            Debug.Log("Medical Atlas pack " + pack.name + ": " +
                (valid ? "metadata and prefab validation passed" : "INVALID") +
                " (" + lines.Count + " finding(s))", pack);
            return valid;
        }
    }
}
