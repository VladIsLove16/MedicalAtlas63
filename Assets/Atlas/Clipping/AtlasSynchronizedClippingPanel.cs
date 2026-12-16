using System;
using System.Collections.Generic;
using Atlas.Content.Preview;
using Atlas.Core;
using Atlas.Stand;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Clipping
{
    /// <summary>
    /// One shared world-space clipping session applied atomically to the two
    /// already aligned viewport collections in AtlasVariationComparisonController.
    /// Both cameras and the anatomical correspondence controls remain owned
    /// by the existing Comparison viewer.
    ///
    /// Surface fragment clipping only: no filled mesh caps, no clinical slices,
    /// no automatic spatial registration and no mesh/asset mutation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasSynchronizedClippingPanel : MonoBehaviour
    {
        [SerializeField] private AtlasVariationComparisonController comparison;
        [SerializeField] private AtlasStandObject[] leftModels =
            Array.Empty<AtlasStandObject>();
        [SerializeField] private AtlasStandObject[] rightModels =
            Array.Empty<AtlasStandObject>();
        [SerializeField] private Shader clippingShader;
        [SerializeField] private LineRenderer leftFrame;
        [SerializeField] private LineRenderer rightFrame;
        [SerializeField] private Text status;
        [SerializeField] private Text limitations;
        [SerializeField] private Button axisX;
        [SerializeField] private Button axisY;
        [SerializeField] private Button axisZ;
        [SerializeField] private Button flip;
        [SerializeField] private Button toggle;
        [SerializeField] private Button reset;
        [SerializeField] private Slider offsetSlider;

        private AtlasSynchronizedClipping shared;
        private AtlasPlaneClippingRenderer rendererAdapter;
        private float frameExtent;
        private bool ready;

        public AtlasSynchronizedClipping StudyPlane => shared;

        /// <summary>Called only by Unity Editor scene authoring before SaveScene.</summary>
        public void Bind(AtlasVariationComparisonController viewer,
            AtlasStandObject[] left, AtlasStandObject[] right, Shader shader,
            LineRenderer leftOutline, LineRenderer rightOutline,
            Text planeStatus, Text warning,
            Button x, Button y, Button z, Button reverse, Button enabledButton,
            Button resetButton, Slider position)
        {
            comparison = viewer;
            leftModels = left;
            rightModels = right;
            clippingShader = shader;
            leftFrame = leftOutline;
            rightFrame = rightOutline;
            status = planeStatus;
            limitations = warning;
            axisX = x;
            axisY = y;
            axisZ = z;
            flip = reverse;
            toggle = enabledButton;
            reset = resetButton;
            offsetSlider = position;
        }

        private void Start()
        {
            if (comparison == null || comparison.Study == null ||
                leftFrame == null || rightFrame == null || status == null ||
                limitations == null || axisX == null || axisY == null ||
                axisZ == null || flip == null || toggle == null ||
                reset == null || offsetSlider == null ||
                leftModels == null || rightModels == null ||
                leftModels.Length == 0 || rightModels.Length == 0 ||
                clippingShader == null)
            {
                Debug.LogError(
                    "Atlas dual clipping: missing saved scene references.", this);
                enabled = false;
                return;
            }

            try
            {
                var study = comparison.Study;
                if (!study.Validate().IsValid)
                    throw new InvalidOperationException(
                        "Variation Study is invalid; validate both packs first.");

                // The Editor binds exactly the prefab instances that the
                // two-camera viewer itself uses. Do not silently clip a subset.
                CheckSameModels(leftModels, comparison.LeftInstances, "left");
                CheckSameModels(rightModels, comparison.RightInstances, "right");

                var bounds = WorldBounds(leftModels, rightModels);
                var center = bounds.center;
                frameExtent = Mathf.Max(0.5f, bounds.extents.magnitude * 1.15f);
                if (float.IsNaN(frameExtent) || float.IsInfinity(frameExtent) ||
                    frameExtent > 1e9f)
                    throw new InvalidOperationException(
                        "Invalid combined world-space scene bounds.");

                // Both packs must declare exactly compatible frame/units/scale.
                // This gate cannot verify actual model alignment or provenance.
                shared = AtlasSynchronizedClipping.Create(
                    study.LeftPack.BuildGraph(), study.RightPack.BuildGraph(),
                    study.RegionId,
                    new AtlasPoint3(center.x, center.y, center.z), frameExtent);

                var both = new List<AtlasStandObject>(
                    leftModels.Length + rightModels.Length);
                both.AddRange(leftModels);
                both.AddRange(rightModels);
                rendererAdapter = new AtlasPlaneClippingRenderer(
                    both, clippingShader);
            }
            catch (Exception ex)
            {
                rendererAdapter?.Dispose();
                rendererAdapter = null;
                status.text = "Синхронный срез недоступен: " + ex.GetType().Name;
                limitations.text = "Обе модели должны иметь согласованные " +
                    "координаты/единицы и URP-материалы. Исходные ассеты не изменены.";
                Debug.LogError("Atlas dual clipping initialization failed: " +
                    ex.GetType().Name + " (" + ex.Message + ").", this);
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
            flip.onClick.AddListener(Flip);
            toggle.onClick.AddListener(Toggle);
            reset.onClick.AddListener(ResetPlane);

            SetupFrame(leftFrame);
            SetupFrame(rightFrame);
            limitations.text = comparison.Study.IsSynthetic
                ? "СИНТЕТИЧЕСКАЯ ДЕМОНСТРАЦИЯ — НЕ АНАТОМИЯ. " +
                  "Общий срез показывает лишь отсечённые поверхности."
                : "СВЕРЬТЕ РЕГИСТРАЦИЮ ДВУХ МОДЕЛЕЙ СО СПЕЦИАЛИСТОМ. " +
                  "Совпадение метаданных не доказывает совмещение. " +
                  "Срезы НЕ закрываются новой поверхностью.";
            ready = true;
            shared.SharedPlane.SetEnabled(false);
            Apply();
        }

        private static void CheckSameModels(
            AtlasStandObject[] authored,
            IReadOnlyList<AtlasStandObject> active, string side)
        {
            if (authored.Length != active.Count)
                throw new InvalidOperationException(
                    "Mismatched " + side + " viewport model count.");
            var seen = new HashSet<AtlasStandObject>();
            for (int i = 0; i < authored.Length; i++)
            {
                if (authored[i] == null || active[i] == null ||
                    authored[i] != active[i] || !seen.Add(authored[i]))
                    throw new InvalidOperationException(
                        "Stale or duplicate " + side + " scene model bindings.");
            }
        }

        private static Bounds WorldBounds(AtlasStandObject[] left,
            AtlasStandObject[] right)
        {
            Bounds bounds = default(Bounds);
            bool any = false;
            foreach (var list in new[] { left, right })
            {
                foreach (var model in list)
                {
                    if (model == null)
                        throw new InvalidOperationException(
                            "Null model in synchronized clip preview.");
                    foreach (var item in model.GetComponentsInChildren<Renderer>(true))
                    {
                        if (item == null) continue;
                        if (!any) { bounds = item.bounds; any = true; }
                        else bounds.Encapsulate(item.bounds);
                    }
                }
            }
            if (!any)
                throw new InvalidOperationException(
                    "No renderers in synchronized comparison scene.");
            return bounds;
        }

        private static void SetupFrame(LineRenderer line)
        {
            line.useWorldSpace = true;
            line.positionCount = 4;
            line.loop = true;
            line.enabled = false;
        }

        private void SelectX() { SetAxis(AtlasClipAxis.X); }
        private void SelectY() { SetAxis(AtlasClipAxis.Y); }
        private void SelectZ() { SetAxis(AtlasClipAxis.Z); }

        private void SetAxis(AtlasClipAxis axis)
        {
            if (!ready) return;
            shared.SharedPlane.SetAxis(axis);
            Apply();
        }

        private void ChangeOffset(float value)
        {
            if (!ready) return;
            shared.SharedPlane.SetOffsetNormalized(value);
            Apply();
        }

        private void Flip()
        {
            if (!ready) return;
            shared.SharedPlane.Flip();
            Apply();
        }

        private void Toggle()
        {
            if (!ready) return;
            var plane = shared.SharedPlane;
            plane.SetEnabled(!plane.Enabled);
            Apply();
        }

        private void ResetPlane()
        {
            if (!ready) return;
            shared.SharedPlane.Reset(); // restores original full geometry
            offsetSlider.SetValueWithoutNotify(0f);
            Apply();
        }

        private void Apply()
        {
            if (!ready) return;
            try
            {
                var plane = shared.SharedPlane;
                var equation = shared.LeftEquation;
                var rightEquation = shared.RightEquation;
                // Both sides use exactly the same world equation and the same
                // shared adapter. No asynchronous per-side update or drift.
                if (equation.X != rightEquation.X ||
                    equation.Y != rightEquation.Y ||
                    equation.Z != rightEquation.Z ||
                    equation.D != rightEquation.D)
                    throw new InvalidOperationException(
                        "Two variants received non-identical clipping equations.");
                var vec = new Vector4(
                    CheckedFloat(equation.X), CheckedFloat(equation.Y),
                    CheckedFloat(equation.Z), CheckedFloat(equation.D));

                rendererAdapter.SetEnabled(plane.Enabled, vec);
                comparison.ExtraHitPointFilter = plane.Enabled
                    ? new Func<Vector3, bool>(HitIsVisible) : null;

                leftFrame.enabled = plane.Enabled;
                rightFrame.enabled = plane.Enabled;
                if (plane.Enabled) UpdateFrames();
                status.text = "ОБЩАЯ плоскость: " + plane.Axis + " · " +
                    (plane.Enabled ? "включена на обеих моделях" : "отключена") +
                    " · " + (plane.Inverted ? "обратная сторона" : "прямая сторона") +
                    "\nСдвиг: " + plane.OffsetNormalized.ToString("F2") +
                    " диапазона ОБЩЕЙ сцены (НЕ мм)" +
                    "\nRenderer: " + rendererAdapter.RendererCount +
                    " (2 варианта, 1 уравнение)";
            }
            catch (Exception ex)
            {
                Debug.LogError("Atlas dual clipping failed (" +
                    ex.GetType().Name + "); restoring original materials.", this);
                try { rendererAdapter?.Restore(); }
                catch (Exception restore)
                {
                    Debug.LogError("Atlas dual clipping restore failed (" +
                        restore.GetType().Name + ").", this);
                }
                ready = false;
                comparison.ExtraHitPointFilter = null;
                leftFrame.enabled = false;
                rightFrame.enabled = false;
                status.text = "Синхронное сечение отключено из-за ошибки.";
                enabled = false;
            }
        }

        private bool HitIsVisible(Vector3 worldPoint)
        {
            if (!ready || shared == null) return true;
            try
            {
                return shared.SharedPlane.Keeps(new AtlasPoint3(
                    worldPoint.x, worldPoint.y, worldPoint.z));
            }
            catch (ArgumentOutOfRangeException) { return false; }
        }

        private static float CheckedFloat(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) ||
                Math.Abs(value) > float.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(value));
            return (float)value;
        }

        private void UpdateFrames()
        {
            var plane = shared.SharedPlane;
            var p = plane.PlaneCenter();
            var center = new Vector3(
                CheckedFloat(p.X), CheckedFloat(p.Y), CheckedFloat(p.Z));
            Vector3 a, b;
            switch (plane.Axis)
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
            var extent = frameExtent;
            var c0 = center + (a + b) * extent;
            var c1 = center + (a - b) * extent;
            var c2 = center + (-a - b) * extent;
            var c3 = center + (-a + b) * extent;
            foreach (var line in new[] { leftFrame, rightFrame })
            {
                line.SetPosition(0, c0);
                line.SetPosition(1, c1);
                line.SetPosition(2, c2);
                line.SetPosition(3, c3);
            }
        }

        private void OnDisable()
        {
            ready = false;
            if (axisX != null) axisX.onClick.RemoveListener(SelectX);
            if (axisY != null) axisY.onClick.RemoveListener(SelectY);
            if (axisZ != null) axisZ.onClick.RemoveListener(SelectZ);
            if (flip != null) flip.onClick.RemoveListener(Flip);
            if (toggle != null) toggle.onClick.RemoveListener(Toggle);
            if (reset != null) reset.onClick.RemoveListener(ResetPlane);
            if (offsetSlider != null)
                offsetSlider.onValueChanged.RemoveListener(ChangeOffset);
            if (comparison != null) comparison.ExtraHitPointFilter = null;
            if (leftFrame != null) leftFrame.enabled = false;
            if (rightFrame != null) rightFrame.enabled = false;
            rendererAdapter?.Dispose();
            rendererAdapter = null;
        }
    }
}
