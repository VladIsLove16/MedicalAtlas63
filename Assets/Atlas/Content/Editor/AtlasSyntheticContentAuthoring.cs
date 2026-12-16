using System;
using Atlas.Content;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEngine;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates ONLY a clearly marked synthetic test content pack in Unity Editor.
    /// No anatomy, medical names or external model licenses are fabricated.
    /// </summary>
    public static class AtlasSyntheticContentAuthoring
    {
        private const string Root = "Assets/Atlas/Content/Samples";
        private const string PackPath = Root + "/SyntheticSamplePack.asset";

        [MenuItem("Tools/Medical Atlas/Content/Create Synthetic Sample Pack")]
        public static void CreateSample()
        {
            EnsureFolder("Assets/Atlas/Content", "Samples");
            EnsureFolder(Root, "Prefabs");
            EnsureFolder(Root, "Materials");

            var paths = new[]
            {
                PackPath,
                Root + "/SyntheticRegion.asset",
                Root + "/SyntheticA.asset",
                Root + "/SyntheticB.asset",
                Root + "/SyntheticC.asset",
                Root + "/Prefabs/SyntheticA.prefab",
                Root + "/Prefabs/SyntheticB.prefab",
                Root + "/Prefabs/SyntheticC.prefab",
                Root + "/Materials/SyntheticA.mat",
                Root + "/Materials/SyntheticB.mat",
                Root + "/Materials/SyntheticC.mat"
            };
            foreach (var path in paths)
                if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                {
                    EditorUtility.DisplayDialog("Medical Atlas",
                        "A synthetic sample asset already exists. Nothing was overwritten:\n" +
                        path, "OK");
                    return;
                }

            var pack = ScriptableObject.CreateInstance<AtlasAnatomyPack>();
            var region = MakeEntry("sample.region", "", AtlasAnatomyKind.Group,
                "Демонстрационная область", "Группа без 3D-модели.",
                "", null, Vector3.zero, null);

            var a = MakeEntry("sample.object-a", "sample.region",
                AtlasAnatomyKind.Structure, "Объект A",
                "Синтетический куб, не анатомический объект.", "куб", PrimitiveType.Cube,
                new Vector3(-1.5f, 0f, 0f), "sample.object-b");
            var b = MakeEntry("sample.object-b", "sample.region",
                AtlasAnatomyKind.Structure, "Объект B",
                "Синтетическая капсула, не анатомический объект.", "капсула",
                PrimitiveType.Capsule, Vector3.zero, "sample.object-c");
            var c = MakeEntry("sample.object-c", "sample.region",
                AtlasAnatomyKind.Structure, "Объект C",
                "Синтетическая сфера, не анатомический объект.", "сфера",
                PrimitiveType.Sphere, new Vector3(1.5f, 0f, 0f), null);

            AssetDatabase.CreateAsset(region, paths[1]);
            AssetDatabase.CreateAsset(a, paths[2]);
            AssetDatabase.CreateAsset(b, paths[3]);
            AssetDatabase.CreateAsset(c, paths[4]);

            var shapes = new[] { a, b, c };
            var primitives = new[] { PrimitiveType.Cube, PrimitiveType.Capsule, PrimitiveType.Sphere };
            var ids = new[] { "SyntheticA", "SyntheticB", "SyntheticC" };
            for (int i = 0; i < shapes.Length; i++)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    throw new InvalidOperationException("URP Lit shader not available.");
                var material = new Material(shader);
                material.SetColor("_BaseColor", Color.HSVToRGB(i * 0.25f + 0.52f, 0.57f, 0.91f));
                AssetDatabase.CreateAsset(material, Root + "/Materials/" + ids[i] + ".mat");

                var go = GameObject.CreatePrimitive(primitives[i]);
                go.name = ids[i];
                var binder = go.AddComponent<AtlasStandObject>();
                Set(binder, "structureId", "sample.object-" + (char)('a' + i));
                go.GetComponent<Renderer>().sharedMaterial = material;
                var prefab = PrefabUtility.SaveAsPrefabAsset(
                    go, Root + "/Prefabs/" + ids[i] + ".prefab");
                UnityEngine.Object.DestroyImmediate(go);
                if (prefab == null) throw new InvalidOperationException("Could not save prefab " + ids[i]);
                Set(shapes[i], "prefab", prefab);
            }

            SetString(pack, "packId", "sample.synthetic.v1");
            SetBool(pack, "explicitlySynthetic", true);
            var serialized = new SerializedObject(pack);
            var entries = serialized.FindProperty("entries");
            var ordered = new[] { region, a, b, c };
            entries.arraySize = ordered.Length;
            for (int i = 0; i < ordered.Length; i++)
                entries.GetArrayElementAtIndex(i).objectReferenceValue = ordered[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.CreateAsset(pack, PackPath);
            AssetDatabase.SaveAssets();
            Selection.activeObject = pack;
            EditorGUIUtility.PingObject(pack);
            var problems = AtlasContentValidation.Check(pack);
            if (AtlasContentValidation.HasErrors(problems))
                throw new InvalidOperationException("Synthetic sample generated but is invalid. " +
                    string.Join("; ", problems));
            Debug.Log("Medical Atlas: synthetic demonstration content pack created at " +
                PackPath + ". NOT medically accurate; no external content has been imported.");
        }

        private static AtlasAnatomyAsset MakeEntry(string id, string parentId,
            AtlasAnatomyKind kind, string name, string description, string keywords,
            PrimitiveType? primitive, Vector3 placement, string relatedTarget)
        {
            var entry = ScriptableObject.CreateInstance<AtlasAnatomyAsset>();
            SetString(entry, "stableId", id);
            SetString(entry, "parentId", parentId);
            SetEnum(entry, "kind", (int)kind);
            SetString(entry, "displayName", name);
            SetString(entry, "description", description);
            SetString(entry, "keywords", keywords);
            SetVector(entry, "editorPlacement", placement);

            if (kind == AtlasAnatomyKind.Structure)
            {
                var serialized = new SerializedObject(entry);
                var source = serialized.FindProperty("source");
                source.FindPropertyRelative("title").stringValue =
                    "Generated Unity primitives (synthetic)";
                source.FindPropertyRelative("citation").stringValue =
                    "Created by Medical Atlas Editor content sample tool.";
                source.FindPropertyRelative("license").stringValue =
                    "Internal demonstration only";
                source.FindPropertyRelative("attribution").stringValue = "Medical Atlas demo";
                if (!string.IsNullOrEmpty(relatedTarget))
                {
                    var relations = serialized.FindProperty("relations");
                    relations.arraySize = 1;
                    var link = relations.GetArrayElementAtIndex(0);
                    link.FindPropertyRelative("kind").enumValueIndex =
                        (int)AtlasRelationType.AssociatedWith;
                    link.FindPropertyRelative("targetId").stringValue = relatedTarget;
                    link.FindPropertyRelative("note").stringValue =
                        "Synthetic demonstration relationship; not an anatomical claim.";
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            return entry;
        }

        private static void Set(UnityEngine.Object obj, string field, UnityEngine.Object value)
        {
            var s = new SerializedObject(obj);
            var prop = s.FindProperty(field);
            if (prop == null) throw new InvalidOperationException("Missing property " + field);
            prop.objectReferenceValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetString(UnityEngine.Object obj, string field, string value)
        {
            var s = new SerializedObject(obj);
            var prop = s.FindProperty(field);
            if (prop == null) throw new InvalidOperationException("Missing property " + field);
            prop.stringValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnum(UnityEngine.Object obj, string field, int value)
        {
            var s = new SerializedObject(obj);
            s.FindProperty(field).enumValueIndex = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(UnityEngine.Object obj, string field, bool value)
        {
            var s = new SerializedObject(obj);
            s.FindProperty(field).boolValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetVector(UnityEngine.Object obj, string field, Vector3 value)
        {
            var s = new SerializedObject(obj);
            s.FindProperty(field).vector3Value = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string root, string name)
        {
            if (!AssetDatabase.IsValidFolder(root + "/" + name))
                AssetDatabase.CreateFolder(root, name);
        }
    }
}
