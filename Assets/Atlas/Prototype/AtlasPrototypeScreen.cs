using System;
using System.Collections.Generic;
using Atlas.Core;
using Atlas.Stand;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Prototype
{
    /// <summary>
    /// Canvas/uGUI presentation for the extended prototype.
    /// Panels and row template are real, editable scene/prefab assets.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasPrototypeScreen : MonoBehaviour
    {
        [Header("Layout")]
        [SerializeField] private Canvas canvas;
        [SerializeField] private RectTransform catalogPanel;
        [SerializeField] private RectTransform detailsPanel;
        [SerializeField] private RectTransform modeBar;
        [SerializeField] private RectTransform quizBar;
        [Header("Catalog")]
        [SerializeField] private InputField searchField;
        [SerializeField] private Button groupFilter;
        [SerializeField] private Text groupFilterLabel;
        [SerializeField] private Button favoritesFilter;
        [SerializeField] private Text favoritesFilterLabel;
        [SerializeField] private RectTransform listContent;
        [SerializeField] private AtlasCatalogRow rowPrefab;
        [Header("Details")]
        [SerializeField] private Text selectedName;
        [SerializeField] private Text selectedGroup;
        [SerializeField] private Text selectedDescription;
        [SerializeField] private Text selectedStatus;
        [SerializeField] private Button favoriteSelected;
        [SerializeField] private Text favoriteSelectedLabel;
        [SerializeField] private Button visibility;
        [SerializeField] private Text visibilityLabel;
        [SerializeField] private Button isolation;
        [SerializeField] private Text isolationLabel;
        [SerializeField] private Button showAll;
        [SerializeField] private Button resetView;
        [Header("Modes")]
        [SerializeField] private Button exploreMode;
        [SerializeField] private Button quizMode;
        [SerializeField] private Text quizPrompt;
        [SerializeField] private Text quizFeedback;
        [SerializeField] private Text quizProgress;
        [SerializeField] private Button nextQuestion;
        [SerializeField] private Text nextQuestionLabel;
        [SerializeField] private Button saveQuiz;
        [SerializeField] private Text saveQuizLabel;
        [Header("Connections")]
        [SerializeField] private AtlasPrototypeController controller;
        [SerializeField] private AtlasOrbitCamera orbitCamera;

        private readonly List<AtlasCatalogRow> rowPool = new List<AtlasCatalogRow>();
        private AtlasWorkspace workspace;
        private bool bound;
        private string exportStatus = string.Empty;

        private void Start()
        {
            if (controller == null || controller.Workspace == null || canvas == null ||
                catalogPanel == null || detailsPanel == null || modeBar == null || quizBar == null ||
                searchField == null || groupFilter == null || groupFilterLabel == null ||
                favoritesFilter == null || favoritesFilterLabel == null ||
                listContent == null || rowPrefab == null ||
                selectedName == null || selectedGroup == null ||
                selectedDescription == null || selectedStatus == null ||
                favoriteSelected == null || favoriteSelectedLabel == null ||
                visibility == null || visibilityLabel == null ||
                isolation == null || isolationLabel == null ||
                showAll == null || resetView == null ||
                exploreMode == null || quizMode == null ||
                quizPrompt == null || quizFeedback == null ||
                quizProgress == null || nextQuestion == null || nextQuestionLabel == null ||
                saveQuiz == null || saveQuizLabel == null)
            {
                Debug.LogError("Prototype Canvas has missing Inspector references.", this);
                enabled = false;
                return;
            }
            workspace = controller.Workspace;
            Bind();
        }

        private void Bind()
        {
            if (bound) return;
            searchField.onValueChanged.AddListener(Search);
            groupFilter.onClick.AddListener(CycleGroup);
            favoritesFilter.onClick.AddListener(ToggleFavoritesFilter);
            favoriteSelected.onClick.AddListener(FavoriteSelected);
            visibility.onClick.AddListener(ToggleVisibility);
            isolation.onClick.AddListener(ToggleIsolation);
            showAll.onClick.AddListener(ShowAll);
            resetView.onClick.AddListener(ResetView);
            exploreMode.onClick.AddListener(Explore);
            quizMode.onClick.AddListener(StartQuiz);
            nextQuestion.onClick.AddListener(NextQuestion);
            saveQuiz.onClick.AddListener(SaveQuiz);
            workspace.Changed += Refresh;
            bound = true;
            Refresh();
        }

        private void Search(string value) => workspace.SetQuery(value);
        private void CycleGroup() => workspace.CycleGroup();
        private void ToggleFavoritesFilter() => workspace.ToggleFavoritesFilter();
        private void FavoriteSelected()
        {
            if (workspace.SelectedId != null) workspace.ToggleFavorite(workspace.SelectedId);
        }
        private void ToggleVisibility() => workspace.ToggleSelectedVisibility();
        private void ToggleIsolation() => workspace.ToggleIsolation();
        private void ShowAll() => workspace.ShowAll();
        private void ResetView()
        {
            workspace.ResetView();
            if (orbitCamera != null) orbitCamera.ResetView();
        }
        private void Explore() => workspace.LeaveQuiz();
        private void StartQuiz()
        {
            exportStatus = string.Empty;
            workspace.StartQuiz();
        }
        private void NextQuestion() => workspace.NextQuestion();

        private void SaveQuiz()
        {
            try
            {
                var path = controller.SaveQuizCsv();
                exportStatus = path == null ? "Сначала завершите тренировку." :
                    "CSV сохранён в папке данных приложения.";
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, this);
                exportStatus = "Не удалось сохранить CSV. Проверьте Unity Console.";
            }
            Refresh();
        }

        private void SelectCatalogEntry(string id) => workspace.Select(id);
        private void FavoriteCatalogEntry(string id) => workspace.ToggleFavorite(id);

        private void Refresh()
        {
            if (!bound) return;
            var quiz = workspace.Mode == AtlasLearningMode.Quiz;
            quizBar.gameObject.SetActive(quiz);
            catalogPanel.gameObject.SetActive(!quiz);
            detailsPanel.gameObject.SetActive(!quiz);

            groupFilterLabel.text = workspace.Group == null ? "Группа: все" :
                "Группа: " + workspace.Group;
            favoritesFilterLabel.text = workspace.FavoritesOnly ? "★ Только избранное" :
                "☆ Избранное";

            var selected = workspace.Selected;
            selectedName.text = selected?.Name ?? "Выберите структуру";
            selectedGroup.text = selected?.Group ?? "Каталог";
            selectedDescription.text = selected?.Description ?? "Выберите форму из списка или нажмите на 3D-объект.";
            var hasSelection = selected != null;
            selectedStatus.text = !hasSelection ? "Не выбрано" :
                workspace.Session.IsVisible(selected.Id) ? "Видим" : "Скрыт";
            favoriteSelected.interactable = hasSelection;
            favoriteSelectedLabel.text = hasSelection && workspace.IsFavorite(selected.Id)
                ? "★ В избранном" : "☆ В избранное";
            visibility.interactable = hasSelection && !workspace.IsIsolated;
            visibilityLabel.text = !hasSelection ? "Выберите объект" :
                workspace.Session.IsVisible(selected.Id) ? "Скрыть" : "Показать";
            isolation.interactable = hasSelection;
            isolationLabel.text = workspace.IsIsolated ? "Выйти из изоляции" : "Изолировать";

            var q = workspace.Quiz;
            quizPrompt.text = q.Completed ? "Тренировка завершена" :
                "Найдите: " + q.CurrentTargetName;
            quizProgress.text = q.Completed ?
                "Итог: " + q.CorrectCount + " из " + q.TotalQuestions :
                "Задание " + q.CurrentNumber + " / " + q.TotalQuestions +
                "   · Верных: " + q.CorrectCount;
            quizFeedback.text = !q.AwaitingNext && !q.Completed ? "Выберите объект в 3D" :
                q.LastAnswer == null ? "" :
                (q.LastAnswer.Correct ? "Верно!" : "Неверно. Правильный ответ: " +
                    workspace.Catalog.Find(q.LastAnswer.ExpectedId).Name) +
                "   · " + q.LastAnswer.ReactionSeconds.ToString("0.0") + " с";
            nextQuestion.interactable = q.AwaitingNext;
            nextQuestionLabel.text = q.CurrentNumber == q.TotalQuestions ? "Завершить" : "Следующий";
            saveQuiz.gameObject.SetActive(q.Completed);
            saveQuiz.interactable = q.Completed;
            saveQuizLabel.text = "Сохранить CSV";
            if (q.Completed && exportStatus.Length > 0) quizFeedback.text = exportStatus;

            // Pool data-driven row prefab instances, never construct screen hierarchy at runtime.
            var visible = workspace.VisibleEntries;
            for (int i = 0; i < visible.Count; i++)
            {
                AtlasCatalogRow row;
                if (i >= rowPool.Count)
                {
                    row = Instantiate(rowPrefab, listContent);
                    rowPool.Add(row);
                }
                else row = rowPool[i];
                if (!row.gameObject.activeSelf) row.gameObject.SetActive(true);
                var item = visible[i];
                row.Bind(item, workspace.IsFavorite(item.Id),
                    item.Id == workspace.SelectedId, SelectCatalogEntry, FavoriteCatalogEntry);
            }
            for (int i = visible.Count; i < rowPool.Count; i++)
                if (rowPool[i].gameObject.activeSelf) rowPool[i].gameObject.SetActive(false);
        }

        public bool IsOverControls(Vector2 position)
        {
            if (canvas == null || !canvas.isActiveAndEnabled) return false;
            var eventCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return IsInside(catalogPanel, position, eventCamera) ||
                IsInside(detailsPanel, position, eventCamera) ||
                IsInside(modeBar, position, eventCamera) ||
                IsInside(quizBar, position, eventCamera);
        }

        private static bool IsInside(RectTransform rect, Vector2 position, Camera camera) =>
            rect != null && rect.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(rect, position, camera);

        private void OnDisable()
        {
            if (!bound) return;
            workspace.Changed -= Refresh;
            searchField.onValueChanged.RemoveListener(Search);
            groupFilter.onClick.RemoveListener(CycleGroup);
            favoritesFilter.onClick.RemoveListener(ToggleFavoritesFilter);
            favoriteSelected.onClick.RemoveListener(FavoriteSelected);
            visibility.onClick.RemoveListener(ToggleVisibility);
            isolation.onClick.RemoveListener(ToggleIsolation);
            showAll.onClick.RemoveListener(ShowAll);
            resetView.onClick.RemoveListener(ResetView);
            exploreMode.onClick.RemoveListener(Explore);
            quizMode.onClick.RemoveListener(StartQuiz);
            nextQuestion.onClick.RemoveListener(NextQuestion);
            saveQuiz.onClick.RemoveListener(SaveQuiz);
            bound = false;
        }
    }
}
