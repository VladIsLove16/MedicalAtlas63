using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Atlas.Content;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// EXPLICIT, OFFLINE, source-backed intake for two real BodyParts3D 4.0
    /// atomic OBJ meshes. Downloads nothing; it only processes an archive
    /// the developer explicitly selected after reading upstream license.
    ///
    /// The output is always a DRAFT. Neither source SHA nor Unity compiler
    /// approval proves medical anatomy, scaling or model registration.
    /// </summary>
    public static class AtlasBodyParts3DIntakeEditor
    {
        private const string IntakeFolder =
            "Assets/Atlas/Content/MedicalIntake";
        private const string IntakePath =
            IntakeFolder + "/BodyParts3D_Aorta_Intake.asset";
        private const string ImportFolder =
            "Assets/Atlas/Content/MedicalImports/BodyParts3D_4_PARTOF";
        private const string OutputFolder =
            "Assets/Atlas/Content/MedicalDrafts/BodyParts3D_Aorta";
        private const long MaxArchiveBytes = 250L * 1024 * 1024;
        private const long MaxElementBytes = 45L * 1024 * 1024;
        private const int MaxTrianglesPerElement = 250000;

        [MenuItem("Tools/Medical Atlas/Medical Sources/1 - Create BodyParts3D Aorta Source Manifest")]
        public static void CreateSourceManifest()
        {
            if (AssetDatabase.LoadAssetAtPath<AtlasBodyParts3DSourceAsset>(
                IntakePath) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Source manifest already exists and will NOT be overwritten:\n" +
                    IntakePath, "OK");
                return;
            }
            EnsureFolder("Assets/Atlas/Content", "MedicalIntake");
            var manifest = ScriptableObject.CreateInstance<AtlasBodyParts3DSourceAsset>();
            var serialized = new SerializedObject(manifest);
            var items = serialized.FindProperty("elements");
            items.arraySize = AtlasBodyParts3DIntakePolicy.FirstRegion.Count;
            for (int i = 0; i < items.arraySize; i++)
            {
                var part = AtlasBodyParts3DIntakePolicy.FirstRegion[i];
                var row = items.GetArrayElementAtIndex(i);
                row.FindPropertyRelative("stableId").stringValue = part.StructureId;
                row.FindPropertyRelative("fmaId").stringValue = part.FmaId;
                row.FindPropertyRelative("fjElementId").stringValue = part.FJElementId;
                // All model paths, physical scale, rights evidence, and SHA
                // remain intentionally unset until verified by the author.
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(manifest, IntakePath);
            AssetDatabase.SaveAssets();
            Selection.activeObject = manifest;
            EditorGUIUtility.PingObject(manifest);
            Debug.Log("Medical Atlas: created an UNVERIFIED BodyParts3D 4.0 " +
                "aortic-source manifest. Download official PART-OF 4.0 ZIP " +
                "separately, then use step 2. Source rights and clinical review are pending.");
        }

        [MenuItem("Tools/Medical Atlas/Medical Sources/2 - Extract Source OBJs From Selected Official ZIP")]
        public static void ImportOfficialZip()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before importing.");
            var manifest = RequireManifest();
            if (manifest == null) return;
            var zipPath = EditorUtility.OpenFilePanel(
                "Choose original BodyParts3D 4.0 PART-OF OBJ ZIP",
                "", "zip");
            if (string.IsNullOrEmpty(zipPath)) return;
            if (!string.Equals(Path.GetFileName(zipPath),
                AtlasBodyParts3DIntakePolicy.ArchiveName,
                StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(
                    "Wrong source archive filename; expected official PART-OF 4.0 99% OBJ ZIP.");

            var zipInfo = new FileInfo(zipPath);
            if (!zipInfo.Exists || zipInfo.Length <= 0 ||
                zipInfo.Length > MaxArchiveBytes)
                throw new InvalidDataException("Archive missing or exceeds 250 MiB limit.");

            var archiveSha = HashFile(zipPath);
            var staging = Path.Combine(
                Directory.GetParent(Application.dataPath).FullName,
                "Library", "MedicalAtlasSourceIntake", Guid.NewGuid().ToString("N"));
            var staged = new Dictionary<string, string>(StringComparer.Ordinal);
            var newAssets = new List<string>();
            Directory.CreateDirectory(staging);
            try
            {
                // Refuse unknown or duplicate atomic element names, oversized
                // decompression, and nested paths. No arbitrary ZIP entry is
                // copied into the Unity project's Assets directory.
                using (var stream = File.OpenRead(zipPath))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, false))
                {
                    foreach (var part in AtlasBodyParts3DIntakePolicy.FirstRegion)
                    {
                        var basename = part.FJElementId + ".obj";
                        ZipArchiveEntry found = null;
                        foreach (var entry in zip.Entries)
                        {
                            if (!string.Equals(entry.Name, basename,
                                StringComparison.OrdinalIgnoreCase)) continue;
                            if (found != null)
                                throw new InvalidDataException(
                                    "The ZIP contains a duplicate atomic OBJ name.");
                            found = entry;
                        }
                        if (found == null || found.Length <= 0 ||
                            found.Length > MaxElementBytes)
                            throw new InvalidDataException(
                                "Missing/oversized official atomic mesh: " + basename);

                        var target = Path.Combine(staging, basename);
                        using (var input = found.Open())
                        using (var output = File.Create(target))
                        {
                            var buffer = new byte[65536];
                            long count = 0;
                            int read;
                            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                count += read;
                                if (count > MaxElementBytes)
                                    throw new InvalidDataException(
                                        "Source OBJ decompression limit exceeded.");
                                output.Write(buffer, 0, read);
                            }
                            if (count != found.Length)
                                throw new InvalidDataException(
                                    "Source OBJ length mismatch for " + basename);
                        }
                        staged.Add(part.FJElementId, target);
                    }
                }

                EnsureFolder("Assets/Atlas/Content", "MedicalImports");
                EnsureFolder("Assets/Atlas/Content/MedicalImports",
                    "BodyParts3D_4_PARTOF");

                // Preflight ALL target paths before adding ANY assets.
                foreach (var part in AtlasBodyParts3DIntakePolicy.FirstRegion)
                {
                    var path = ImportFolder + "/" + part.FJElementId + ".obj";
                    if (File.Exists(AbsoluteAssetPath(path)) &&
                        !string.Equals(HashFile(AbsoluteAssetPath(path)), HashFile(
                            staged[part.FJElementId]),
                            StringComparison.OrdinalIgnoreCase))
                        throw new IOException(
                            "An existing imported source mesh differs: " +
                            part.FJElementId + ". Existing assets will not be overwritten.");
                }

                // Both staged files already exist and have bounded sizes.
                foreach (var part in AtlasBodyParts3DIntakePolicy.FirstRegion)
                {
                    var path = ImportFolder + "/" + part.FJElementId + ".obj";
                    if (File.Exists(AbsoluteAssetPath(path))) continue;
                    File.Copy(staged[part.FJElementId], AbsoluteAssetPath(path));
                    newAssets.Add(path);
                }

                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                var serialized = new SerializedObject(manifest);
                serialized.FindProperty("sourceArchiveSha256").stringValue =
                    archiveSha;
                serialized.FindProperty("localSourceEvidence").stringValue =
                    "SHA256 calculated from locally selected ZIP; original " +
                    "download origin and physical model scaling remain to be independently reviewed.";
                var items = serialized.FindProperty("elements");
                if (items.arraySize != AtlasBodyParts3DIntakePolicy.FirstRegion.Count)
                    throw new InvalidDataException(
                        "Expected exactly two source manifest rows.");
                for (int i = 0; i < items.arraySize; i++)
                {
                    var part = AtlasBodyParts3DIntakePolicy.FirstRegion[i];
                    var objPath = ImportFolder + "/" + part.FJElementId + ".obj";
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(objPath);
                    if (model == null ||
                        !(AssetImporter.GetAtPath(objPath) is ModelImporter))
                        throw new InvalidDataException(
                            "Unity failed to import one of the source OBJ models.");
                    var row = items.GetArrayElementAtIndex(i);
                    if (row.FindPropertyRelative("stableId").stringValue !=
                            part.StructureId ||
                        row.FindPropertyRelative("fmaId").stringValue !=
                            part.FmaId ||
                        row.FindPropertyRelative("fjElementId").stringValue !=
                            part.FJElementId)
                        throw new InvalidDataException(
                            "Source manifest row identifiers were edited unexpectedly.");
                    row.FindPropertyRelative("importedModel").objectReferenceValue = model;
                    row.FindPropertyRelative("objSha256").stringValue =
                        HashFile(AbsoluteAssetPath(objPath));
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                Selection.activeObject = manifest;
                Debug.Log("Medical Atlas: 2 REAL source OBJs imported from a " +
                    "local BodyParts3D 4.0 archive. Raw object SHA256 recorded. " +
                    "PHYSICAL SCALE AND ANATOMICAL REVIEW ARE NOT VERIFIED. " +
                    "Fill the inspection evidence before step 4.");
            }
            catch
            {
                foreach (var path in newAssets)
                    AssetDatabase.DeleteAsset(path);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                throw;
            }
            finally
            {
                try { Directory.Delete(staging, true); }
                catch (IOException) { /* Temp cleanup best effort only. */ }
            }
        }

        [MenuItem("Tools/Medical Atlas/Medical Sources/3 - Audit Selected BodyParts3D Intake")]
        public static void AuditSelected()
        {
            var manifest = RequireManifest();
            if (manifest == null) return;
            var results = CheckFullSource(manifest);
            foreach (var line in results)
            {
                if (line.StartsWith("ERROR ", StringComparison.Ordinal))
                    Debug.LogError("Medical Atlas source: " + line, manifest);
                else Debug.LogWarning("Medical Atlas source: " + line, manifest);
            }
            Debug.Log("Medical Atlas source audit: " +
                (HasErrors(results) ? "BLOCKED" : "metadata/import gates passed") +
                " (" + results.Count +
                " findings). Expert medical confirmation remains mandatory.", manifest);
        }

        [MenuItem("Tools/Medical Atlas/Medical Sources/4 - Author Draft Aortic Content Pack")]
        public static void AuthorDraftPack()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before authoring.");
            var manifest = RequireManifest();
            if (manifest == null) return;
            var findings = CheckFullSource(manifest);
            if (HasErrors(findings))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Source intake is incomplete/invalid. Use 'Audit Selected BodyParts3D Intake' " +
                    "and check Console. No pack was created.", "OK");
                return;
            }
            if (AssetDatabase.IsValidFolder(OutputFolder))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Draft pack folder already exists. Nothing will be overwritten:\n" +
                    OutputFolder, "OK");
                return;
            }
            EnsureFolder("Assets/Atlas/Content", "MedicalDrafts");
            AssetDatabase.CreateFolder("Assets/Atlas/Content/MedicalDrafts",
                "BodyParts3D_Aorta");
            try
            {
                foreach (var folder in new[] {
                    "Entries", "Prefabs", "Materials" })
                    AssetDatabase.CreateFolder(OutputFolder, folder);

                var pack = ScriptableObject.CreateInstance<AtlasAnatomyPack>();
                SetString(pack, "packId", AtlasBodyParts3DIntakePolicy.PackId);
                SetBool(pack, "explicitlySynthetic", false);

                var entries = new List<AtlasAnatomyAsset>();
                var group = ScriptableObject.CreateInstance<AtlasAnatomyAsset>();
                SetString(group, "stableId", AtlasBodyParts3DIntakePolicy.RegionId);
                SetString(group, "displayName",
                    "Aorta: ascending segment and arch (draft reference)");
                SetString(group, "description",
                    "BodyParts3D 4.0 public anatomical reference subset; medical " +
                    "expert review and real-world scale validation NOT completed.");
                SetEnum(group, "kind", (int)AtlasAnatomyKind.Group);
                AssetDatabase.CreateAsset(group,
                    OutputFolder + "/Entries/00_AorticRegion.asset");
                entries.Add(group);

                foreach (var expected in AtlasBodyParts3DIntakePolicy.FirstRegion)
                {
                    // Model rows can be reordered in the Inspector, so match
                    // by stable ID and never by the list position.
                    AtlasBodyParts3DSourceAsset.Element source = null;
                    foreach (var row in manifest.Elements)
                        if (row != null && row.stableId == expected.StructureId)
                        {
                            source = row;
                            break;
                        }
                    if (source == null)
                        throw new InvalidOperationException(
                            "Required source record disappeared during authoring.");
                    int i = entries.Count - 1;
                    var asset = ScriptableObject.CreateInstance<AtlasAnatomyAsset>();
                    SetString(asset, "stableId", expected.StructureId);
                    SetString(asset, "parentId", AtlasBodyParts3DIntakePolicy.RegionId);
                    SetString(asset, "displayName", expected.RussianWorkingName);
                    SetString(asset, "description",
                        "BodyParts3D 4.0 anatomical reference model: " +
                        expected.EnglishName + " (" + expected.FmaId + "). " +
                        "Source model NOT independently medically reviewed. " +
                        "No anatomical variant claimed.");
                    SetString(asset, "keywords",
                        "aorta cardiovascular BodyParts3D " + expected.FmaId);
                    SetEnum(asset, "reviewState",
                        (int)AtlasContentReview.Draft);
                    var serialized = new SerializedObject(asset);
                    var info = serialized.FindProperty("source");
                    info.FindPropertyRelative("title").stringValue =
                        AtlasBodyParts3DIntakePolicy.Dataset;
                    info.FindPropertyRelative("citation").stringValue =
                        "Mitsuhashi N et al. BodyParts3D: 3D structure database " +
                        "for anatomical concepts. Nucleic Acids Res. 2008. " +
                        expected.FmaId + " -> " + expected.FJElementId +
                        "; source OBJ SHA256: " + source.objSha256 +
                        "; local archive SHA256: " + manifest.ArchiveSha256;
                    info.FindPropertyRelative("uri").stringValue =
                        AtlasBodyParts3DIntakePolicy.ArchiveUrl;
                    info.FindPropertyRelative("license").stringValue =
                        AtlasBodyParts3DIntakePolicy.License;
                    info.FindPropertyRelative("attribution").stringValue =
                        AtlasBodyParts3DIntakePolicy.Attribution;

                    var geo = serialized.FindProperty("geometry");
                    geo.FindPropertyRelative("unit").enumValueIndex =
                        (int)source.declaredUnit;
                    geo.FindPropertyRelative("coordinateFrame").stringValue =
                        source.coordinateFrame;
                    geo.FindPropertyRelative("metersPerUnityUnit").floatValue =
                        source.metersPerUnityUnit;
                    geo.FindPropertyRelative("acquisitionMethod").stringValue =
                        "BodyParts3D 4.0 PART-OF 99% reduced polygon mesh; " +
                        "source imported as original OBJ. " +
                        "Scale audit: " + source.calibrationEvidence;
                    geo.FindPropertyRelative("modelRevision").stringValue =
                        "BodyParts3D4-" + expected.FJElementId;
                    serialized.ApplyModifiedPropertiesWithoutUndo();

                    var lit = Shader.Find("Universal Render Pipeline/Lit");
                    if (lit == null || !lit.isSupported)
                        throw new InvalidOperationException(
                            "URP Lit shader unavailable on this Unity target.");
                    var material = new Material(lit);
                    var color = i == 0
                        ? new Color(0.82f, 0.28f, 0.25f)
                        : new Color(0.93f, 0.60f, 0.27f);
                    if (material.HasProperty("_BaseColor"))
                        material.SetColor("_BaseColor", color);
                    material.name = expected.FJElementId + "_draft";
                    AssetDatabase.CreateAsset(material,
                        OutputFolder + "/Materials/" + expected.FJElementId + ".mat");

                    var prefab = BuildModelPrefab(expected, source.importedModel, material);
                    SetReference(asset, "prefab", prefab);
                    AssetDatabase.CreateAsset(asset,
                        OutputFolder + "/Entries/" + expected.FJElementId + ".asset");
                    entries.Add(asset);
                }

                var serialPack = new SerializedObject(pack);
                var list = serialPack.FindProperty("entries");
                list.arraySize = entries.Count;
                for (int i = 0; i < entries.Count; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue = entries[i];
                serialPack.ApplyModifiedPropertiesWithoutUndo();
                var packPath = OutputFolder + "/BodyParts3D_AortaReference.asset";
                AssetDatabase.CreateAsset(pack, packPath);
                AssetDatabase.SaveAssets();

                var check = AtlasContentValidation.Check(pack);
                if (AtlasContentValidation.HasErrors(check))
                    throw new InvalidOperationException(
                        "Generated draft content failed metadata/prefab validation: " +
                        string.Join(" | ", check));

                // Explicit permanent audit artifact beside the draft pack.
                File.WriteAllText(
                    AbsoluteAssetPath(OutputFolder +
                        "/PROVENANCE_AND_LIMITATIONS.txt"),
                    MakeProvenanceText(manifest), new UTF8Encoding(false));
                AssetDatabase.Refresh();
                Selection.activeObject = pack;
                EditorGUIUtility.PingObject(pack);
                Debug.Log("Medical Atlas: generated a 2-structure BodyParts3D " +
                    "DRAFT Content Pack at " + packPath +
                    ". Import provenance recorded. " +
                    "NOT approved: needs anatomical and coordinate review.");
            }
            catch
            {
                AssetDatabase.DeleteAsset(OutputFolder);
                AssetDatabase.Refresh();
                throw;
            }
        }

        /// <summary>
        /// Verifies actual OBJ bytes, imported GameObjects, and exact source
        /// IDs IN ADDITION TO the pure metadata/schema validation.
        /// </summary>
        public static IReadOnlyList<string> CheckFullSource(
            AtlasBodyParts3DSourceAsset manifest)
        {
            var results = new List<string>();
            if (manifest == null)
            {
                results.Add("ERROR SOURCE_NULL: Select a BodyParts3D intake manifest.");
                return results;
            }
            var report = manifest.ValidateMetadata(AssetDatabase.GetAssetPath);
            foreach (var issue in report.Issues)
                results.Add(issue.Severity == AtlasContentSeverity.Error
                    ? "ERROR " + issue.Code + ": " + issue.Message
                    : "WARNING " + issue.Code + ": " + issue.Message);

            foreach (var element in manifest.Elements)
            {
                if (element == null || element.importedModel == null) continue;
                var path = AssetDatabase.GetAssetPath(element.importedModel);
                if (!path.StartsWith(ImportFolder + "/", StringComparison.Ordinal) ||
                    !(AssetImporter.GetAtPath(path) is ModelImporter) ||
                    !path.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
                    results.Add("ERROR SOURCE_MODEL_IMPORT: Expected imported original " +
                        "OBJ at " + ImportFolder + " for " + element.stableId);
                var absolute = path.StartsWith("Assets/", StringComparison.Ordinal)
                    ? AbsoluteAssetPath(path) : path;
                if (!File.Exists(absolute) ||
                    !string.Equals(HashFile(absolute), element.objSha256,
                        StringComparison.OrdinalIgnoreCase))
                    results.Add("ERROR SOURCE_HASH_MISMATCH: Imported OBJ bytes " +
                        "do not match the recorded SHA256 for " + element.stableId);
                if (element.importedModel.GetComponentInChildren<MeshFilter>(true) == null)
                    results.Add("ERROR SOURCE_GEOMETRY: OBJ has no imported MeshFilter for " +
                        element.stableId);
                var count = 0L;
                foreach (var filter in element.importedModel.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null) continue;
                    if (filter.sharedMesh.vertexCount == 0)
                        results.Add("ERROR SOURCE_EMPTY_MESH: " + element.stableId);
                    if (filter.sharedMesh.subMeshCount == 0) continue;
                    for (int i = 0; i < filter.sharedMesh.subMeshCount; i++)
                    {
                        count += filter.sharedMesh.GetIndexCount(i) / 3;
                        if (count > MaxTrianglesPerElement)
                            break;
                    }
                }
                if (count > MaxTrianglesPerElement)
                    results.Add("ERROR SOURCE_POLYGON_BUDGET: >" +
                        MaxTrianglesPerElement + " triangles for " + element.stableId +
                        "; decimation requires separate documented provenance.");
            }
            return results;
        }

        private static bool HasErrors(IReadOnlyList<string> lines)
        {
            foreach (var line in lines)
                if (line.StartsWith("ERROR ", StringComparison.Ordinal)) return true;
            return false;
        }

        private static GameObject BuildModelPrefab(
            AtlasBodyParts3DElement expected, GameObject imported,
            Material projectMaterial)
        {
            var root = new GameObject(expected.StructureId);
            try
            {
                // Source OBJ remains a nested immutable imported model prefab.
                var child = PrefabUtility.InstantiatePrefab(imported) as GameObject;
                if (child == null)
                    throw new InvalidOperationException("Unity cannot instantiate " +
                        expected.FJElementId + ".obj.");
                child.transform.SetParent(root.transform, false);

                Bounds bounds = default(Bounds);
                var any = false;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null) continue;
                    // Overriding renderer on a nested prefab instance is saved
                    // in the new draft prefab only, not the original OBJ.
                    var old = renderer.sharedMaterials;
                    var materials = new Material[old.Length];
                    for (int i = 0; i < materials.Length; i++)
                        materials[i] = projectMaterial;
                    renderer.sharedMaterials = materials;
                    if (!any) { bounds = renderer.bounds; any = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                if (!any)
                    throw new InvalidOperationException(
                        "No rendered mesh for " + expected.FJElementId);

                root.AddComponent<AtlasStandObject>();
                SetString(root.GetComponent<AtlasStandObject>(),
                    "structureId", expected.StructureId);

                // Coarse bounding-box collider for INITIAL object selection.
                // This is NOT a shape-accurate mesh collider or measuring surface.
                var picker = root.AddComponent<BoxCollider>();
                picker.center = bounds.center;
                picker.size = bounds.size;
                if (picker.size.sqrMagnitude < 1e-10f)
                    throw new InvalidOperationException("Empty model bounds.");

                var path = OutputFolder + "/Prefabs/" +
                    expected.FJElementId + ".prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                if (prefab == null)
                    throw new InvalidOperationException("Prefab save failed: " + path);
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static string MakeProvenanceText(
            AtlasBodyParts3DSourceAsset manifest)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Medical Atlas — first aortic reference DRAFT");
            sb.AppendLine("NOT medically approved. NOT clinical. NOT a distinct variation.");
            sb.AppendLine("Source: " + AtlasBodyParts3DIntakePolicy.Dataset);
            sb.AppendLine("Official archive URL: " + AtlasBodyParts3DIntakePolicy.ArchiveUrl);
            sb.AppendLine("Official FMA->FJ element map: " +
                AtlasBodyParts3DIntakePolicy.ElementsUrl);
            sb.AppendLine("Archive local SHA256: " + manifest.ArchiveSha256);
            sb.AppendLine("License URL: " + AtlasBodyParts3DIntakePolicy.LicenseUrl);
            sb.AppendLine("2026 update: " + AtlasBodyParts3DIntakePolicy.LicenseNoticeUrl);
            sb.AppendLine("License: " + AtlasBodyParts3DIntakePolicy.License);
            sb.AppendLine("Attribution: " + AtlasBodyParts3DIntakePolicy.Attribution);
            sb.AppendLine("Publication: Mitsuhashi N et al. BodyParts3D: 3D structure database for anatomical concepts. Nucleic Acids Res. 2008.");
            sb.AppendLine("Model source ZIP selected locally, never fetched automatically.");
            sb.AppendLine("Coordinate metadata are user asserted, not clinically calibrated.");
            sb.AppendLine("Prefab has a COARSE BoxCollider for picking only; do not measure anatomy using this collider.");
            sb.AppendLine("The original imported OBJ files reside under MedicalImports and must be retained for reproducibility.");
            foreach (var row in manifest.Elements)
            {
                sb.AppendLine();
                sb.AppendLine(row.fmaId + " -> " + row.fjElementId);
                sb.AppendLine("OBJ SHA256: " + row.objSha256);
                sb.AppendLine("Unity units: " + row.declaredUnit +
                    " / " + row.metersPerUnityUnit + " meters per Unity unit");
                sb.AppendLine("Frame: " + row.coordinateFrame);
                sb.AppendLine("Calibration evidence (author-supplied): " +
                    row.calibrationEvidence);
            }
            sb.AppendLine();
            sb.AppendLine("Missing: independent medical review, proven geometry scale, actual reference-to-variant registration, representative anatomy variant.");
            return sb.ToString();
        }

        private static string AbsoluteAssetPath(string relative)
        {
            if (string.IsNullOrEmpty(relative) ||
                !relative.StartsWith("Assets/", StringComparison.Ordinal) ||
                relative.Contains("..") || relative.Contains("\\"))
                throw new ArgumentException("Expected a safe Unity Assets path.");
            return Path.Combine(Application.dataPath,
                relative.Substring("Assets/".Length)
                    .Replace('/', Path.DirectorySeparatorChar));
        }

        private static string HashFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var input = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(input))
                    .Replace("-", "").ToLowerInvariant();
        }

        private static AtlasBodyParts3DSourceAsset RequireManifest()
        {
            var manifest = Selection.activeObject as AtlasBodyParts3DSourceAsset;
            if (manifest == null)
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select BodyParts3D_Aorta_Intake.asset in Project first.", "OK");
            return manifest;
        }

        private static void EnsureFolder(string parent, string leaf)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + leaf))
                AssetDatabase.CreateFolder(parent, leaf);
        }

        private static SerializedProperty Field(
            UnityEngine.Object target, string field, out SerializedObject serialized)
        {
            serialized = new SerializedObject(target);
            var property = serialized.FindProperty(field);
            if (property == null)
                throw new InvalidOperationException(
                    "Cannot find serialized field: " + field);
            return property;
        }

        private static void SetString(
            UnityEngine.Object target, string field, string value)
        {
            var property = Field(target, field, out var serialized);
            property.stringValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(
            UnityEngine.Object target, string field, bool value)
        {
            var property = Field(target, field, out var serialized);
            property.boolValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnum(
            UnityEngine.Object target, string field, int value)
        {
            var property = Field(target, field, out var serialized);
            property.enumValueIndex = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetReference(
            UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var property = Field(target, field, out var serialized);
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
