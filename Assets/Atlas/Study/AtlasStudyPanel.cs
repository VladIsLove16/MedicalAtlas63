using System;
using Atlas.Content.Preview;
using Atlas.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Study
{
    /// <summary>
    /// Serialized uGUI adapter for the existing Content Preview scene. No
    /// procedural runtime UI, patient data, network sync, or cloud accounts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasStudyPanel : MonoBehaviour
    {
        [SerializeField] private AtlasContentPreviewController viewer;
        [SerializeField] private Text heading;
        [SerializeField] private Text progress;
        [SerializeField] private Text quizPrompt;
        [SerializeField] private Text quizFeedback;
        [SerializeField] private Text saveStatus;
        [SerializeField] private InputField noteField;
        [SerializeField] private Button saveNote;
        [SerializeField] private Button clearNote;
        [SerializeField] private Button startPractice;
        [SerializeField] private Button weakPractice;
        [SerializeField] private Button nextQuestion;
        [SerializeField] private Button exitPractice;
        [SerializeField] private Button exportCsv;

        private AtlasWorkspace workspace;
        private AtlasLocalStudyStore storage;
        private string noteForId;
        private string lastFavorites;
        private bool canSave;
        private bool pendingSave;
        private bool refreshing;
        private float saveAfter;

        public void Bind(AtlasContentPreviewController preview,
            Text headingText, Text progressText, Text promptText,
            Text feedbackText, Text statusText, InputField notes,
            Button saveNoteButton, Button clearNoteButton, Button practiceButton,
            Button weakButton, Button nextButton, Button exitButton,
            Button exportButton)
        {
            viewer = preview;
            heading = headingText;
            progress = progressText;
            quizPrompt = promptText;
            quizFeedback = feedbackText;
            saveStatus = statusText;
            noteField = notes;
            saveNote = saveNoteButton;
            clearNote = clearNoteButton;
            startPractice = practiceButton;
            weakPractice = weakButton;
            nextQuestion = nextButton;
            exitPractice = exitButton;
            exportCsv = exportButton;
        }

        private void Start()
        {
            if (viewer == null || viewer.Workspace == null ||
                viewer.ContentPack == null || heading == null ||
                progress == null || quizPrompt == null || quizFeedback == null ||
                saveStatus == null || noteField == null || saveNote == null ||
                clearNote == null || startPractice == null || weakPractice == null ||
                nextQuestion == null || exitPractice == null || exportCsv == null)
            {
                Debug.LogError("Atlas Study Panel: missing serialized references.", this);
                enabled = false;
                return;
            }

            workspace = viewer.Workspace;
            storage = new AtlasLocalStudyStore(
                Application.persistentDataPath, viewer.ContentPack.PackId);
            try
            {
                bool backupRecovered;
                bool loaded = storage.Load(workspace, out backupRecovered);
                saveStatus.text = backupRecovered ? "Восстановлено из резервной копии" :
                    loaded ? "Локальные данные загружены" :
                    "Новый учебный журнал (локально)";
                canSave = true;
            }
            catch (Exception ex)
            {
                // Refuse autosave after load errors to avoid erasing corrupt data.
                canSave = false;
                saveStatus.text = "Ошибка чтения журнала. Автосохранение отключено.";
                Debug.LogWarning("Atlas Study: load failed (" +
                    ex.GetType().Name + "), local data left unchanged.", this);
            }

            lastFavorites = FavoritesToken();
            noteForId = workspace.SelectedId;
            noteField.characterLimit = AtlasStudyJournal.MaximumNoteLength;
            noteField.SetTextWithoutNotify(workspace.Journal.GetNote(noteForId));
            workspace.Changed += Refresh;
            workspace.Journal.Changed += MarkDirty;
            saveNote.onClick.AddListener(SaveCurrentNote);
            clearNote.onClick.AddListener(ClearCurrentNote);
            startPractice.onClick.AddListener(StartPractice);
            weakPractice.onClick.AddListener(StartWeakPractice);
            nextQuestion.onClick.AddListener(Next);
            exitPractice.onClick.AddListener(ExitPractice);
            exportCsv.onClick.AddListener(ExportCsv);
            Refresh();
        }

        private void Update()
        {
            if (!pendingSave || !canSave || Time.unscaledTime < saveAfter) return;
            Flush();
        }

        private void MarkDirty()
        {
            pendingSave = true;
            saveAfter = Time.unscaledTime + 0.6f;
        }

        private string FavoritesToken()
        {
            return workspace == null ? "" :
                string.Join("\u001F", workspace.ExportFavorites());
        }

        private void Refresh()
        {
            if (workspace == null || refreshing) return;
            refreshing = true;
            try
            {
                var favorites = FavoritesToken();
                if (favorites != lastFavorites)
                {
                    lastFavorites = favorites;
                    MarkDirty();
                }

                bool quiz = workspace.Mode == AtlasLearningMode.Quiz;
                var selectedId = workspace.SelectedId;

                if (!string.Equals(selectedId, noteForId, StringComparison.Ordinal))
                {
                    // A change of selection never silently discards the edited note.
                    CommitNote(noteForId);
                    noteForId = selectedId;
                    noteField.SetTextWithoutNotify(workspace.Journal.GetNote(noteForId));
                }
                heading.text = quiz ? "Учебная тренировка" :
                    (workspace.Selected?.Name ?? "Учебный журнал");
                // Hide notes entirely during quiz to avoid giving away answers.
                noteField.gameObject.SetActive(!quiz);
                saveNote.gameObject.SetActive(!quiz);
                clearNote.gameObject.SetActive(!quiz);
                noteField.interactable = !quiz && selectedId != null;
                saveNote.interactable = !quiz && selectedId != null && canSave;
                clearNote.interactable = !quiz && selectedId != null && canSave;
                startPractice.interactable = !quiz;
                weakPractice.interactable = !quiz;

                var q = workspace.Quiz;
                nextQuestion.interactable = quiz && q.AwaitingNext;
                exitPractice.interactable = quiz;
                exportCsv.interactable = q.Completed && canSave;
                quizPrompt.text = !quiz ? "Заметки и прогресс изучения" :
                    q.Completed ? "Тренировка завершена" :
                    "Задание " + q.CurrentNumber + " / " + q.TotalQuestions +
                    ": найдите «" + q.CurrentTargetName + "»";
                if (quiz)
                {
                    var answer = q.LastAnswer;
                    quizFeedback.text = q.Completed
                        ? "Результат: " + q.CorrectCount + " из " + q.TotalQuestions
                        : !q.AwaitingNext ? "Нажмите на нужный объект в 3D." :
                            (answer.Correct ? "Верно" :
                                "Неверно. Верно: " +
                                workspace.Catalog.Find(answer.ExpectedId).Name) +
                            " — " + answer.ReactionSeconds.ToString("0.0") + " с";
                }
                else quizFeedback.text = "Режим изучения. Выберите структуру в 3D.";

                int attempted = 0, correct = 0, practiced = 0, weak = 0;
                foreach (var item in workspace.Catalog.Entries)
                {
                    var stat = workspace.Journal.GetStats(item.Id);
                    attempted += stat.Attempts;
                    correct += stat.Correct;
                    if (stat.Attempts > 0) practiced++;
                    if (stat.Attempts > 0 &&
                        (stat.Correct < stat.Attempts || stat.Streak < 2)) weak++;
                }
                progress.text = "Изучено " + practiced + "/" +
                    workspace.Catalog.Entries.Count + " · Ответов " + correct +
                    "/" + attempted + " · Для повтора " + weak +
                    (selectedId != null ? "\nТекущая структура: " +
                        workspace.Journal.GetStats(selectedId).Attempts +
                        " попыток" : "");
            }
            finally { refreshing = false; }
        }

        private void CommitNote(string id)
        {
            if (string.IsNullOrEmpty(id) || noteField == null || workspace == null ||
                !canSave || workspace.Mode == AtlasLearningMode.Quiz) return;
            var draft = noteField.text ?? string.Empty;
            if (draft != workspace.Journal.GetNote(id))
                workspace.Journal.SetNote(id, draft);
        }

        private void SaveCurrentNote()
        {
            CommitNote(noteForId);
            saveStatus.text = "Заметка ожидает локального сохранения";
        }

        private void ClearCurrentNote()
        {
            noteField.SetTextWithoutNotify("");
            SaveCurrentNote();
        }

        private void StartPractice()
        {
            CommitNote(noteForId);
            workspace.StartQuiz();
        }

        private void StartWeakPractice()
        {
            CommitNote(noteForId);
            workspace.StartWeakAreasQuiz(Math.Min(10, workspace.Catalog.Entries.Count));
        }

        private void Next()
        {
            workspace.NextQuestion();
        }

        private void ExitPractice()
        {
            workspace.LeaveQuiz();
        }

        private void ExportCsv()
        {
            try
            {
                storage.ExportLastQuizCsv(workspace.Quiz);
                saveStatus.text = "Обезличенный CSV сохранён локально.";
            }
            catch (Exception ex)
            {
                saveStatus.text = "Не удалось экспортировать CSV.";
                Debug.LogWarning("Atlas Study CSV export failed: " +
                    ex.GetType().Name, this);
            }
        }

        private void Flush()
        {
            if (!canSave || storage == null || workspace == null) return;
            try
            {
                storage.Save(workspace);
                pendingSave = false;
                saveStatus.text = "Учебные данные сохранены локально";
            }
            catch (Exception ex)
            {
                canSave = false;
                saveStatus.text = "Ошибка сохранения. Данные не перезаписываются.";
                Debug.LogWarning("Atlas Study save failed: " +
                    ex.GetType().Name, this);
            }
        }

        private void OnDisable()
        {
            if (workspace != null)
            {
                CommitNote(noteForId);
                if (pendingSave) Flush();
                workspace.Changed -= Refresh;
                workspace.Journal.Changed -= MarkDirty;
            }
            if (saveNote != null) saveNote.onClick.RemoveListener(SaveCurrentNote);
            if (clearNote != null) clearNote.onClick.RemoveListener(ClearCurrentNote);
            if (startPractice != null) startPractice.onClick.RemoveListener(StartPractice);
            if (weakPractice != null) weakPractice.onClick.RemoveListener(StartWeakPractice);
            if (nextQuestion != null) nextQuestion.onClick.RemoveListener(Next);
            if (exitPractice != null) exitPractice.onClick.RemoveListener(ExitPractice);
            if (exportCsv != null) exportCsv.onClick.RemoveListener(ExportCsv);
        }

        private void OnApplicationQuit()
        {
            CommitNote(noteForId);
            if (pendingSave) Flush();
        }
    }
}
