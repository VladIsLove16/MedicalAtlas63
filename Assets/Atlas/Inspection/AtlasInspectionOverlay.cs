using System;
using System.Collections.Generic;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Core;
using Atlas.Stand;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Atlas.Inspection
{
    /// <summary>
    /// Additive inspection overlay for a COPY of the original Content Preview.
    /// The authored UI, marker meshes and line renderer exist in the scene.
    /// Runtime does not instantiate any Canvas, prefab, marker or screen.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasInspectionOverlay : MonoBehaviour
    {
        [SerializeField] private AtlasContentPreviewController viewer;
        [SerializeField] private Camera inspectionCamera;
        [SerializeField] private AtlasStandObject[] sceneModels = Array.Empty<AtlasStandObject>();
        [SerializeField] private Transform firstMarker;
        [SerializeField] private Transform secondMarker;
        [SerializeField] private LineRenderer rulerLine;

        [SerializeField] private Text groupLabel;
        [SerializeField] private Text calibrationLabel;
        [SerializeField] private Text measurementLabel;
        [SerializeField] private Text opacityLabel;
        [SerializeField] private Button previousGroup;
        [SerializeField] private Button nextGroup;
        [SerializeField] private Button toggleGroup;
        [SerializeField] private Button isolateGroup;
        [SerializeField] private Button showAllGroups;
        [SerializeField] private Button toggleMeasure;
        [SerializeField] private Button clearMeasurement;
        [SerializeField] private Slider opacitySlider;

        private AtlasMeasurementSession measurements;
        private AtlasInspectionLayers layers;
        private AtlasOpacityPreview opacity;
        private readonly HashSet<string> sceneIds =
            new HashSet<string>(StringComparer.Ordinal);
        private int groupIndex;
        private bool measureMode;
        private bool initialized;

        public bool MeasureMode => measureMode;
        public AtlasDistanceReading LastReading =>
            measurements == null ? null : measurements.LastReading;

        /// <summary>Called by Unity Editor scene authoring before SaveScene.</summary>
        public void Bind(AtlasContentPreviewController preview,
            Camera camera, AtlasStandObject[] models,
            Transform markerOne, Transform markerTwo, LineRenderer line,
            Text groups, Text calibration, Text measurement, Text alpha,
            Button previous, Button next, Button toggle, Button isolate,
            Button all, Button measure, Button clear, Slider slider)
        {
            viewer = preview;
            inspectionCamera = camera;
            sceneModels = models;
            firstMarker = markerOne;
            secondMarker = markerTwo;
            rulerLine = line;
            groupLabel = groups;
            calibrationLabel = calibration;
            measurementLabel = measurement;
            opacityLabel = alpha;
            previousGroup = previous;
            nextGroup = next;
            toggleGroup = toggle;
            isolateGroup = isolate;
            showAllGroups = all;
            toggleMeasure = measure;
            clearMeasurement = clear;
            opacitySlider = slider;
        }

        private void Start()
        {
            if (viewer == null || viewer.Workspace == null ||
                viewer.ContentPack == null || inspectionCamera == null ||
                firstMarker == null || secondMarker == null ||
                rulerLine == null || groupLabel == null ||
                calibrationLabel == null || measurementLabel == null ||
                opacityLabel == null || previousGroup == null ||
                nextGroup == null || toggleGroup == null ||
                isolateGroup == null || showAllGroups == null ||
                toggleMeasure == null || clearMeasurement == null ||
                opacitySlider == null)
            {
                Debug.LogError("Atlas inspection: missing serialized scene references.", this);
                enabled = false;
                return;
            }

            try
            {
                var graph = viewer.ContentPack.BuildGraph();
                measurements = new AtlasMeasurementSession(graph);
                layers = new AtlasInspectionLayers(graph);
                foreach (var model in sceneModels)
                {
                    if (model == null || !sceneIds.Add(model.StructureId) ||
                        graph.Find(model.StructureId)?.Kind != AtlasAnatomyKind.Structure)
                        throw new InvalidOperationException(
                            "Duplicate, null or unknown inspection model binding.");
                }
                foreach (var record in graph.Records)
                    if (record.Kind == AtlasAnatomyKind.Structure &&
                        !sceneIds.Contains(record.Id))
                        throw new InvalidOperationException(
                            "Missing inspection model: " + record.Id);
                opacity = new AtlasOpacityPreview(sceneModels);
            }
            catch (Exception ex)
            {
                Debug.LogError("Atlas inspection failed to initialize (" +
                    ex.GetType().Name + "): " + ex.Message, this);
                enabled = false;
                return;
            }

            // Do not change the default Preview behavior in scenes that do not
            // contain this opt-in overlay. Only this scene gets the layer mask.
            viewer.ExtraVisibilityFilter = layers.IsStructureVisible;
            viewer.ViewRefreshed += HandlePreviewRefresh;
            previousGroup.onClick.AddListener(PreviousGroup);
            nextGroup.onClick.AddListener(NextGroup);
            toggleGroup.onClick.AddListener(ToggleGroup);
            isolateGroup.onClick.AddListener(IsolateGroup);
            showAllGroups.onClick.AddListener(ShowAllGroups);
            toggleMeasure.onClick.AddListener(ToggleMeasureMode);
            clearMeasurement.onClick.AddListener(ClearMeasurement);
            opacitySlider.minValue = 0.2f;
            opacitySlider.maxValue = 1f;
            opacitySlider.wholeNumbers = false;
            opacitySlider.SetValueWithoutNotify(1f);
            opacitySlider.onValueChanged.AddListener(ChangeOpacity);

            rulerLine.useWorldSpace = true;
            rulerLine.positionCount = 2;
            rulerLine.enabled = false;
            firstMarker.gameObject.SetActive(false);
            secondMarker.gameObject.SetActive(false);
            initialized = true;
            viewer.RefreshExtraVisibility();
            RefreshStatus();
        }

        private void Update()
        {
            if (!initialized || measurements == null) return;
            bool quiz = viewer.Workspace.Mode == AtlasLearningMode.Quiz;
            if (quiz && measureMode)
            {
                measureMode = false;
                viewer.AllowPointerSelection = true;
                ClearMeasurement();
            }
            toggleMeasure.interactable = !quiz && measurements.Calibration.IsUsable;
            if (!measureMode || quiz) return;
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame ||
                mouse.rightButton.isPressed ||
                EventSystem.current != null &&
                    EventSystem.current.IsPointerOverGameObject())
                return;

            var ray = inspectionCamera.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(ray, out var hit, 1000f)) return;
            var model = hit.collider.GetComponentInParent<AtlasStandObject>();
            if (model == null || !sceneIds.Contains(model.StructureId) ||
                !model.gameObject.activeInHierarchy ||
                !layers.IsStructureVisible(model.StructureId))
                return;
            try
            {
                bool completed = measurements.AddPoint(model.StructureId,
                    new AtlasPoint3(hit.point.x, hit.point.y, hit.point.z));
                var reading = measurements.LastReading;
                if (completed && reading != null)
                {
                    firstMarker.position = new Vector3(
                        (float)reading.First.X, (float)reading.First.Y,
                        (float)reading.First.Z);
                    secondMarker.position = hit.point;
                    firstMarker.gameObject.SetActive(true);
                    secondMarker.gameObject.SetActive(true);
                    rulerLine.SetPosition(0, firstMarker.position);
                    rulerLine.SetPosition(1, secondMarker.position);
                    rulerLine.enabled = true;
                }
                else
                {
                    firstMarker.position = hit.point;
                    firstMarker.gameObject.SetActive(true);
                    secondMarker.gameObject.SetActive(false);
                    rulerLine.enabled = false;
                }
                RefreshStatus();
            }
            catch (ArgumentOutOfRangeException)
            {
                // Very large/non-finite authored geometry must not be reported
                // as a valid physical measurement.
                ClearMeasurement();
                Debug.LogWarning("Atlas inspection: invalid ruler coordinates.", this);
            }
        }

        private void HandlePreviewRefresh()
        {
            opacity?.ReapplyAlphaAfterSelection();
        }

        private void ChangeOpacity(float value)
        {
            if (opacity == null) return;
            opacity.SetAlpha(value);
            RefreshStatus();
        }

        private void PreviousGroup() { StepGroup(-1); }
        private void NextGroup() { StepGroup(1); }

        private void StepGroup(int delta)
        {
            if (layers == null || layers.Groups.Count == 0) return;
            groupIndex = (groupIndex + delta + layers.Groups.Count) % layers.Groups.Count;
            RefreshStatus();
        }

        private void ToggleGroup()
        {
            if (layers == null || layers.Groups.Count == 0) return;
            var id = layers.Groups[groupIndex].Id;
            layers.SetGroupVisible(id, !layers.IsGroupVisible(id));
            RefreshLayers();
        }

        private void IsolateGroup()
        {
            if (layers == null || layers.Groups.Count == 0) return;
            layers.ShowGroupOnly(layers.Groups[groupIndex].Id);
            RefreshLayers();
        }

        private void ShowAllGroups()
        {
            if (layers == null) return;
            layers.ShowAll();
            RefreshLayers();
        }

        private void RefreshLayers()
        {
            ClearMeasurement();
            viewer.RefreshExtraVisibility();
            RefreshStatus();
        }

        private void ToggleMeasureMode()
        {
            if (measurements == null || !measurements.Calibration.IsUsable ||
                viewer.Workspace.Mode == AtlasLearningMode.Quiz) return;
            measureMode = !measureMode;
            viewer.AllowPointerSelection = !measureMode;
            ClearMeasurement();
            RefreshStatus();
        }

        private void ClearMeasurement()
        {
            measurements?.Clear();
            if (firstMarker != null) firstMarker.gameObject.SetActive(false);
            if (secondMarker != null) secondMarker.gameObject.SetActive(false);
            if (rulerLine != null) rulerLine.enabled = false;
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (layers == null || measurements == null) return;
            if (layers.Groups.Count > 0)
            {
                var group = layers.Groups[groupIndex];
                groupLabel.text = "Слой " + (groupIndex + 1) + "/" +
                    layers.Groups.Count + ": " + group.Name +
                    "\n" + (layers.IsGroupVisible(group.Id) ? "Включён" : "Выключен") +
                    " · видимых структур " + layers.CountVisibleStructures();
            }
            else groupLabel.text = "В наборе нет групп (слоёв).";
            previousGroup.interactable = layers.Groups.Count > 0;
            nextGroup.interactable = layers.Groups.Count > 0;
            toggleGroup.interactable = layers.Groups.Count > 0;
            isolateGroup.interactable = layers.Groups.Count > 0;

            var calibration = measurements.Calibration;
            calibrationLabel.text = calibration.IsUsable
                ? "Масштаб (из метаданных): " +
                  calibration.MetersPerUnityUnit.ToString("G5") +
                  " м/ед. Unity; " + calibration.CoordinateFrame +
                  "\nНЕ клинически калибровано; без проверки геометрии."
                : "Измерения отключены: " + calibration.Diagnostic;
            var reading = measurements.LastReading;
            measurementLabel.text = reading != null
                ? reading.FormatMillimeters() + " по прямой\n" +
                  reading.FirstStructureId + " → " + reading.SecondStructureId +
                  "\nПо точкам Collider, точность медицински НЕ проверена."
                : measurements.HasFirstPoint
                    ? "Точка 1: " + measurements.FirstStructureId +
                      "\nВыберите вторую точку на модели."
                    : measureMode
                        ? "Измерение: нажмите на две точки 3D-модели."
                        : "Измерение отключено. Нажмите «Линейка».";
            opacityLabel.text = "Непрозрачность: " +
                Math.Round(opacity == null ? 100f : opacity.Alpha * 100f) +
                "% · неподдерживаемых Renderer: " +
                (opacity == null ? 0 : opacity.UnsupportedRendererCount);
            toggleMeasure.interactable = calibration.IsUsable &&
                viewer.Workspace.Mode == AtlasLearningMode.Explore;
        }

        private void OnDisable()
        {
            initialized = false;
            if (viewer != null)
            {
                viewer.ViewRefreshed -= HandlePreviewRefresh;
                viewer.ExtraVisibilityFilter = null;
                viewer.AllowPointerSelection = true;
            }
            if (previousGroup != null) previousGroup.onClick.RemoveListener(PreviousGroup);
            if (nextGroup != null) nextGroup.onClick.RemoveListener(NextGroup);
            if (toggleGroup != null) toggleGroup.onClick.RemoveListener(ToggleGroup);
            if (isolateGroup != null) isolateGroup.onClick.RemoveListener(IsolateGroup);
            if (showAllGroups != null) showAllGroups.onClick.RemoveListener(ShowAllGroups);
            if (toggleMeasure != null) toggleMeasure.onClick.RemoveListener(ToggleMeasureMode);
            if (clearMeasurement != null) clearMeasurement.onClick.RemoveListener(ClearMeasurement);
            if (opacitySlider != null)
                opacitySlider.onValueChanged.RemoveListener(ChangeOpacity);
            opacity?.Dispose();
            opacity = null;
            if (viewer != null && viewer.isActiveAndEnabled && viewer.Workspace != null)
                viewer.RefreshExtraVisibility();
        }
    }
}
