using UnityEngine;

namespace Atlas.Stand
{
    /// <summary>Attach to the root of an authored prefab; ID is also used by the catalog.</summary>
    [DisallowMultipleComponent]
    public sealed class AtlasStandObject : MonoBehaviour
    {
        [SerializeField] private string structureId;
        [SerializeField] private Color normalColor = new Color(0.25f, 0.75f, 0.95f);
        [SerializeField] private Color selectedColor = new Color(1f, 0.78f, 0.23f);

        private Renderer[] renderers;

        public string StructureId => structureId;

        private void Awake() => renderers = GetComponentsInChildren<Renderer>(true);

        public void SetSelected(bool selected)
        {
            if (renderers == null) renderers = GetComponentsInChildren<Renderer>(true);
            var color = selected ? selectedColor : normalColor;
            foreach (var item in renderers)
            {
                if (item == null) continue;
                var properties = new MaterialPropertyBlock();
                item.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", color);
                item.SetPropertyBlock(properties);
            }
        }
    }
}
