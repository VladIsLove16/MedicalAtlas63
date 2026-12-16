using System;
using System.IO;
using System.Text;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Research
{
    /// <summary>
    /// Opt-in anonymized study-task runner. The authored Comparison scene is
    /// duplicated by the Editor and its existing mapping labels/hints are
    /// suppressed for the duration of a trial.
    ///
    /// Does NOT collect participant IDs, device IDs, timestamps, IP addresses,
    /// personal annotations or clinical outcomes. No implicit network send.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasResearchTaskPanel : MonoBehaviour
    {
        [SerializeField] private AtlasVariationComparisonController viewer;
        [SerializeField] private AtlasResearchTaskProtocolAsset protocol;
        [SerializeField] private Text heading;
        [SerializeField] private Text prompt;
        [SerializeField] private Text feedback;
        [SerializeField] private Text notice;
        [SerializeField] private Button begin;
        [SerializeField] private Button submit;
        [SerializeField] private Button next;
        [SerializeField] private Button abort;
        [SerializeField] private Button exportCsv;

        private AtlasResearchTaskSession session;
        private bool initialized;
        private bool trialActive;
        private string savedStatus = "";

        public void Bind(AtlasVariationComparisonController comparison,
            AtlasResearchTaskProtocolAsset source,
            Text title, Text question, Text result, Text warning,
            Button startButton, Button submitButton, Button nextButton,
            Button abortButton, Button exportButton)
        {
            viewer = comparison;
            protocol = source;
            heading = title;
            prompt = question;
            feedback = result;
            notice = warning;
            begin = startButton;
            submit = submitButton;
            next = nextButton;
            abort = abortButton;
            exportCsv = exportButton;
        }

        private void Start()
        {
            if (viewer == null || viewer.Study == null || protocol == null ||
                heading == null || prompt == null || feedback == null ||
                notice == null || begin == null || submit == null ||
                next == null || abort == null || exportCsv == null)
            {
                Debug.LogError("Atlas research tasks: missing serialized references.", this);
                enabled = false;
                return;
            }
            if (protocol.Study != viewer.Study || !protocol.Validate().IsValid ||
                !viewer.isActiveAndEnabled)
            {
                Debug.LogError("Atlas research tasks: mismatched/invalid protocol.", this);
                enabled = false;
                return;
            }
            try
            {
                session = new AtlasResearchTaskSession(
                    viewer.Study.BuildComparison(), protocol.BuildTasks(),
                    () => Time.realtimeSinceStartupAsDouble);
            }
            catch (Exception ex)
            {
                Debug.LogError("Atlas research tasks init failed: " +
                    ex.GetType().Name, this);
                enabled = false;
                return;
            }

            begin.onClick.AddListener(Begin);
            submit.onClick.AddListener(Submit);
            next.onClick.AddListener(Next);
            abort.onClick.AddListener(Abort);
            exportCsv.onClick.AddListener(ExportCsv);
            notice.text = viewer.Study.IsSynthetic
                ? "СИНТЕТИЧЕСКАЯ ДЕМОНСТРАЦИЯ — НЕ МЕДИЦИНСКОЕ ИССЛЕДОВАНИЕ. " +
                  "Никакие данные участников не записываются."
                : "ЧЕРНОВОЙ исследовательский протокол. Нужны экспертная " +
                  "проверка ответов и утверждённая методика. Без данных пациентов.";
            initialized = true;
            Refresh();
        }

        private void Update()
        {
            if (!initialized || !trialActive) return;
            // Do not write anything on selection; only an explicit Submit
            // creates a response. Changes to the selection control submit.
            submit.interactable = session.CurrentTask != null &&
                !session.AwaitingNext && viewer.HasFreshResearchSelection;
            if (!viewer.isActiveAndEnabled)
            {
                session.Abort();
                LeaveBlindMode();
                savedStatus = "Остановлено: Comparison viewer недоступен.";
                Refresh();
            }
        }

        private void Begin()
        {
            if (!initialized || trialActive) return;
            session.Begin();
            trialActive = true;
            savedStatus = "Для ответа выберите структуру в 3D и нажмите «Ответить».";
            viewer.SetResearchBlindMode(true);
            viewer.ResetResearchSelection();
            Refresh();
        }

        private void Submit()
        {
            if (!trialActive || !viewer.HasFreshResearchSelection ||
                session.AwaitingNext) return;
            var mapping = viewer.SelectedMapping;
            if (mapping == null) return;
            try
            {
                if (!session.Submit(mapping.LeftId, mapping.RightId)) return;
                viewer.ResetResearchSelection();
                savedStatus = "Ответ записан. Нажмите «Следующее».";
                Refresh();
            }
            catch (InvalidOperationException)
            {
                session.Abort();
                LeaveBlindMode();
                savedStatus = "Нарушена монотонность таймера. Протокол прерван.";
                Refresh();
            }
        }

        private void Next()
        {
            if (!trialActive || !session.AwaitingNext) return;
            try
            {
                if (!session.Next()) return;
                if (session.Completed)
                {
                    LeaveBlindMode();
                    savedStatus = "Серия завершена. Экспорт — только вручную.";
                }
                else viewer.ResetResearchSelection();
                Refresh();
            }
            catch (InvalidOperationException)
            {
                session.Abort();
                LeaveBlindMode();
                savedStatus = "Ошибка таймера. Серия прервана.";
                Refresh();
            }
        }

        private void Abort()
        {
            if (!trialActive) return;
            session.Abort();
            LeaveBlindMode();
            savedStatus = "Серия прервана. Неполные ответы не экспортируются.";
            Refresh();
        }

        private void LeaveBlindMode()
        {
            trialActive = false;
            if (viewer != null) viewer.SetResearchBlindMode(false);
        }

        private void ExportCsv()
        {
            if (!initialized || !session.CanExport || trialActive) return;
            try
            {
                var csv = session.ToCsv(
                    viewer.Study.StudyId, protocol.ProtocolId, protocol.Condition);
                var dir = Path.Combine(Application.persistentDataPath,
                    "MedicalAtlas", "Research", "v1", "Tasks");
                Directory.CreateDirectory(dir);
                // Random suffix prevents accidental overwriting, but does not
                // represent a subject or persistent participant identifier.
                var file = "tasks-" +
                    Guid.NewGuid().ToString("N").Substring(0, 12) + ".csv";
                File.WriteAllText(Path.Combine(dir, file),
                    csv, new UTF8Encoding(true));
                savedStatus = "Обезличенный CSV сохранён только локально.";
            }
            catch (Exception ex)
            {
                savedStatus = "Не удалось записать CSV; исходные ответы сохранены в памяти.";
                Debug.LogWarning("Atlas research export: " +
                    ex.GetType().Name, this);
            }
            Refresh();
        }

        private void Refresh()
        {
            if (!initialized) return;
            heading.text = "Протокол: " + protocol.ProtocolId +
                " | " + protocol.Condition;
            var task = session.CurrentTask;
            if (trialActive && task != null)
                prompt.text = "Задание " + session.CurrentNumber + "/" +
                    session.TotalTasks + ":\n" + task.Prompt;
            else if (session.CanExport)
                prompt.text = "Серия завершена — " + session.CorrectCount +
                    "/" + session.TotalTasks + " правильных.";
            else if (session.Aborted)
                prompt.text = "Серия прервана. Начните заново.";
            else prompt.text = "Нажмите «Начать», затем отвечайте кликом в 3D.";

            // Avoid correctness feedback during tasks; the answer in a prior
            // question should not expose forthcoming mapping definitions.
            feedback.text = savedStatus;
            begin.interactable = !trialActive;
            submit.interactable = trialActive && task != null &&
                !session.AwaitingNext && viewer.HasFreshResearchSelection;
            next.interactable = trialActive && session.AwaitingNext;
            abort.interactable = trialActive;
            exportCsv.interactable = session.CanExport && !trialActive;
        }

        private void OnDisable()
        {
            if (trialActive && session != null) session.Abort();
            LeaveBlindMode();
            if (begin != null) begin.onClick.RemoveListener(Begin);
            if (submit != null) submit.onClick.RemoveListener(Submit);
            if (next != null) next.onClick.RemoveListener(Next);
            if (abort != null) abort.onClick.RemoveListener(Abort);
            if (exportCsv != null) exportCsv.onClick.RemoveListener(ExportCsv);
            initialized = false;
        }
    }
}
