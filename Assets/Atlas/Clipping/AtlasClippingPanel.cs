using System;
using Atlas.Content.Preview;
using Atlas.Core;
using Atlas.Stand;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Clipping
{
    /// <summary>
    /// A serialized UI/controller for a COPY of a Content Preview scene.
    /// Plane is world-aligned X/Y/Z, with normalized offset and reversible
    /// direction; it clips fragments but DOES NOT reconstruct closed surfaces.
    ///
    /// The original Renderer materials are restored when clipping is turned
    /// off or the component is disabled. Neither this nor the shader edits
    /// mesh vertices or source assets.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasClippingPanel : MonoBehaviour
    {
        [SerializeField] private AtlasContentPreviewController viewer;
        [SerializeField] private AtlasStandObject[] modelInstances =
            Array.Empty<AtlasStandObject>();
        [SerializeField] private Shader clippingShader;
        [SerializeField] private LineRenderer planeFrame;
        [SerializeField] private Text status;
        [SerializeField] private Text warning;
        [SerializeField] private Button axisX;
        [SerializeField] private Button axisY;
        [SerializeField] private Button axisZ;
        [SerializeField] private Button invert;
        [SerializeField] private Button enableClipping;
        [SerializeField] private Button reset;
        [SerializeField] private Slider offsetSlider;

        private AtlasClippingSession session;
        private AtlasPlaneClippingRenderer materials;
        private bool previousQuiz;
        private float frameExtent;
        private bool ready;

        public AtlasClippingSession Session => session;

        /// <summary>Editor authoring only; all references serialized in scene.</summary>
        public void Bind(
            AtlasContentPreviewController preview,
            AtlasStandObject[] models, Shader shader, LineRenderer frame,
            Text readout, Text limitations,
            Button x, Button y, Button z, Button reverse,
            Button toggle, Button resetButton, Slider position)
        {
            viewer = preview;
            modelInstances = models;
            clippingShader = shader;
            planeFrame = frame;
            status = readout;
            warning = limitations;
            axisX = x;
            axisY = y;
            axisZ = z;
            invert = reverse;
            enableClipping = toggle;
            reset = resetButton;
            offsetSlider = position;
        }

        private void Start()
        {
            if (viewer == null || viewer.Workspace == null ||
                viewer.ContentPack == null || modelInstances == null ||
                modelInstances.Length == 0 || clippingShader == null ||
                planeFrame == null || status == null || warning == null ||
                axisX == null || axisY == null || axisZ == null ||
                invert == null || enableClipping == null || reset == null ||
                offsetSlider == null)
            {
                Debug.LogError(
                    "Atlas clipping: a required saved scene reference is missing.",
                    this);
                enabled = false;
                return;
            }

            try
            {
                var bounds = GetModelBounds(modelInstances);
                var center = bounds.center;
                // Diagonal half-span ensures all axis-aligned planes can travel
                // beyond the authored demo objects. This is SCENE size, not mm.
                frameExtent = Mathf.Max(0.5f, bounds.extents.magnitude * 1.15f);
                if (float.IsNaN(frameExtent) || float.IsInfinity(frameExtent) ||
                    frameExtent > 1e9f)
                    throw new InvalidOperationException("Invalid clipping bounds.");
                session = new AtlasClippingSession(
                    new AtlasPoint3(center.x, center.y, center.z), frameExtent);
                materials = new AtlasPlaneClippingRenderer(
                    modelInstances, clippingShader);
            }
            catch (Exception ex)
            {
                materials?.Dispose();
                Debug.LogError("Atlas clipping initialization failed (" +
                    ex.GetType().Name + "): " + ex.Message, this);
                status.text = "Сечение недоступно: " + ex.GetType().Name;
                warning.text = "Исходная сцена сохранена; материалы не изменены.";
                enabled = false;
                return;
            }

            offsetSlider.minValue = -1f;
            offsetSlider.maxValue = 1f;
            offsetSlider.wholeNumbers = false;
            offsetSlider.SetValueWithoutNotify(0f);
            offsetSlider.onValueChanged.AddListener(ChangeOffset);
            axisX.onClick.AddListener(SelectX);
            axisY.onClick.AddListener(SelectY);
            axisZ.onClick.AddListener(SelectZ);
            invert.onClick.AddListener(Flip);
            enableClipping.onClick.AddListener(Toggle);
            reset.onClick.AddListener(ResetPlane);

            planeFrame.useWorldSpace = true;
            planeFrame.loop = true;
            planeFrame.positionCount = 4;
            planeFrame.enabled = false;
            warning.text = "Визуальное отсечение треугольников URP. " +
                "Срез НЕ закрывается новой поверхностью. " +
                (viewer.ContentPack.IsSynthetic
                    ? "СИНТЕТИЧЕСКАЯ ДЕМОНСТРАЦИЯ — НЕ АНАТОМИЯ."
                    : "МЕДИЦИНСКАЯ ДОСТОВЕРНОСТЬ НЕ ПОДТВЕРЖДЕНА.");

            ready = true;
            previousQuiz = viewer.Workspace.Mode == AtlasLearningMode.Quiz;
            session.SetEnabled(!previousQuiz);
            Apply();
        }

        private static Bounds GetModelBounds(AtlasStandObject[] models)
        {
            var any = false;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var model in models)
            {
                if (model == null)
                    throw new InvalidOperationException("A model binding is null.");
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null) continue;
                    if (!any) { bounds = renderer.bounds; any = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
            }
            if (!any) throw new InvalidOperationException("No 3D surfaces to clip.");
            return bounds;
        }

        private void Update()
        {
            if (!ready || viewer == null || viewer.Workspace == null) return;
            bool quiz = viewer.Workspace.Mode == AtlasLearningMode.Quiz;
            if (quiz != previousQuiz)
            {
                previousQuiz = quiz;
                if (quiz) session.SetEnabled(false); // Never show quiz hints.
                Apply();
            }
        }

        private void SelectX() { SetAxis(AtlasClipAxis.X); }
        private void SelectY() { SetAxis(AtlasClipAxis.Y); }
        private void SelectZ() { SetAxis(AtlasClipAxis.Z); }

        private void SetAxis(AtlasClipAxis axis)
        {
            if (!ready || previousQuiz) return;
            session.SetAxis(axis);
            Apply();
        }

        private void ChangeOffset(float value)
        {
            if (!ready || previousQuiz) return;
            session.SetOffsetNormalized(value);
            Apply();
        }

        private void Flip()
        {
            if (!ready || previousQuiz) return;
            session.Flip();
            Apply();
        }

        private void Toggle()
        {
            if (!ready || previousQuiz) return;
            session.SetEnabled(!session.Enabled);
            Apply();
        }

        private void ResetPlane()
        {
            if (!ready || previousQuiz) return;
            session.Reset(); // Reset intentionally restores the original mesh view.
            offsetSlider.SetValueWithoutNotify(0f);
            Apply();
        }

        private void Apply()
        {
            if (!ready) return;
            try
            {
                var plane = session.Equation();
                var equation = new Vector4(
                    CheckedFloat(plane.X), CheckedFloat(plane.Y),
                    CheckedFloat(plane.Z), CheckedFloat(plane.D));
                materials.SetEnabled(session.Enabled, equation);
                // Visual clipping does not modify the Physics collider.
                // Discard selection hits on the visually removed half-space.
                viewer.ExtraHitPointFilter = session.Enabled
                    ? new Func<Vector3, bool>(IsHitVisible) : null;
                planeFrame.enabled = session.Enabled;
                if (session.Enabled) PositionFrame();
                status.text = "Плоскость: " + session.Axis +
                    " | " + (session.Enabled ? "включена" : "отключена") +
                    " | " + (session.Inverted ? "обратная сторона" : "прямая сторона") +
                    "\nСдвиг: " + session.OffsetNormalized.ToString("F2") +
                    " диапазона сцены (НЕ мм)" +
                    "\nОбъектов с материалами URP: " + materials.RendererCount;
                UpdateButtons();
            }
            catch (Exception ex)
            {
                Debug.LogError("Atlas clipping update failed (" +
                    ex.GetType().Name + "). Original materials restored.", this);
                try { materials?.Restore(); }
                catch (Exception restore)
                {
                    Debug.LogError("Atlas clipping restoration failed: " +
                        restore.GetType().Name, this);
                }
                if (planeFrame != null) planeFrame.enabled = false;
                ready = false;
                status.text = "Сечение отключено из-за ошибки. Проверьте Console.";
                enabled = false;
            }
        }

        private bool IsHitVisible(Vector3 worldPoint)
        {
            if (!ready || session == null) return true;
            try
            {
                return session.Keeps(new AtlasPoint3(
                    worldPoint.x, worldPoint.y, worldPoint.z));
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private static float CheckedFloat(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) ||
                Math.Abs(value) > float.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(value));
            return (float)value;
        }

        private void PositionFrame()
        {
            var p = session.PlaneCenter();
            var center = new Vector3(
                CheckedFloat(p.X), CheckedFloat(p.Y), CheckedFloat(p.Z));
            Vector3 a, b;
            switch (session.Axis)
            {
                case AtlasClipAxis.X:
                    a = Vector3.up;
                    b = Vector3.forward;
                    break;
                case AtlasClipAxis.Y:
                    a = Vector3.right;
                    b = Vector3.forward;
                    break;
                default:
                    a = Vector3.right;
                    b = Vector3.up;
                    break;
            }
            float span = frameExtent;
            planeFrame.SetPosition(0, center + (a + b) * span);
            planeFrame.SetPosition(1, center + (a - b) * span);
            planeFrame.SetPosition(2, center + (-a - b) * span);
            planeFrame.SetPosition(3, center + (-a + b) * span);
        }

        private void UpdateButtons()
        {
            bool canEdit = !previousQuiz;
            axisX.interactable = canEdit;
            axisY.interactable = canEdit;
            axisZ.interactable = canEdit;
            invert.interactable = canEdit;
            enableClipping.interactable = canEdit;
            reset.interactable = canEdit;
            offsetSlider.interactable = canEdit;
        }

        private void OnDisable()
        {
            ready = false;
            if (axisX != null) axisX.onClick.RemoveListener(SelectX);
            if (axisY != null) axisY.onClick.RemoveListener(SelectY);
            if (axisZ != null) axisZ.onClick.RemoveListener(SelectZ);
            if (invert != null) invert.onClick.RemoveListener(Flip);
            if (enableClipping != null) enableClipping.onClick.RemoveListener(Toggle);
            if (reset != null) reset.onClick.RemoveListener(ResetPlane);
            if (offsetSlider != null)
                offsetSlider.onValueChanged.RemoveListener(ChangeOffset);
            if (planeFrame != null) planeFrame.enabled = false;
            if (viewer != null) viewer.ExtraHitPointFilter = null;
            materials?.Dispose();
            materials = null;
            // Reapply current selection colors to the original restored materials.
            if (viewer != null && viewer.isActiveAndEnabled &&
                viewer.Workspace != null)
                viewer.RefreshExtraVisibility();
        }
    }
}
