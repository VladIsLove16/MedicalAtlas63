using System;
using System.IO;
using System.Text;
using Atlas.Content.Preview;
using Atlas.Core;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;

namespace Atlas.Research
{
    /// <summary>
    /// Explicit local benchmark of frame intervals (not CPU execution or GPU
    /// timestamps). The authored Canvas/button objects exist in the scene.
    ///
    /// No participant/patient IDs, timestamps, account data, upload or network.
    /// No background recording: Start -> Stop -> Save CSV by user action.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasResearchBenchmarkPanel : MonoBehaviour
    {
        [SerializeField] private AtlasVariationComparisonController viewer;
        [SerializeField] private string conditionId = "comparison";
        [SerializeField] private Text status;
        [SerializeField] private Text statistics;
        [SerializeField] private Text limitations;
        [SerializeField] private Button begin;
        [SerializeField] private Button stop;
        [SerializeField] private Button clear;
        [SerializeField] private Button save;
        [SerializeField] private int warmupFrames = 120;

        private readonly AtlasFrameBenchmark samples = new AtlasFrameBenchmark();
        private string savedStatus = "";
        private float refreshAfter;
        private float memoryAfter;
        private bool initialized;

        public void Bind(AtlasVariationComparisonController comparison,
            string condition, Text statusLabel, Text metricsLabel,
            Text warning, Button startButton, Button stopButton,
            Button clearButton, Button exportButton)
        {
            viewer = comparison;
            conditionId = condition;
            status = statusLabel;
            statistics = metricsLabel;
            limitations = warning;
            begin = startButton;
            stop = stopButton;
            clear = clearButton;
            save = exportButton;
        }

        private void Start()
        {
            if (viewer == null || viewer.Study == null ||
                status == null || statistics == null || limitations == null ||
                begin == null || stop == null || clear == null || save == null)
            {
                Debug.LogError(
                    "Atlas research benchmark: missing saved UI/viewer binding.", this);
                enabled = false;
                return;
            }

            try
            {
                // Start() runs after Registration Evidence Awake. If the
                // registered scene has gone stale, never measure a blank view.
                if (!viewer.isActiveAndEnabled)
                    throw new InvalidOperationException(
                        "Comparison is unavailable or registration evidence invalid.");
                warmupFrames = Mathf.Clamp(warmupFrames, 0, 6000);
                if (conditionId != "comparison" &&
                    conditionId != "synchronized_clipping" &&
                    conditionId != "registered_clipping")
                    throw new InvalidOperationException(
                        "Unknown benchmark condition.");
            }
            catch (Exception ex)
            {
                Debug.LogError("Atlas research benchmark init: " +
                    ex.GetType().Name, this);
                enabled = false;
                return;
            }

            begin.onClick.AddListener(Begin);
            stop.onClick.AddListener(Stop);
            clear.onClick.AddListener(Clear);
            save.onClick.AddListener(SaveCsv);
            limitations.text = "Исследовательский технический стенд: " +
                "не медицинская оценка.\n" +
                "Замер — unscaledDeltaTime, НЕ GPU time. " +
                "Сравнивайте при одинаковом устройстве, разрешении и задаче.";
            initialized = true;
            UpdateReadout();
        }

        private void Update()
        {
            if (!initialized || !samples.IsRecording) return;
            if (!viewer.isActiveAndEnabled)
            {
                samples.Stop();
                savedStatus = "Остановлено: Comparison viewer недоступен.";
                UpdateReadout();
                return;
            }

            samples.RecordFrame(Time.unscaledDeltaTime);
            if (Time.unscaledTime >= memoryAfter)
            {
                memoryAfter = Time.unscaledTime + 1f;
                samples.ObserveAllocatedMemory(Profiler.GetTotalAllocatedMemoryLong());
            }
            if (Time.unscaledTime >= refreshAfter ||
                !samples.IsRecording)
            {
                refreshAfter = Time.unscaledTime + .5f;
                UpdateReadout();
            }
        }

        private void Begin()
        {
            if (!initialized || samples.IsRecording ||
                !viewer.isActiveAndEnabled) return;
            samples.Start(warmupFrames);
            memoryAfter = Time.unscaledTime;
            refreshAfter = Time.unscaledTime;
            savedStatus = "Идёт запись. Завершите через «Стоп».";
            UpdateReadout();
        }

        private void Stop()
        {
            if (!initialized || !samples.IsRecording) return;
            samples.Stop();
            savedStatus = samples.HasReport ?
                "Запись остановлена. CSV готов к сохранению." :
                "Недостаточно данных: нужно минимум 60 валидных кадров.";
            UpdateReadout();
        }

        private void Clear()
        {
            if (!initialized || samples.IsRecording) return;
            samples.Reset();
            savedStatus = "Измерения очищены.";
            UpdateReadout();
        }

        private void SaveCsv()
        {
            if (!initialized || !samples.HasReport) return;
            try
            {
                var study = viewer.Study;
                var csv = samples.ToSummaryCsv(study.StudyId, conditionId);
                var dir = Path.Combine(Application.persistentDataPath,
                    "MedicalAtlas", "Research", "v1");
                Directory.CreateDirectory(dir);
                // No identifying title/timestamp/file overwrite.
                var path = Path.Combine(dir, "frame-" +
                    conditionId + "-" +
                    Guid.NewGuid().ToString("N").Substring(0, 12) + ".csv");
                File.WriteAllText(path, csv, new UTF8Encoding(true));
                savedStatus = "CSV сохранён локально: MedicalAtlas/Research/v1";
            }
            catch (Exception ex)
            {
                savedStatus = "Ошибка сохранения CSV. Данные не перезаписаны.";
                Debug.LogWarning("Atlas research CSV error: " +
                    ex.GetType().Name, this);
            }
            UpdateReadout();
        }

        private void UpdateReadout()
        {
            if (!initialized) return;
            status.text = "Сценарий: " + conditionId + "\n" +
                (samples.IsRecording ? "ЗАПИСЬ" :
                 samples.HasReport ? "ОСТАНОВЛЕНО" : "ГОТОВ К ЗАПУСКУ") +
                " · кадров " + samples.FramesRecorded +
                " · прогрев " + samples.WarmupFrames +
                " · некорректных " + samples.InvalidFrames +
                (string.IsNullOrEmpty(savedStatus) ? "" :
                 "\n" + savedStatus);
            if (samples.HasReport)
            {
                var s = samples.Summary();
                statistics.text = "Mean FPS: " + s.MeanFps.ToString("F1") +
                    " | mean: " + s.MeanFrameMilliseconds.ToString("F2") +
                    " ms | median: " + s.MedianFrameMilliseconds.ToString("F2") +
                    " ms\nP95: " + s.P95FrameMilliseconds.ToString("F2") +
                    " ms | max: " + s.MaxFrameMilliseconds.ToString("F2") +
                    " ms | peak Unity allocated: " +
                    s.PeakAllocatedMegabytes.ToString("F1") + " MiB";
            }
            else statistics.text = "Минимум 60 валидных кадров после прогрева.";
            begin.interactable = !samples.IsRecording;
            stop.interactable = samples.IsRecording;
            clear.interactable = !samples.IsRecording;
            save.interactable = samples.HasReport && !samples.IsRecording;
        }

        private void OnDisable()
        {
            samples.Stop();
            if (begin != null) begin.onClick.RemoveListener(Begin);
            if (stop != null) stop.onClick.RemoveListener(Stop);
            if (clear != null) clear.onClick.RemoveListener(Clear);
            if (save != null) save.onClick.RemoveListener(SaveCsv);
            initialized = false;
        }
    }
}
