using System;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    public sealed class AtlasCoreSliceTests
    {
        [Test]
        public void DemoCatalogContainsExactlyTwoClearlySyntheticStructures()
        {
            var definitions = DemoCatalog.CreateDefinitions();
            Assert.That(definitions.Count, Is.EqualTo(2));
            Assert.That(definitions[0].Id, Is.EqualTo(DemoCatalog.ObjectAId));
            Assert.That(definitions[1].Id, Is.EqualTo(DemoCatalog.ObjectBId));
            Assert.That(definitions[0].Name, Does.Contain("Тестовый"));
            Assert.That(definitions[1].Name, Does.Contain("Тестовый"));
        }

        [Test]
        public void DemoSessionsHaveIndependentVisibilityAndSelection()
        {
            var first = DemoCatalog.CreateSession();
            var second = DemoCatalog.CreateSession();

            first.TrySelect(DemoCatalog.ObjectAId);
            first.ToggleSelectedVisibility();

            Assert.That(first.IsVisible(DemoCatalog.ObjectAId), Is.False);
            Assert.That(second.IsVisible(DemoCatalog.ObjectAId), Is.True);
            Assert.That(second.Selected, Is.Null);
        }

        [Test]
        public void ExplicitVisibilityUpdateIsIdempotent()
        {
            var session = DemoCatalog.CreateSession();
            var changes = 0;
            session.Changed += () => changes++;

            Assert.That(session.TrySetVisibility(DemoCatalog.ObjectAId, false), Is.True);
            Assert.That(session.TrySetVisibility(DemoCatalog.ObjectAId, false), Is.True);
            Assert.That(session.TrySetVisibility(DemoCatalog.ObjectAId, true), Is.True);
            Assert.That(session.TrySetVisibility(DemoCatalog.ObjectAId, true), Is.True);

            Assert.That(changes, Is.EqualTo(2));
            Assert.That(session.IsVisible(DemoCatalog.ObjectAId), Is.True);
        }

        [Test]
        public void UnknownVisibilityIdDoesNotModifyStateOrPublishAnEvent()
        {
            var session = DemoCatalog.CreateSession();
            var changes = 0;
            session.Changed += () => changes++;

            Assert.That(session.TrySetVisibility("unknown", false), Is.False);
            Assert.That(session.TrySetVisibility(null, false), Is.False);
            Assert.That(session.IsVisible(DemoCatalog.ObjectAId), Is.True);
            Assert.That(changes, Is.Zero);
        }

        [Test]
        public void SceneSelectionAndListCommandShareOneSession()
        {
            var session = DemoCatalog.CreateSession();
            using (var vm = new AtlasViewModel(session))
            {
                // A 3D adapter will make this same call after a raycast hit.
                Assert.That(session.TrySelect(DemoCatalog.ObjectAId), Is.True);
                Assert.That(vm.SelectedId, Is.EqualTo(DemoCatalog.ObjectAId));

                // A UI Toolkit list adapter will use this command.
                vm.SelectStructure.Execute(DemoCatalog.ObjectBId);
                Assert.That(session.Selected.Id, Is.EqualTo(DemoCatalog.ObjectBId));
            }
        }

        [Test]
        public void SelectedObjectCanBeHiddenAndRestoredByTheSameCommand()
        {
            using (var vm = new AtlasViewModel(DemoCatalog.CreateSession()))
            {
                vm.SelectStructure.Execute(DemoCatalog.ObjectAId);
                Assert.That(vm.VisibilityActionText, Is.EqualTo("Скрыть"));

                vm.ToggleVisibility.Execute(null);
                Assert.That(vm.IsSelectedVisible, Is.False);
                Assert.That(vm.VisibilityActionText, Is.EqualTo("Показать"));

                vm.ToggleVisibility.Execute(null);
                Assert.That(vm.IsSelectedVisible, Is.True);
                Assert.That(vm.VisibilityActionText, Is.EqualTo("Скрыть"));
            }
        }

        [Test]
        public void ExternalVisibilityUpdateNotifiesCardButton()
        {
            var session = DemoCatalog.CreateSession();
            using (var vm = new AtlasViewModel(session))
            {
                vm.SelectStructure.Execute(DemoCatalog.ObjectBId);
                var notified = false;
                vm.PropertyChanged += (_, args) =>
                    notified |= args.PropertyName == nameof(vm.VisibilityActionText);

                session.TrySetVisibility(DemoCatalog.ObjectBId, false);

                Assert.That(notified, Is.True);
                Assert.That(vm.IsVisible(DemoCatalog.ObjectBId), Is.False);
            }
        }

        [Test]
        public void ResetRestoresAllVisibilityAfterIndependentChanges()
        {
            var session = DemoCatalog.CreateSession();
            session.TrySetVisibility(DemoCatalog.ObjectAId, false);
            session.TrySetVisibility(DemoCatalog.ObjectBId, false);
            session.TrySelect(DemoCatalog.ObjectBId);

            session.Reset();

            Assert.That(session.Selected, Is.Null);
            Assert.That(session.IsVisible(DemoCatalog.ObjectAId), Is.True);
            Assert.That(session.IsVisible(DemoCatalog.ObjectBId), Is.True);
        }
    }
}
