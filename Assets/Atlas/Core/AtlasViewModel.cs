using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace Atlas.Core
{
    /// <summary>Presentation state with no Unity, scene, or UI-component references.</summary>
    public sealed class AtlasViewModel : INotifyPropertyChanged, IDisposable
    {
        private readonly AtlasSession session;
        private bool disposed;

        public event PropertyChangedEventHandler PropertyChanged;
        public IReadOnlyList<StructureDefinition> Structures => session.Structures;
        public string SelectedId => session.Selected?.Id;
        public string SelectedName => session.Selected?.Name ?? "Выберите структуру";
        public string SelectedDescription => session.Selected?.Description ?? string.Empty;
        public bool HasSelection => session.Selected != null;
        public bool IsSelectedVisible => HasSelection && session.IsVisible(SelectedId);
        public string VisibilityActionText =>
            !HasSelection ? "Выберите объект" : IsSelectedVisible ? "Скрыть" : "Показать";

        /// <summary>Read-only visibility query for list and 3D adapters.</summary>
        public bool IsVisible(string id) => session.IsVisible(id);

        public AtlasCommand SelectStructure { get; }
        public AtlasCommand ToggleVisibility { get; }
        public AtlasCommand ResetSession { get; }

        public AtlasViewModel(AtlasSession session)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            SelectStructure = new AtlasCommand(
                value => session.TrySelect((string)value),
                value => !disposed && value is string id && session.Contains(id));
            ToggleVisibility = new AtlasCommand(
                _ => session.ToggleSelectedVisibility(),
                _ => !disposed && HasSelection);
            ResetSession = new AtlasCommand(_ => session.Reset(), _ => !disposed);
            session.Changed += OnSessionChanged;
        }

        private void OnSessionChanged()
        {
            Notify(nameof(SelectedId));
            Notify(nameof(SelectedName));
            Notify(nameof(SelectedDescription));
            Notify(nameof(HasSelection));
            Notify(nameof(IsSelectedVisible));
            Notify(nameof(VisibilityActionText));
            ToggleVisibility.Invalidate();
        }

        private void Notify(string property) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            session.Changed -= OnSessionChanged;
            SelectStructure.Invalidate();
            ToggleVisibility.Invalidate();
            ResetSession.Invalidate();
        }
    }
}
