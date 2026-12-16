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
    /// Two viewport comparison with one shared orbit/zoom and one logical
    /// selection across manually mapped structures. Prefabs, cameras and Canvas
    /// are EDITOR-AUTHORED serialized objects, never generated at runtime.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasVariationComparisonController : MonoBehaviour
    {
        [SerializeField] private AtlasVariationStudyAsset study;
        [SerializeField] private AtlasStandObject[] leftModels = Array.Empty<AtlasStandObject>();
        [SerializeField] private AtlasStandObject[] rightModels = Array.Empty<AtlasStandObject>();
        [SerializeField] private Camera leftCamera;
        [SerializeField] private Camera rightCamera;
        [SerializeField] private Transform orbitCenter;
        [SerializeField] private Text leftLabel;
        [SerializeField] private Text rightLabel;
        [SerializeField] private Text details;
        [SerializeField] private Text controls;
        [SerializeField] private Button previous;
        [SerializeField] private Button next;
        [SerializeField] private Button differences;
        [SerializeField] private Button isolate;
        [SerializeField] private Button reset;

        private readonly Dictionary<string, AtlasStandObject> left =
            new Dictionary<string, AtlasStandObject>(StringComparer.Ordinal);
        private readonly Dictionary<string, AtlasStandObject> right =
            new Dictionary<string, AtlasStandObject>(StringComparer.Ordinal);
        private AtlasVariationComparison comparison;
        private int selectedIndex;
        private bool differencesOnly;
        private bool isolated;
        private float yaw;
        private float pitch = 15f;
        private float distance = 7f;
        private bool researchBlindMode;
        private bool researchHasFreshSelection;

        /// <summary>
        /// Opt-in task UI mode. Suppresses comparison classification, notes,
        /// navigation to authored answers and any pre-selected highlight.
        /// Default Comparison scenes are unaffected.
        /// </summary>
        public bool ResearchBlindMode => researchBlindMode;
        public bool HasFreshResearchSelection =>
            researchBlindMode && researchHasFreshSelection;

        public void SetResearchBlindMode(bool value)
        {
            researchBlindMode = value;
            differencesOnly = false;
            isolated = false;
            researchHasFreshSelection = false;
            if (comparison != null) Refresh();
        }

        public void ResetResearchSelection()
        {
            researchHasFreshSelection = false;
            if (comparison != null) Refresh();
        }

        public AtlasVariationStudyAsset Study => study;
        public IReadOnlyList<AtlasStandObject> LeftInstances => leftModels;
        public IReadOnlyList<AtlasStandObject> RightInstances => rightModels;
        public Camera LeftCamera => leftCamera;
        public Camera RightCamera => rightCamera;

        // Only installed by the optional synchronized clipping scene. The
        // standalone comparison viewer retains its original picking behavior.
        public Func<Vector3, bool> ExtraHitPointFilter { get; set; }
        public AtlasVariationMapping SelectedMapping =>
            comparison != null && comparison.Mappings.Count > 0
                ? comparison.Mappings[selectedIndex] : null;

        /// <summary>Call only from an Editor scene-authoring command.</summary>
        public void Bind(AtlasVariationStudyAsset asset,
            AtlasStandObject[] leftInstances, AtlasStandObject[] rightInstances,
            Camera firstCamera, Camera secondCamera, Transform center,
            Text firstLabel, Text secondLabel, Text description, Text help,
            Button previousButton, Button nextButton, Button differencesButton,
            Button isolateButton, Button resetButton)
        {
            study = asset;
            leftModels = leftInstances;
            rightModels = rightInstances;
            leftCamera = firstCamera;
            rightCamera = secondCamera;
            orbitCenter = center;
            leftLabel = firstLabel;
            rightLabel = secondLabel;
            details = description;
            controls = help;
            previous = previousButton;
            next = nextButton;
            differences = differencesButton;
            isolate = isolateButton;
            reset = resetButton;
        }

        private void Awake()
        {
            try
            {
                if (study == null)
                    throw new InvalidOperationException("Variation Study not assigned.");
                comparison = study.BuildComparison();
                AddBindings(leftModels, left, true);
                AddBindings(rightModels, right, false);
                CheckBindings();
            }
            catch (Exception ex)
            {
                Debug.LogError("Atlas comparison initialization failed: " +
                    ex.GetType().Name + " (" + ex.Message + ").", this);
                enabled = false;
                return;
            }

            if (previous != null) previous.onClick.AddListener(Previous);
            if (next != null) next.onClick.AddListener(Next);
            if (differences != null) differences.onClick.AddListener(ToggleDifferences);
            if (isolate != null) isolate.onClick.AddListener(ToggleIsolation);
            if (reset != null) reset.onClick.AddListener(ResetView);
            PositionCameras();
            Refresh();
        }

        private void AddBindings(AtlasStandObject[] models,
            Dictionary<string, AtlasStandObject> destination, bool first)
        {
            var graph = first ? study.LeftPack.BuildGraph() : study.RightPack.BuildGraph();
            foreach (var model in models)
            {
                if (model == null || destination.ContainsKey(model.StructureId) ||
                    graph.Find(model.StructureId) == null)
                    throw new InvalidOperationException("Invalid or duplicate 3D prefab binding.");
                destination.Add(model.StructureId, model);
            }
        }

        private void CheckBindings()
        {
            foreach (var map in comparison.Mappings)
            {
                if (map.LeftId.Length > 0 && !left.ContainsKey(map.LeftId))
                    throw new InvalidOperationException("Missing left scene prefab: " + map.LeftId);
                if (map.RightId.Length > 0 && !right.ContainsKey(map.RightId))
                    throw new InvalidOperationException("Missing right scene prefab: " + map.RightId);
            }
        }

        private void Update()
        {
            if (comparison == null) return;
            var mouse = Mouse.current;
            if (mouse == null) return;

            if (mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                yaw += delta.x * 0.18f;
                pitch = Mathf.Clamp(pitch - delta.y * 0.18f, -75f, 75f);
                PositionCameras();
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance = Mathf.Clamp(distance * Mathf.Exp(-scroll * 0.001f),
                    1.25f, 30f);
                PositionCameras();
            }
            if (mouse.leftButton.wasPressedThisFrame &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                var point = mouse.position.ReadValue();
                if (TryPick(leftCamera, point, 29, left, true)) return;
                TryPick(rightCamera, point, 30, right, false);
            }
        }

        private bool TryPick(Camera cam, Vector2 point, int layer,
            Dictionary<string, AtlasStandObject> bindings, bool first)
        {
            if (cam == null || !cam.pixelRect.Contains(point)) return false;
            var ray = cam.ScreenPointToRay(point);
            if (ExtraHitPointFilter == null)
            {
                if (!Physics.Raycast(ray, out var hit, 1000f, 1 << layer))
                    return false;
                return SelectHit(hit, bindings, first);
            }

            // Clipping is visual and does not change Colliders. A shared
            // optional half-space filter skips invisible hit points. We MUST
            // sort RaycastAll results: Unity does not guarantee their order.
            var hits = Physics.RaycastAll(ray, 1000f, 1 << layer);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (!ExtraHitPointFilter(hit.point)) continue;
                if (SelectHit(hit, bindings, first)) return true;
            }
            return false;
        }

        private bool SelectHit(RaycastHit hit,
            Dictionary<string, AtlasStandObject> bindings, bool first)
        {
            var stand = hit.collider.GetComponentInParent<AtlasStandObject>();
            if (stand == null || !stand.gameObject.activeInHierarchy ||
                !bindings.ContainsKey(stand.StructureId)) return false;
            var map = first ? comparison.ForLeft(stand.StructureId) :
                comparison.ForRight(stand.StructureId);
            if (map == null) return false;
            for (int i = 0; i < comparison.Mappings.Count; i++)
            {
                if (!ReferenceEquals(comparison.Mappings[i], map)) continue;
                selectedIndex = i;
                if (researchBlindMode) researchHasFreshSelection = true;
                isolated = false;
                Refresh();
                return true;
            }
            return false;
        }

        private void PositionCameras()
        {
            var center = orbitCenter == null ? Vector3.zero : orbitCenter.position;
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            var position = center + rotation * new Vector3(0f, 0f, -distance);
            if (leftCamera != null)
            {
                leftCamera.transform.position = position;
                leftCamera.transform.LookAt(center);
            }
            if (rightCamera != null)
            {
                rightCamera.transform.position = position;
                rightCamera.transform.LookAt(center);
            }
        }

        private void Previous() { Step(-1); }
        private void Next() { Step(1); }

        private void Step(int offset)
        {
            if (researchBlindMode || comparison == null ||
                comparison.Mappings.Count == 0) return;
            int attempts = 0;
            do
            {
                selectedIndex = (selectedIndex + offset +
                    comparison.Mappings.Count) % comparison.Mappings.Count;
                attempts++;
            }
            while (differencesOnly && !comparison.Mappings[selectedIndex].IsDifference &&
                attempts < comparison.Mappings.Count);
            Refresh();
        }

        private void ToggleDifferences()
        {
            if (researchBlindMode) return;
            differencesOnly = !differencesOnly;
            if (differencesOnly && comparison.Differences().Count > 0 &&
                !SelectedMapping.IsDifference) Step(1);
            Refresh();
        }

        private void ToggleIsolation()
        {
            if (researchBlindMode) return;
            isolated = !isolated;
            Refresh();
        }

        private void ResetView()
        {
            if (researchBlindMode) return;
            differencesOnly = false;
            isolated = false;
            selectedIndex = 0;
            yaw = 0f;
            pitch = 15f;
            distance = 7f;
            PositionCameras();
            Refresh();
        }

        private void Refresh()
        {
            var selected = SelectedMapping;
            if (selected == null) return;
            foreach (var mapping in comparison.Mappings)
            {
                bool show = (!differencesOnly || mapping.IsDifference) &&
                    (!isolated || ReferenceEquals(mapping, selected));
                bool highlight = ReferenceEquals(mapping, selected) &&
                    (!researchBlindMode || researchHasFreshSelection);
                ApplyState(left, mapping.LeftId, show, highlight);
                ApplyState(right, mapping.RightId, show, highlight);
            }
            string safety = study.IsSynthetic
                ? "SYNTHETIC DEMO — NOT ANATOMICAL CONTENT"
                : "DRAFT CONTENT — EXPERT REVIEW IS REQUIRED";
            if (leftLabel != null) leftLabel.text = study.LeftTitle;
            if (rightLabel != null) rightLabel.text = study.RightTitle;
            if (previous != null) previous.interactable = !researchBlindMode;
            if (next != null) next.interactable = !researchBlindMode;
            if (differences != null) differences.interactable = !researchBlindMode;
            if (isolate != null) isolate.interactable = !researchBlindMode;
            if (reset != null) reset.interactable = !researchBlindMode;
            if (details != null)
                details.text = researchBlindMode
                    ? safety + "\nИсследовательское задание: выберите объект " +
                      "непосредственно в 3D. Скрыты классификация и авторские заметки."
                    : safety + "\n" +
                      (selectedIndex + 1) + "/" + comparison.Mappings.Count + "  " +
                      selected.Kind + "\nLEFT: " +
                      (selected.LeftId.Length > 0 ? selected.LeftId : "absent") +
                      "      RIGHT: " +
                      (selected.RightId.Length > 0 ? selected.RightId : "absent") +
                      "\n" + selected.Note;
            if (controls != null)
                controls.text = researchBlindMode
                    ? "Исследование: выбор кликом по 3D | Поворот и масштаб доступны" +
                      "\nОтличия и авторские аннотации скрыты до окончания серии."
                    : "Left click: select | Right drag: orbit both | Wheel: zoom both" +
                      "\nDifferences: " + (differencesOnly ? "ON" : "OFF") +
                      " | Isolate: " + (isolated ? "ON" : "OFF") +
                      " | No automatic diagnosis or mesh registration";
        }

        private static void ApplyState(Dictionary<string, AtlasStandObject> bindings,
            string id, bool show, bool selected)
        {
            if (id.Length == 0 || !bindings.TryGetValue(id, out var item) || item == null)
                return;
            if (item.gameObject.activeSelf != show) item.gameObject.SetActive(show);
            item.SetSelected(selected);
        }

        private void OnDestroy()
        {
            if (previous != null) previous.onClick.RemoveListener(Previous);
            if (next != null) next.onClick.RemoveListener(Next);
            if (differences != null) differences.onClick.RemoveListener(ToggleDifferences);
            if (isolate != null) isolate.onClick.RemoveListener(ToggleIsolation);
            if (reset != null) reset.onClick.RemoveListener(ResetView);
        }
    }
}
