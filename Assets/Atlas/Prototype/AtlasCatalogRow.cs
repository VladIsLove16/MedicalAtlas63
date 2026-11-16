using System;
using Atlas.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Prototype
{
    /// <summary>Serialized Canvas row prefab; only prefab instances are repeated at runtime.</summary>
    [DisallowMultipleComponent]
    public sealed class AtlasCatalogRow : MonoBehaviour
    {
        [SerializeField] private Button selectButton;
        [SerializeField] private Button favoriteButton;
        [SerializeField] private Text nameLabel;
        [SerializeField] private Text groupLabel;
        [SerializeField] private Text favoriteLabel;

        private string itemId;
        private Action<string> select;
        private Action<string> toggleFavorite;

        public void Bind(AtlasCatalogEntry item, bool favorite, bool selected,
            Action<string> onSelect, Action<string> onFavorite)
        {
            itemId = item.Id;
            select = onSelect;
            toggleFavorite = onFavorite;
            nameLabel.text = item.Name;
            groupLabel.text = item.Group;
            favoriteLabel.text = favorite ? "★" : "☆";
            var colors = selectButton.colors;
            colors.normalColor = selected ? new Color(0.07f, 0.48f, 0.64f)
                                          : new Color(0.15f, 0.27f, 0.37f);
            colors.selectedColor = colors.normalColor;
            selectButton.colors = colors;
        }

        private void OnEnable()
        {
            if (selectButton != null) selectButton.onClick.AddListener(HandleSelect);
            if (favoriteButton != null) favoriteButton.onClick.AddListener(HandleFavorite);
        }

        private void OnDisable()
        {
            if (selectButton != null) selectButton.onClick.RemoveListener(HandleSelect);
            if (favoriteButton != null) favoriteButton.onClick.RemoveListener(HandleFavorite);
        }

        private void HandleSelect() => select?.Invoke(itemId);
        private void HandleFavorite() => toggleFavorite?.Invoke(itemId);
    }
}
