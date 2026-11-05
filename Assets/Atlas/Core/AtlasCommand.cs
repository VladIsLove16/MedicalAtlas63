using System;
using System.Windows.Input;

namespace Atlas.Core
{
    public sealed class AtlasCommand : ICommand
    {
        private readonly Action<object> execute;
        private readonly Predicate<object> canExecute;

        public event EventHandler CanExecuteChanged;

        public AtlasCommand(Action<object> execute, Predicate<object> canExecute)
        {
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
            this.canExecute = canExecute ?? throw new ArgumentNullException(nameof(canExecute));
        }

        public bool CanExecute(object parameter) => canExecute(parameter);

        public void Execute(object parameter)
        {
            if (CanExecute(parameter)) execute(parameter);
        }

        public void Invalidate() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
