using System;
using System.Collections.Generic;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Stand
{
    /// <summary>
    /// Scene adapter: connects authored prefabs to the engine-independent session.
    /// The same session receives selections from both the list and raycast hits.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasStandController : MonoBehaviour
    {
        [SerializeField] private AtlasStandObject[] objects = Array.Empty<AtlasStandObject>();

        private readonly Dictionary<string, AtlasStandObject> objectById =
            new Dictionary<string, AtlasStandObject>(StringComparer.Ordinal);
        private AtlasSession session;
        private AtlasViewModel viewModel;

        public AtlasViewModel ViewModel => viewModel;
        public AtlasSession Session => session;

        private void Awake()
        {
            session = DemoCatalog.CreateSession();
            viewModel = new AtlasViewModel(session);

            foreach (var entry in objects)
            {
                if (entry == null || !session.Contains(entry.StructureId))
                {
                    Debug.LogError("Stand prefab binding is missing or has an unknown ID.", this);
                    continue;
                }

                if (objectById.ContainsKey(entry.StructureId))
                {
                    Debug.LogError("Duplicate stand prefab ID: " + entry.StructureId, entry);
                    continue;
                }

                objectById.Add(entry.StructureId, entry);
            }

            foreach (var definition in session.Structures)
            {
                if (!objectById.ContainsKey(definition.Id))
                    Debug.LogError("Stand prefab is missing for ID: " + definition.Id, this);
            }

            session.Changed += RefreshScene;
            RefreshScene();
        }

        public bool TrySelect(string id) => session != null && session.TrySelect(id);

        public bool TrySelectHit(Collider hit)
        {
            if (hit == null) return false;
            var objectComponent = hit.GetComponentInParent<AtlasStandObject>();
            return objectComponent != null && TrySelect(objectComponent.StructureId);
        }

        private void RefreshScene()
        {
            foreach (var pair in objectById)
            {
                var item = pair.Value;
                if (item == null) continue;
                var visible = session.IsVisible(pair.Key);
                if (item.gameObject.activeSelf != visible) item.gameObject.SetActive(visible);
                item.SetSelected(session.Selected != null && session.Selected.Id == pair.Key);
            }
        }

        private void OnDestroy()
        {
            if (session != null) session.Changed -= RefreshScene;
            viewModel?.Dispose();
        }
    }
}
