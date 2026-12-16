using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Atlas.Content;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEngine;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Converts already imported FBX/OBJ/prefabs with HUMAN-ENTERED provenance
    /// into a separate DRAFT atlas pack. No downloader or medical approval.
    /// No source model, existing prefab or material is overwritten.
    /// </summary>
    public static class AtlasModelIntakeAuthoring
    {
        private const string ImportedRoot = "Assets/Atlas/Content/Imported";
        private const long MaxTotalVertices = 2500000;

        [MenuItem("Tools/Medical Atlas/Content/Validate Selected Model Intake")]
        public static void ValidateSelected()
        {
            var intake = Selection.activeObject as AtlasModelIntakeAsset;
            if (intake == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select an AtlasModelIntakeAsset in Project.", "OK");
                return;
            }
            var errors = Check(intake);
            foreach (var error in errors)
                Debug.LogError("Medical Atlas intake: " + error, intake);
            if (errors.Count == 0)
                Debug.Log("Medical Atlas intake passed TECHNICAL preflight only. " +
                    "No medical or licence approval is implied.", intake);
        }

        [MenuItem("Tools/Medical Atlas/Content/Create Draft Pack From Selected Model Intake")]
        public static void CreateDraftPack()
        {
            var intake = Selection.activeObject as AtlasModelIntakeAsset;
            if (intake == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a Model Intake (Draft) asset.", "OK");
                return;
            }
            var errors = Check(intake);
            if (errors.Count != 0)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Import blocked:\n" + string.Join("\n", errors), "OK");
                return;
            }
            var root = ImportedRoot + "/" + intake.IntakeId;
            if (AssetDatabase.IsValidFolder(root) ||
                AssetDatabase.LoadMainAssetAtPath(root) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Output already exists; nothing will be overwritten:\n" + root, "OK");
                return;
            }
            if (!AssetDatabase.IsValidFolder(ImportedRoot))
                AssetDatabase.CreateFolder("Assets/Atlas/Content", "Imported");
            bool created = false;
            try
            {
                var guid = AssetDatabase.CreateFolder(ImportedRoot, intake.IntakeId);
                if (string.IsNullOrEmpty(guid))
                    throw new InvalidOperationException("Could not create pack folder.");
                created = true;
                AssetDatabase.CreateFolder(root, "Entries");
                AssetDatabase.CreateFolder(root, "Prefabs");

                var pack = ScriptableObject.CreateInstance<AtlasAnatomyPack>();
                SetString(pack, "packId", intake.IntakeId);
                SetBool(pack, "explicitlySynthetic", false);

                var region = ScriptableObject.CreateInstance<AtlasAnatomyAsset>();
                SetString(region, "stableId", intake.RegionId);
                SetString(region, "displayName", intake.RegionName);
                SetEnum(region, "kind", (int)AtlasAnatomyKind.Group);
                AssetDatabase.CreateAsset(region, root + "/Entries/Region.asset");

                var entries = new List<AtlasAnatomyAsset> { region };
                var inventory = new StringBuilder();
                inventory.AppendLine("# External 3D source inventory — DRAFT ONLY");
                inventory.AppendLine();
                inventory.AppendLine("Intake: " + intake.IntakeId);
                inventory.AppendLine("Region: " + intake.RegionId);
                inventory.AppendLine("Frame: " + intake.CoordinateFrame);
                inventory.AppendLine("Meters per Unity unit: " +
                    intake.MetersPerUnityUnit.ToString("R",
                        System.Globalization.CultureInfo.InvariantCulture));
                inventory.AppendLine("All rights/privacy checks are HUMAN attestations.");
                inventory.AppendLine("Generated entries are Draft, not medically Approved.");
                inventory.AppendLine("Selection boxes are approximate, not vessel geometry.");
                inventory.AppendLine();

                int index = 0;
                foreach (var row in intake.Models)
                {
                    var path = AssetDatabase.GetAssetPath(row.sourceModel);
                    var entry = ScriptableObject.CreateInstance<AtlasAnatomyAsset>();
                    SetString(entry, "stableId", row.stableId);
                    SetString(entry, "parentId", intake.RegionId);
                    SetString(entry, "displayName", row.displayName);
                    SetString(entry, "description", row.description ?? "");
                    SetString(entry, "keywords", row.keywords ?? "");
                    SetVector(entry, "editorPlacement", row.editorPlacement);
                    SetEnum(entry, "reviewState", (int)AtlasContentReview.Draft);
                    var props = new SerializedObject(entry);
                    var source = props.FindProperty("source");
                    source.FindPropertyRelative("title").stringValue = row.sourceTitle;
                    source.FindPropertyRelative("citation").stringValue = row.citation;
                    source.FindPropertyRelative("uri").stringValue = row.sourceUrl;
                    source.FindPropertyRelative("license").stringValue = row.license;
                    source.FindPropertyRelative("attribution").stringValue = row.attribution;
                    var geometry = props.FindProperty("geometry");
                    geometry.FindPropertyRelative("unit").enumValueIndex =
                        (int)intake.SourceUnit;
                    geometry.FindPropertyRelative("coordinateFrame").stringValue =
                        intake.CoordinateFrame;
                    geometry.FindPropertyRelative("metersPerUnityUnit").floatValue =
                        intake.MetersPerUnityUnit;
                    geometry.FindPropertyRelative("modelRevision").stringValue =
                        row.modelRevision;
                    geometry.FindPropertyRelative("acquisitionMethod").stringValue =
                        row.acquisitionMethod;
                    props.ApplyModifiedPropertiesWithoutUndo();

                    var filename = index.ToString("D2") + "-" + row.stableId;
                    var prefabPath = root + "/Prefabs/" + filename + ".prefab";
                    var wrapper = new GameObject(row.stableId + " (DRAFT)");
                    try
                    {
                        var bind = wrapper.AddComponent<AtlasStandObject>();
                        SetString(bind, "structureId", row.stableId);
                        var model = PrefabUtility.InstantiatePrefab(row.sourceModel)
                            as GameObject;
                        if (model == null)
                            throw new InvalidOperationException(
                                "Could not instantiate source model: " + path);
                        model.transform.SetParent(wrapper.transform, false);

                        // Coarse box for early navigation only. For medical
                        // review, prepare an accurate collider in a new draft.
                        // Collider.center/size are LOCAL to wrapper. Renderer
                        // bounds are WORLD-space, so convert all 8 corners
                        // before assigning (nonzero transforms are supported).
                        var bounds = GetLocalBounds(wrapper);
                        var box = wrapper.AddComponent<BoxCollider>();
                        box.center = bounds.center;
                        box.size = bounds.size;
                        var prefab = PrefabUtility.SaveAsPrefabAsset(
                            wrapper, prefabPath);
                        if (prefab == null)
                            throw new InvalidOperationException(
                                "Could not save draft prefab: " + prefabPath);
                        SetReference(entry, "prefab", prefab);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(wrapper); }

                    AssetDatabase.CreateAsset(entry,
                        root + "/Entries/" + filename + ".asset");
                    entries.Add(entry);
                    index++;
                    inventory.AppendLine("## " + row.stableId);
                    inventory.AppendLine("- Unity source asset: " + path);
                    inventory.AppendLine("- Source file SHA-256: " + HashAsset(path));
                    inventory.AppendLine("- Title: " + row.sourceTitle);
                    inventory.AppendLine("- Citation: " + row.citation);
                    inventory.AppendLine("- URL: " + row.sourceUrl);
                    inventory.AppendLine("- Claimed licence: " + row.license);
                    inventory.AppendLine("- Attribution: " + row.attribution);
                    inventory.AppendLine("- Licence reviewed (human): " +
                        row.rightsCheckedDate);
                    inventory.AppendLine("- Privacy review (human): attested");
                    inventory.AppendLine("- Revision: " + row.modelRevision);
                    inventory.AppendLine("- Acquisition: " + row.acquisitionMethod);
                    inventory.AppendLine();
                }

                var serial = new SerializedObject(pack);
                var list = serial.FindProperty("entries");
                list.arraySize = entries.Count;
                for (int i = 0; i < entries.Count; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue = entries[i];
                serial.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(pack, root + "/DraftPack.asset");
                AssetDatabase.SaveAssets();
                var findings = AtlasContentValidation.Check(pack);
                if (AtlasContentValidation.HasErrors(findings))
                    throw new InvalidOperationException(
                        "Generated draft pack is invalid:\n" +
                        string.Join("\n", findings));

                var inventoryPath = Path.GetFullPath(
                    Path.Combine(Application.dataPath, "..", root,
                        "SOURCE_INVENTORY.md"));
                File.WriteAllText(inventoryPath,
                    inventory.ToString(), new UTF8Encoding(false));
                AssetDatabase.Refresh();
                Selection.activeObject = pack;
                EditorGUIUtility.PingObject(pack);
                Debug.Log("Medical Atlas: created DRAFT pack at " + root +
                    ". Verify rights, scale, registration and box Colliders.");
            }
            catch
            {
                if (created) AssetDatabase.DeleteAsset(root);
                throw;
            }
        }

        /// <summary>Read-only preflight, shared by validation and creation.</summary>
        public static IReadOnlyList<string> Check(AtlasModelIntakeAsset intake)
        {
            var errors = new List<string>();
            if (intake == null)
            {
                errors.Add("No intake asset selected.");
                return errors;
            }
            var metadata = intake.ValidateMetadata(AssetDatabase.GetAssetPath);
            foreach (var issue in metadata.Issues)
                if (issue.Severity == AtlasContentSeverity.Error)
                    errors.Add(issue.Code + ": " + issue.Message +
                        " [" + issue.StructureId + "]");
            if (!metadata.IsValid) return errors;
            foreach (var row in intake.Models)
            {
                var assetPath = AssetDatabase.GetAssetPath(row.sourceModel);
                if (row.sourceModel == null ||
                    !PrefabUtility.IsPartOfPrefabAsset(row.sourceModel))
                {
                    errors.Add(row.stableId +
                        ": model must be an imported FBX/OBJ or saved prefab.");
                    continue;
                }
                var renderers = row.sourceModel.GetComponentsInChildren<Renderer>(true);
                var filters = row.sourceModel.GetComponentsInChildren<MeshFilter>(true);
                if (renderers.Length == 0 || filters.Length == 0)
                    errors.Add(row.stableId +
                        ": source has no static mesh renderer/MeshFilter.");
                if (row.sourceModel.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)
                    errors.Add(row.stableId +
                        ": skinned/deforming mesh needs explicit static export.");
                if (row.sourceModel.GetComponentInChildren<AtlasStandObject>(true) != null)
                    errors.Add(row.stableId +
                        ": remove existing AtlasStandObject from source prefab.");
                long vertices = 0;
                foreach (var filter in filters)
                {
                    if (filter.sharedMesh == null)
                    {
                        errors.Add(row.stableId + ": MeshFilter has no Mesh.");
                        continue;
                    }
                    vertices += filter.sharedMesh.vertexCount;
                }
                if (vertices == 0 || vertices > MaxTotalVertices)
                    errors.Add(row.stableId +
                        ": static mesh has zero or >2.5m vertices.");
                if (!File.Exists(Path.GetFullPath(
                    Path.Combine(Application.dataPath, "..", assetPath))))
                    errors.Add(row.stableId +
                        ": cannot hash exact original asset file.");
                if (!Finite(row.editorPlacement.x) ||
                    !Finite(row.editorPlacement.y) ||
                    !Finite(row.editorPlacement.z))
                    errors.Add(row.stableId + ": editor offset must be finite.");
            }
            return errors;
        }

        private static bool Finite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        private static Bounds GetLocalBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                throw new InvalidOperationException("Model has no Renderer.");
            bool initialized = false;
            Bounds local = default(Bounds);
            foreach (var renderer in renderers)
            {
                var world = renderer.bounds;
                var min = world.min;
                var max = world.max;
                for (int ix = 0; ix < 2; ix++)
                for (int iy = 0; iy < 2; iy++)
                for (int iz = 0; iz < 2; iz++)
                {
                    var corner = new Vector3(
                        ix == 0 ? min.x : max.x,
                        iy == 0 ? min.y : max.y,
                        iz == 0 ? min.z : max.z);
                    var point = root.transform.InverseTransformPoint(corner);
                    if (!Finite(point.x) || !Finite(point.y) ||
                        !Finite(point.z))
                        throw new InvalidOperationException(
                            "Non-finite imported model geometry bounds.");
                    if (!initialized)
                    {
                        local = new Bounds(point, Vector3.zero);
                        initialized = true;
                    }
                    else local.Encapsulate(point);
                }
            }
            var extent = local.size;
            if (!initialized || !Finite(extent.x) || !Finite(extent.y) ||
                !Finite(extent.z) || extent.x < 1e-8f ||
                extent.y < 1e-8f || extent.z < 1e-8f)
                throw new InvalidOperationException(
                    "Model has empty, flat or non-finite 3D bounds.");
            return local;
        }

        private static string HashAsset(string assetPath)
        {
            var full = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", assetPath));
            using (var file = File.OpenRead(full))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file))
                    .Replace("-", "").ToLowerInvariant();
        }

        private static SerializedProperty Field(UnityEngine.Object target,
            string name, out SerializedObject serialized)
        {
            serialized = new SerializedObject(target);
            var property = serialized.FindProperty(name);
            if (property == null)
                throw new InvalidOperationException(
                    "Missing serialized field " + name);
            return property;
        }

        private static void SetString(UnityEngine.Object target, string field, string value)
        {
            var p = Field(target, field, out var s);
            p.stringValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(UnityEngine.Object target, string field, bool value)
        {
            var p = Field(target, field, out var s);
            p.boolValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnum(UnityEngine.Object target, string field, int value)
        {
            var p = Field(target, field, out var s);
            p.enumValueIndex = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetVector(UnityEngine.Object target, string field, Vector3 value)
        {
            var p = Field(target, field, out var s);
            p.vector3Value = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetReference(UnityEngine.Object target,
            string field, UnityEngine.Object value)
        {
            var p = Field(target, field, out var s);
            p.objectReferenceValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
