using System;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    public sealed class AtlasSessionTests
    {
        private static AtlasSession CreateSession() => new AtlasSession(new[]
        {
            new StructureDefinition("demo.a", "Объект A", "Техническая заглушка A"),
            new StructureDefinition("demo.b", "Объект B", "Техническая заглушка B")
        });

        [Test]
        public void DuplicateIdsAreRejectedBeforeTheSessionStarts()
        {
            Assert.Throws<ArgumentException>(() => new AtlasSession(new[]
            {
                new StructureDefinition("same", "A", ""),
                new StructureDefinition("same", "B", "")
            }));
        }

        [Test]
        public void InvalidSelectionPreservesTheCurrentSelection()
        {
            var session = CreateSession();
            session.TrySelect("demo.a");
            Assert.That(session.TrySelect("missing"), Is.False);
            Assert.That(session.Selected.Id, Is.EqualTo("demo.a"));
        }

        [Test]
        public void VisibilityIsStoredPerStructureWhenSelectionChanges()
        {
            var session = CreateSession();
            session.TrySelect("demo.a");
            session.ToggleSelectedVisibility();
            session.TrySelect("demo.b");
            Assert.That(session.IsVisible("demo.b"), Is.True);
            session.TrySelect("demo.a");
            Assert.That(session.IsVisible("demo.a"), Is.False);
        }

        [Test]
        public void ResetRestoresVisibilityAndClearsSelection()
        {
            var session = CreateSession();
            session.TrySelect("demo.a");
            session.ToggleSelectedVisibility();
            session.Reset();
            Assert.That(session.Selected, Is.Null);
            Assert.That(session.IsVisible("demo.a"), Is.True);
        }

        [Test]
        public void SelectingTheSameItemDoesNotTriggerRedundantUpdates()
        {
            var session = CreateSession();
            var changes = 0;
            session.Changed += () => changes++;
            session.TrySelect("demo.a");
            session.TrySelect("demo.a");
            Assert.That(changes, Is.EqualTo(1));
        }

        [Test]
        public void CommandsCannotHideAnObjectUntilOneIsSelected()
        {
            using (var vm = new AtlasViewModel(CreateSession()))
            {
                Assert.That(vm.ToggleVisibility.CanExecute(null), Is.False);
                vm.ToggleVisibility.Execute(null);
                vm.SelectStructure.Execute("demo.a");
                Assert.That(vm.ToggleVisibility.CanExecute(null), Is.True);
                vm.ToggleVisibility.Execute(null);
                Assert.That(vm.IsSelectedVisible, Is.False);
            }
        }

        [Test]
        public void ExternalSelectionNotifiesTheViewModel()
        {
            var session = CreateSession();
            using (var vm = new AtlasViewModel(session))
            {
                var received = false;
                vm.PropertyChanged += (_, e) => received |= e.PropertyName == nameof(vm.SelectedName);
                session.TrySelect("demo.b");
                Assert.That(received, Is.True);
                Assert.That(vm.SelectedId, Is.EqualTo("demo.b"));
            }
        }

        [Test]
        public void DisposingTheViewModelDetachesItAndDisablesItsCommands()
        {
            var session = CreateSession();
            var vm = new AtlasViewModel(session);
            var changes = 0;
            vm.PropertyChanged += (_, __) => changes++;
            vm.Dispose();
            vm.Dispose();
            session.TrySelect("demo.b");
            vm.SelectStructure.Execute("demo.a");
            Assert.That(changes, Is.Zero);
            Assert.That(session.Selected.Id, Is.EqualTo("demo.b"));
            Assert.That(vm.SelectStructure.CanExecute("demo.a"), Is.False);
        }
    }
}
