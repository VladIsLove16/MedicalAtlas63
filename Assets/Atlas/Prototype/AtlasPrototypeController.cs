using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Atlas.Core;
using Atlas.Stand;
using UnityEngine;

namespace Atlas.Prototype
{
    /// <summary>One scene adapter for the catalog, quiz, selection and 3D prefab visibility.</summary>
    [DisallowMultipleComponent]
    public sealed class AtlasPrototypeController : MonoBehaviour
    {
        private const string FavoritesKey = "medicalatlas.prototype.favorites.v1";
        [SerializeField] private AtlasStandObject[] objects = Array.Empty<AtlasStandObject>();

        private readonly Dictionary<string, AtlasStandObject> byId =
            new Dictionary<string, AtlasStandObject>(StringComparer.Ordinal);
        private string lastSavedFavorites;
        public AtlasWorkspace Workspace { get; private set; }

        private void Awake()
        {
            Workspace = new AtlasWorkspace(
                AtlasCatalog.CreateSyntheticDemo(), () => Time.realtimeSinceStartupAsDouble);

            foreach (var entry in objects)
            {
                if (entry == null || !Workspace.Catalog.Contains(entry.StructureId))
                {
                    Debug.LogError("Invalid or missing prototype prefab binding.", this);
                    continue;
                }
                if (byId.ContainsKey(entry.StructureId))
                {
                    Debug.LogError("Duplicate prototype binding: " + entry.StructureId, entry);
                    continue;
                }
                byId.Add(entry.StructureId, entry);
            }

            foreach (var entry in Workspace.Catalog.Entries)
                if (!byId.ContainsKey(entry.Id))
                    Debug.LogError("Prototype scene missing prefab ID: " + entry.Id, this);

            Workspace.Changed += Refresh;
            var raw = PlayerPrefs.GetString(FavoritesKey, "");
            if (!string.IsNullOrEmpty(raw))
                Workspace.ImportFavorites(raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
            Refresh();
        }

        public bool TrySelectHit(Collider collider)
        {
            if (collider == null || Workspace == null) return false;
            var structure = collider.GetComponentInParent<AtlasStandObject>();
            return structure != null && Workspace.Select(structure.StructureId);
        }

        /// <summary>
        /// Store anonymous quiz results in the application sandbox; no automatic sharing.
        /// An Android export/share UI can be added separately after device tests.
        /// </summary>
        public string SaveQuizCsv()
        {
            if (Workspace == null || !Workspace.Quiz.Completed) return null;
            var filename = "AtlasQuiz-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".csv";
            var path = Path.Combine(Application.persistentDataPath, filename);
            File.WriteAllText(path, AtlasQuizCsv.Serialize(Workspace.Quiz), new UTF8Encoding(true));
            Debug.Log("Medical Atlas training CSV saved: " + path, this);
            return path;
        }

        private void Refresh()
        {
            if (Workspace == null) return;

            foreach (var item in byId)
            {
                if (item.Value == null) continue;
                var visible = Workspace.Session.IsVisible(item.Key);
                if (item.Value.gameObject.activeSelf != visible)
                    item.Value.gameObject.SetActive(visible);
                item.Value.SetSelected(
                    Workspace.Mode == AtlasLearningMode.Explore &&
                    Workspace.SelectedId == item.Key);
            }

            var serialized = string.Join(";", Workspace.ExportFavorites());
            if (serialized != lastSavedFavorites)
            {
                lastSavedFavorites = serialized;
                if (PlayerPrefs.GetString(FavoritesKey, "") != serialized)
                {
                    PlayerPrefs.SetString(FavoritesKey, serialized);
                    PlayerPrefs.Save();
                }
            }
        }

        private void OnDestroy()
        {
            if (Workspace != null) Workspace.Changed -= Refresh;
        }
    }
}
