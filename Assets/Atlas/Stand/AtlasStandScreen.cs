using System.ComponentModel;
using Atlas.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Stand
{
    /// <summary>
    /// Canvas/uGUI presenter. All UI GameObjects and references are serialized
    /// in the scene by the Editor authoring tool; nothing is built at runtime.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasStandScreen : MonoBehaviour
    {
        [Header("Canvas and input shielding")]
        [SerializeField] private Canvas canvas;
        [SerializeField] private RectTransform leftPanel;
        [SerializeField] private RectTransform rightPanel;

        [Header("Commands")]
        [SerializeField] private Button selectA;
        [SerializeField] private Button selectB;
        [SerializeField] private Button toggleVisibility;
        [SerializeField] private Button reset;

        [Header("Presentation")]
        [SerializeField] private Text title;
        [SerializeField] private Text description;
        [SerializeField] private Text stateLabel;
        [SerializeField] private Text visibilityLabel;

        [Header("Connections")]
        [SerializeField] private AtlasStandController stand;
        [SerializeField] private AtlasOrbitCamera orbitCamera;

        private static readonly Color IdleButton = new Color(0.18f, 0.29f, 0.39f);
        private static readonly Color SelectedButton = new Color(0.08f, 0.48f, 0.66f);
        private bool initialized;
        private bool bound;

        private void Start()
        {
            if (canvas == null || leftPanel == null || rightPanel == null ||
                selectA == null || selectB == null || toggleVisibility == null ||
                reset == null || title == null || description == null ||
                stateLabel == null || visibilityLabel == null ||
                stand == null || stand.ViewModel == null)
            {
                Debug.LogError("Medical Atlas Canvas has missing Inspector references.", this);
                enabled = false;
                return;
            }

            initialized = true;
            Bind();
        }

        private void OnEnable()
        {
            if (initialized) Bind();
        }

        private void Bind()
        {
            if (bound) return;
            selectA.onClick.AddListener(SelectA);
            selectB.onClick.AddListener(SelectB);
            toggleVisibility.onClick.AddListener(Toggle);
            reset.onClick.AddListener(OnResetClicked);
            stand.ViewModel.PropertyChanged += OnViewModelChanged;
            bound = true;
            Refresh();
        }

        private void SelectA() => stand.ViewModel.SelectStructure.Execute(DemoCatalog.ObjectAId);
        private void SelectB() => stand.ViewModel.SelectStructure.Execute(DemoCatalog.ObjectBId);
        private void Toggle() => stand.ViewModel.ToggleVisibility.Execute(null);

        private void OnResetClicked()
        {
            stand.ViewModel.ResetSession.Execute(null);
            if (orbitCamera != null) orbitCamera.ResetView();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args) => Refresh();

        private void Refresh()
        {
            var vm = stand.ViewModel;
            SetListButtonColor(selectA, vm.SelectedId == DemoCatalog.ObjectAId);
            SetListButtonColor(selectB, vm.SelectedId == DemoCatalog.ObjectBId);
            title.text = vm.SelectedName;
            description.text = vm.SelectedDescription;
            stateLabel.text = !vm.HasSelection ? "Не выбрано" :
                vm.IsSelectedVisible ? "Видим" : "Скрыт";
            visibilityLabel.text = vm.VisibilityActionText;
            toggleVisibility.interactable = vm.ToggleVisibility.CanExecute(null);
        }

        private static void SetListButtonColor(Button button, bool selected)
        {
            var colors = button.colors;
            colors.normalColor = selected ? SelectedButton : IdleButton;
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = selected
                ? new Color(0.12f, 0.54f, 0.70f)
                : new Color(0.23f, 0.35f, 0.44f);
            button.colors = colors;
        }

        /// <summary>
        /// Input System pointer coordinates are bottom-left-origin screen pixels.
        /// Canvas panels block both 3D picking and camera gestures.
        /// </summary>
        public bool IsOverControls(Vector2 screenPosition)
        {
            if (canvas == null || !canvas.isActiveAndEnabled) return false;
            var eventCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null : canvas.worldCamera;
            return (leftPanel != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(
                        leftPanel, screenPosition, eventCamera)) ||
                   (rightPanel != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(
                        rightPanel, screenPosition, eventCamera));
        }

        private void OnDisable()
        {
            if (!bound) return;
            selectA.onClick.RemoveListener(SelectA);
            selectB.onClick.RemoveListener(SelectB);
            toggleVisibility.onClick.RemoveListener(Toggle);
            reset.onClick.RemoveListener(OnResetClicked);
            if (stand != null && stand.ViewModel != null)
                stand.ViewModel.PropertyChanged -= OnViewModelChanged;
            bound = false;
        }
    }
}
