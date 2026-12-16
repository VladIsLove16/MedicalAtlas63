using System;
using Atlas.Content;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEngine;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates a completely synthetic two-pack variation exercise. The shapes
    /// are primitive meshes: not a heart, vessels, pathology or clinical claim.
    /// Asset creation happens in the Editor only and never overwrites old files.
    /// </summary>
    public static class AtlasSyntheticVariationAuthoring
    {
        private const string Root = "Assets/Atlas/Content/Samples/VariationDemo";
        private const string StudyPath = Root + "/SyntheticVariationStudy.asset";

        [MenuItem("Tools/Medical Atlas/Content/Create Synthetic Variation Demo")]
        public static void CreateDemo()
        {
            if (AssetDatabase.IsValidFolder(Root))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Synthetic variation demo folder already exists. Nothing was " +
                    "overwritten:\n" + Root, "OK");
                return;
            }

            EnsureFolder("Assets/Atlas/Content", "Samples");
            AssetDatabase.CreateFolder("Assets/Atlas/Content/Samples", "VariationDemo");
            EnsureFolder(Root, "LeftEntries");
            EnsureFolder(Root, "RightEntries");
            EnsureFolder(Root, "LeftPrefabs");
            EnsureFolder(Root, "RightPrefabs");
            EnsureFolder(Root, "Materials");

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
                throw new InvalidOperationException("No suitable shader in Unity.");
            var leftMaterial = Material(shader, "LeftMat",
                new Color(0.20f, 0.67f, 0.92f));
            var rightMaterial = Material(shader, "RightMat",
                new Color(0.91f, 0.55f, 0.24f));

            var left = BuildPack("Left", "sample.variation.left", leftMaterial, false);
            var right = BuildPack("Right", "sample.variation.right", rightMaterial, true);

            var study = ScriptableObject.CreateInstance<AtlasVariationStudyAsset>();
            SetString(study, "studyId", "sample.synthetic.variation.v1");
            SetString(study, "regionId", "demo.region");
            SetString(study, "leftTitle", "Baseline — synthetic primitives");
            SetString(study, "rightTitle", "Altered — synthetic primitives");
            SetReference(study, "leftPack", left);
            SetReference(study, "rightPack", right);

            var serial = new SerializedObject(study);
            var rows = serial.FindProperty("mappings");
            rows.arraySize = 4;
            SetMapping(rows.GetArrayElementAtIndex(0),
                "demo.anchor", "demo.anchor", AtlasVariationKind.Corresponding,
                "Same synthetic cube in two separately authored packs.");
            SetMapping(rows.GetArrayElementAtIndex(1),
                "demo.route", "demo.route", AtlasVariationKind.Changed,
                "Right capsule is deliberately stretched. This is NOT a medical variation.");
            SetMapping(rows.GetArrayElementAtIndex(2),
                "demo.left-only", "", AtlasVariationKind.LeftOnly,
                "The left variant has an extra synthetic sphere.");
            SetMapping(rows.GetArrayElementAtIndex(3),
                "", "demo.right-only", AtlasVariationKind.RightOnly,
                "The right variant has an extra synthetic cylinder.");
            serial.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(study, StudyPath);
            AssetDatabase.SaveAssets();

            var validation = study.Validate();
            if (!validation.IsValid)
                throw new InvalidOperationException("Generated synthetic variation is invalid: " +
                    validation.Issues[0].Code);
            Selection.activeObject = study;
            EditorGUIUtility.PingObject(study);
            Debug.Log("Medical Atlas: two-pack synthetic comparison created at " +
                StudyPath + ". No anatomy or existing scenes were modified.");
        }

        private static AtlasAnatomyPack BuildPack(string side, string packId,
            UnityEngine.Material material, bool modified)
        {
            var pack = ScriptableObject.CreateInstance<AtlasAnatomyPack>();
            SetString(pack, "packId", packId);
            SetBool(pack, "explicitlySynthetic", true);
            var group = MakeEntry("demo.region", "", AtlasAnatomyKind.Group,
                "Synthetic test region", "Grouping only, not medical anatomy.",
                Vector3.zero);
            var anchor = MakeEntry("demo.anchor", "demo.region",
                AtlasAnatomyKind.Structure, "Anchor cube",
                "Identical counterpart in both synthetic variants.",
                new Vector3(-1.6f, 0f, 0f));
            var route = MakeEntry("demo.route", "demo.region",
                AtlasAnatomyKind.Structure, "Route capsule",
                "Synthetic example of an explicitly declared geometric difference.",
                new Vector3(1.2f, 0f, 0f));
            var extra = MakeEntry(modified ? "demo.right-only" : "demo.left-only",
                "demo.region", AtlasAnatomyKind.Structure,
                modified ? "Right-only cylinder" : "Left-only sphere",
                "A one-sided synthetic structure, not an anatomical claim.",
                new Vector3(0f, 0f, 1.4f));

            var entries = new[] { group, anchor, route, extra };
            for (int i = 0; i < entries.Length; i++)
            {
                AssetDatabase.CreateAsset(entries[i],
                    Root + "/" + side + "Entries/" + i + ".asset");
            }
            MakePrefab(anchor, PrimitiveType.Cube, side + "Anchor", side,
                material, Vector3.one);
            MakePrefab(route, PrimitiveType.Capsule, side + "Route", side,
                material, modified ? new Vector3(0.9f, 1.45f, 0.9f) : Vector3.one);
            MakePrefab(extra, modified ? PrimitiveType.Cylinder : PrimitiveType.Sphere,
                side + "Extra", side, material, Vector3.one * 0.8f);

            var serial = new SerializedObject(pack);
            var list = serial.FindProperty("entries");
            list.arraySize = entries.Length;
            for (int i = 0; i < entries.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = entries[i];
            serial.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(pack, Root + "/" + side + "Pack.asset");
            return pack;
        }

        private static AtlasAnatomyAsset MakeEntry(string id, string parentId,
            AtlasAnatomyKind kind, string name, string description, Vector3 placement)
        {
            var asset = ScriptableObject.CreateInstance<AtlasAnatomyAsset>();
            SetString(asset, "stableId", id);
            SetString(asset, "parentId", parentId);
            SetString(asset, "displayName", name);
            SetString(asset, "description", description);
            SetString(asset, "keywords", "synthetic demo comparison");
            SetEnum(asset, "kind", (int)kind);
            SetVector(asset, "editorPlacement", placement);
            if (kind == AtlasAnatomyKind.Structure)
            {
                var serial = new SerializedObject(asset);
                var source = serial.FindProperty("source");
                source.FindPropertyRelative("title").stringValue =
                    "Generated Unity primitives (synthetic only)";
                source.FindPropertyRelative("citation").stringValue =
                    "Generated by Medical Atlas synthetic variation editor tool.";
                source.FindPropertyRelative("license").stringValue =
                    "Internal demonstration only";
                source.FindPropertyRelative("attribution").stringValue =
                    "Medical Atlas synthetic preview";
                serial.ApplyModifiedPropertiesWithoutUndo();
            }
            return asset;
        }

        private static void MakePrefab(AtlasAnatomyAsset entry, PrimitiveType primitive,
            string name, string side, UnityEngine.Material material, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            try
            {
                go.transform.localScale = scale;
                var stand = go.AddComponent<AtlasStandObject>();
                SetString(stand, "structureId", entry.Id);
                var renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                var prefab = PrefabUtility.SaveAsPrefabAsset(go,
                    Root + "/" + side + "Prefabs/" + name + ".prefab");
                if (prefab == null)
                    throw new InvalidOperationException("Prefab save failed: " + name);
                SetReference(entry, "prefab", prefab);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static UnityEngine.Material Material(Shader shader, string name, Color color)
        {
            var result = new UnityEngine.Material(shader);
            if (result.HasProperty("_BaseColor")) result.SetColor("_BaseColor", color);
            else result.color = color;
            AssetDatabase.CreateAsset(result, Root + "/Materials/" + name + ".mat");
            return result;
        }

        private static void SetMapping(SerializedProperty row, string leftId,
            string rightId, AtlasVariationKind kind, string note)
        {
            row.FindPropertyRelative("leftId").stringValue = leftId;
            row.FindPropertyRelative("rightId").stringValue = rightId;
            row.FindPropertyRelative("kind").enumValueIndex = (int)kind;
            row.FindPropertyRelative("note").stringValue = note;
        }

        private static SerializedProperty Field(UnityEngine.Object target, string name,
            out SerializedObject serialized)
        {
            serialized = new SerializedObject(target);
            var property = serialized.FindProperty(name);
            if (property == null)
                throw new InvalidOperationException("Missing serialized field: " + name);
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

        private static void SetReference(UnityEngine.Object target, string field,
            UnityEngine.Object value)
        {
            var p = Field(target, field, out var s);
            p.objectReferenceValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
