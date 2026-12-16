using System;
using System.Collections.Generic;
using Atlas.Content;
using Atlas.Core;
using Atlas.Stand;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Atlas.Content.Preview
{
    /// <summary>
    /// Editor-authored demonstration scene adapter. All UI elements and 3D prefabs
    /// are serialized into a separate scene; no runtime scene/UI generation.
    /// This is a technical viewer, not a medical review tool.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasContentPreviewController : MonoBehaviour
    {
        [SerializeField] private AtlasAnatomyPack contentPack;
        [SerializeField] private AtlasStandObject[] modelInstances = Array.Empty<AtlasStandObject>();
        [SerializeField] private Camera previewCamera;
        [SerializeField] private Transform orbitCenter;
        [SerializeField] private Text title;
        [SerializeField] private Text selection;
        [SerializeField] private Text instructions;
        [SerializeField] private Button previous;
        [SerializeField] private Button next;
        [SerializeField] private Button visibility;
        [SerializeField] private Button isolate;
        [SerializeField] private Button showAll;
        [SerializeField] private Button reset;

        private readonly Dictionary<string, AtlasStandObject> bindings =
            new Dictionary<string, AtlasStandObject>(StringComparer.Ordinal);
        private AtlasWorkspace workspace;
        private float yaw;
        private float pitch = 12f;
        private float distance = 7f;

        public AtlasAnatomyPack ContentPack => contentPack;
        public AtlasWorkspace Workspace => workspace;

        /// <summary>
        /// Optional, non-destructive scene overlay integration. Default mode is
        /// identical to the existing Preview scene without an Inspection Panel.
        /// </summary>
        public bool AllowPointerSelection { get; set; } = true;
        public Func<string, bool> ExtraVisibilityFilter { get; set; }
        /// <summary>
        /// Optional world-hit filter for material-clipped views. The default
        /// one-hit selection remains unchanged in all other preview scenes.
        /// </summary>
        public Func<Vector3, bool> ExtraHitPointFilter { get; set; }
        public event Action ViewRefreshed;

        public void RefreshExtraVisibility() { Refresh(); }

        /// <summary>Called ONLY by Unity Editor scene authoring before SaveScene.</summary>
        public void Bind(AtlasAnatomyPack pack, AtlasStandObject[] objects,
            Camera camera, Transform center,
            Text titleText, Text selectedText, Text instructionText,
            Button previousButton, Button nextButton, Button visibilityButton,
            Button isolateButton, Button showAllButton, Button resetButton)
        {
            contentPack = pack;
            modelInstances = objects;
            previewCamera = camera;
            orbitCenter = center;
            title = titleText;
            selection = selectedText;
            instructions = instructionText;
            previous = previousButton;
            next = nextButton;
            visibility = visibilityButton;
            isolate = isolateButton;
            showAll = showAllButton;
            reset = resetButton;
        }

        private void Awake()
        {
            if (contentPack == null)
            {
                Debug.LogError("Atlas preview: no Content Pack assigned.", this);
                enabled = false;
                return;
            }

            try
            {
                workspace = new AtlasWorkspace(contentPack.BuildGraph().ToCatalog(),
                    () => Time.realtimeSinceStartupAsDouble);
            }
            catch (Exception ex)
            {
                Debug.LogError("Atlas preview: invalid content graph (" +
                    ex.GetType().Name + "). Validate the pack in Editor.", this);
                enabled = false;
                return;
            }

            foreach (var model in modelInstances)
            {
                if (model == null || !workspace.Catalog.Contains(model.StructureId) ||
                    bindings.ContainsKey(model.StructureId))
                {
                    Debug.LogError("Atlas preview: invalid, missing or duplicate model binding.", this);
                    continue;
                }
                bindings.Add(model.StructureId, model);
            }
            foreach (var entry in workspace.Catalog.Entries)
                if (!bindings.ContainsKey(entry.Id))
                    Debug.LogError("Atlas preview: no model for " + entry.Id, this);

            workspace.Changed += Refresh;
            if (previous != null) previous.onClick.AddListener(SelectPrevious);
            if (next != null) next.onClick.AddListener(SelectNext);
            if (visibility != null)
                visibility.onClick.AddListener(() => workspace.ToggleSelectedVisibility());
            if (isolate != null)
                isolate.onClick.AddListener(() => workspace.ToggleIsolation());
            if (showAll != null) showAll.onClick.AddListener(() => workspace.ShowAll());
            if (reset != null) reset.onClick.AddListener(ResetPreview);
            if (workspace.Catalog.Entries.Count > 0)
                workspace.Select(workspace.Catalog.Entries[0].Id);
            PositionCamera();
            Refresh();
        }

        private void Update()
        {
            if (workspace == null || previewCamera == null) return;
            var mouse = Mouse.current;
            if (mouse == null) return;
            if (mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                yaw += delta.x * 0.18f;
                pitch = Mathf.Clamp(pitch - delta.y * 0.18f, -75f, 75f);
                PositionCamera();
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance = Mathf.Clamp(distance * Mathf.Exp(-scroll * 0.001f), 1.25f, 30f);
                PositionCamera();
            }

            if (AllowPointerSelection && mouse.leftButton.wasPressedThisFrame &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                var ray = previewCamera.ScreenPointToRay(mouse.position.ReadValue());
                if (ExtraHitPointFilter == null)
                {
                    if (Physics.Raycast(ray, out var hit))
                    {
                        var model = hit.collider.GetComponentInParent<AtlasStandObject>();
                        if (model != null) workspace.Select(model.StructureId);
                    }
                }
                else
                {
                    // Material clipping does not modify Physics Colliders.
                    // Ignore known clipped-away hit points rather than
                    // selecting an invisible structure. RaycastAll order is
                    // undefined, so sort nearest-first.
                    var hits = Physics.RaycastAll(ray);
                    Array.Sort(hits, (first, second) =>
                        first.distance.CompareTo(second.distance));
                    foreach (var hit in hits)
                    {
                        var model = hit.collider.GetComponentInParent<AtlasStandObject>();
                        if (model == null || !model.gameObject.activeInHierarchy ||
                            !workspace.Catalog.Contains(model.StructureId) ||
                            !ExtraHitPointFilter(hit.point)) continue;
                        workspace.Select(model.StructureId);
                        break;
                    }
                }
            }
        }

        private void PositionCamera()
        {
            if (previewCamera == null) return;
            Vector3 center = orbitCenter == null ? Vector3.zero : orbitCenter.position;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            previewCamera.transform.position = center + rotation * new Vector3(0f, 0f, -distance);
            previewCamera.transform.LookAt(center);
        }

        private void SelectNext() { Step(1); }
        private void SelectPrevious() { Step(-1); }

        private void Step(int delta)
        {
            // Quiz answers must come from 3D selection, not the catalog buttons.
            if (workspace == null || workspace.Mode != AtlasLearningMode.Explore ||
                workspace.Catalog.Entries.Count == 0) return;
            var entries = workspace.Catalog.Entries;
            int current = 0;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Id == workspace.SelectedId) { current = i; break; }
            int nextIndex = (current + delta + entries.Count) % entries.Count;
            workspace.Select(entries[nextIndex].Id);
        }

        private void ResetPreview()
        {
            if (workspace == null || workspace.Mode != AtlasLearningMode.Explore) return;
            workspace.ResetView();
            yaw = 0f;
            pitch = 12f;
            distance = 7f;
            PositionCamera();
        }

        private void Refresh()
        {
            if (workspace == null) return;
            foreach (var item in bindings)
            {
                var model = item.Value;
                if (model == null) continue;
                bool visible = workspace.Session.IsVisible(item.Key) &&
                    (ExtraVisibilityFilter == null || ExtraVisibilityFilter(item.Key));
                if (model.gameObject.activeSelf != visible)
                    model.gameObject.SetActive(visible);
                model.SetSelected(workspace.Mode == AtlasLearningMode.Explore &&
                    item.Key == workspace.SelectedId);
            }

            if (title != null)
                title.text = "Medical Atlas | " + contentPack.PackId +
                    (contentPack.IsSynthetic ? "\nSYNTHETIC DEMO — NOT ANATOMY" :
                        "\nDRAFT CONTENT — EXPERT REVIEW REQUIRED");
            bool quizMode = workspace.Mode == AtlasLearningMode.Quiz;
            var selected = workspace.Selected;
            if (selection != null)
                selection.text = quizMode ? "TRAINING MODE\nIdentify the requested object in 3D." :
                    selected == null ? "Nothing selected" :
                    selected.Name + "\n" + selected.Id + "\n\n" + selected.Description +
                    "\nGroup: " + selected.Group;
            if (previous != null) previous.interactable = !quizMode;
            if (next != null) next.interactable = !quizMode;
            if (visibility != null) visibility.interactable = !quizMode && selected != null;
            if (isolate != null) isolate.interactable = !quizMode && selected != null;
            if (showAll != null) showAll.interactable = !quizMode;
            if (reset != null) reset.interactable = !quizMode;
            if (instructions != null)
                instructions.text = quizMode ?
                    "Click a 3D object to answer | Right drag: orbit | Wheel: zoom" :
                    "Left click: select | Right drag: orbit | Wheel: zoom" +
                    "\nVisible models: " + VisibleCount() + " / " + bindings.Count +
                    (workspace.IsIsolated ? " | Isolated" : "");
            ViewRefreshed?.Invoke();
        }

        private int VisibleCount()
        {
            int n = 0;
            foreach (var binding in bindings)
                if (workspace.Session.IsVisible(binding.Key)) n++;
            return n;
        }

        private void OnDestroy()
        {
            if (workspace != null) workspace.Changed -= Refresh;
            if (previous != null) previous.onClick.RemoveListener(SelectPrevious);
            if (next != null) next.onClick.RemoveListener(SelectNext);
            if (reset != null) reset.onClick.RemoveListener(ResetPreview);
        }
    }
}
