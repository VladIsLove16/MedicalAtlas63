using System;
using System.IO;
using System.Text;
using Atlas.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Research
{
    /// <summary>
    /// Explicit local-only reproducible frame-time capture for an independently
    /// authored scene. No network, accounts, personal/device ID or patient data.
    /// This does not claim GPU profiling or clinical latency certification.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasPerformanceRecorder : MonoBehaviour
    {
        [SerializeField] private string scenarioId = "synthetic.preview";
        [SerializeField] private Text status;
        [SerializeField] private Button begin;
        [SerializeField] private Button end;
        [SerializeField] private Button export;
        [SerializeField, Range(0f, 20f)] private float warmupSeconds = 2f;

        private AtlasFrameTimingCapture capture;
        private AtlasFrameTimingSummary summary;
        private bool hasRun;

        public void Bind(string id, Text statusText,
            Button startButton, Button stopButton, Button exportButton)
        {
            scenarioId = id;
            status = statusText;
            begin = startButton;
            end = stopButton;
            export = exportButton;
        }

        private void Awake()
        {
            if (string.IsNullOrWhiteSpace(scenarioId) || status == null ||
                begin == null || end == null || export == null)
            {
                Debug.LogError(
                    "Atlas research capture missing serialized scene bindings.", this);
                enabled = false;
                return;
            }
            capture = new AtlasFrameTimingCapture(warmupSeconds);
            begin.onClick.AddListener(Begin);
            end.onClick.AddListener(End);
            export.onClick.AddListener(Export);
            UpdateUi("Режим измерения готов. Нажмите «Старт».");
        }

        private void Begin()
        {
            capture.Start();
            summary = null;
            hasRun = true;
            UpdateUi("Идёт запись: сначала прогрев, затем времена кадров.");
        }

        private void End()
        {
            if (!capture.Recording) return;
            capture.Stop();
            try
            {
                summary = capture.Summarize();
                UpdateUi(SummaryText(summary));
            }
            catch (InvalidOperationException)
            {
                summary = null;
                UpdateUi("Слишком мало кадров: повторите измерение.");
            }
        }

        private void Update()
        {
            if (capture == null || !capture.Recording) return;
            try
            {
                capture.Record(Time.unscaledDeltaTime);
                if (!capture.Recording)
                {
                    summary = capture.Summarize();
                    UpdateUi("Достигнут предел выборки. " + SummaryText(summary));
                }
            }
            catch (Exception ex)
            {
                capture.Stop();
                summary = null;
                UpdateUi("Запись остановлена: недопустимое время кадра.");
                Debug.LogWarning("Atlas capture: rejected frame interval (" +
                    ex.GetType().Name + ").", this);
            }
        }

        private static string SummaryText(AtlasFrameTimingSummary s) =>
            s.Frames + " кадров | FPS (по среднему): " +
            s.MeanFps.ToString("F1") +
            "\nMean " + s.MeanMilliseconds.ToString("F2") +
            " ms | p95 " + s.P95Milliseconds.ToString("F2") +
            " ms | worst " + s.WorstMilliseconds.ToString("F2") + " ms";

        private void Export()
        {
            if (summary == null)
            {
                UpdateUi("Сначала завершите измерение (минимум 5 кадров).");
                return;
            }
            try
            {
                var folder = Path.Combine(Application.persistentDataPath,
                    "MedicalAtlas", "Research");
                Directory.CreateDirectory(folder);
                var filename = "AtlasFrames-" +
                    DateTime.UtcNow.ToString("yyyyMMdd-HHmmss",
                        System.Globalization.CultureInfo.InvariantCulture) +
                    "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".csv";
                var path = Path.Combine(folder, filename);
                var builder = new StringBuilder(capture.ExportCsv(scenarioId));
                builder.AppendLine("unity_version," + Application.unityVersion);
                builder.AppendLine("platform," + Application.platform);
                builder.AppendLine("graphics_api," + SystemInfo.graphicsDeviceType);
                builder.AppendLine("play_mode,Editor_or_Player_not_independently_verified");
                builder.AppendLine("experiment_caution,Frame intervals are not GPU timings");
                File.WriteAllText(path, builder.ToString(), new UTF8Encoding(true));
                UpdateUi("CSV сохранён локально: MedicalAtlas/Research/" +
                    filename + "\n" + SummaryText(summary));
            }
            catch (Exception ex)
            {
                UpdateUi("Не удалось записать CSV; исходные данные в памяти.");
                Debug.LogWarning("Atlas research CSV error: " +
                    ex.GetType().Name, this);
            }
        }

        private void UpdateUi(string description)
        {
            if (status != null) status.text = description;
            if (begin != null) begin.interactable =
                capture != null && !capture.Recording;
            if (end != null) end.interactable =
                capture != null && capture.Recording;
            if (export != null) export.interactable =
                summary != null && capture != null && !capture.Recording;
        }

        private void OnDisable()
        {
            if (capture != null) capture.Stop();
            if (begin != null) begin.onClick.RemoveListener(Begin);
            if (end != null) end.onClick.RemoveListener(End);
            if (export != null) export.onClick.RemoveListener(Export);
        }
    }
}
