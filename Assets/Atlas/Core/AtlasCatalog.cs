using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>Catalog metadata is not session state or a Unity asset reference.</summary>
    public sealed class AtlasCatalogEntry
    {
        public StructureDefinition Structure { get; }
        public string Id => Structure.Id;
        public string Name => Structure.Name;
        public string Description => Structure.Description;
        public string Group { get; }
        public string Keywords { get; }

        public AtlasCatalogEntry(string id, string name, string description, string group, string keywords)
        {
            if (string.IsNullOrWhiteSpace(group))
                throw new ArgumentException("Group is required.", nameof(group));
            Structure = new StructureDefinition(id, name, description);
            Group = group.Trim();
            Keywords = keywords ?? string.Empty;
        }
    }

    /// <summary>Ordered catalog; synthetic demo entries can later be replaced with reviewed content.</summary>
    public sealed class AtlasCatalog
    {
        private readonly Dictionary<string, AtlasCatalogEntry> byId;
        public IReadOnlyList<AtlasCatalogEntry> Entries { get; }
        public IReadOnlyList<string> Groups { get; }

        public AtlasCatalog(IEnumerable<AtlasCatalogEntry> entries)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            var items = new List<AtlasCatalogEntry>();
            var groups = new List<string>();
            var groupSet = new HashSet<string>(StringComparer.Ordinal);
            byId = new Dictionary<string, AtlasCatalogEntry>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (entry == null) throw new ArgumentException("Null catalog entry.", nameof(entries));
                if (byId.ContainsKey(entry.Id))
                    throw new ArgumentException("Duplicate catalog ID: " + entry.Id, nameof(entries));
                byId.Add(entry.Id, entry);
                items.Add(entry);
                if (groupSet.Add(entry.Group)) groups.Add(entry.Group);
            }
            if (items.Count == 0) throw new ArgumentException("Catalog cannot be empty.", nameof(entries));
            Entries = items.AsReadOnly();
            Groups = groups.AsReadOnly();
        }

        public bool Contains(string id) => id != null && byId.ContainsKey(id);

        public AtlasCatalogEntry Find(string id) =>
            id != null && byId.TryGetValue(id, out var entry) ? entry : null;

        public IReadOnlyList<AtlasCatalogEntry> Filter(string query, string group,
            bool onlyFavorites, Func<string, bool> isFavorite)
        {
            if (onlyFavorites && isFavorite == null)
                throw new ArgumentNullException(nameof(isFavorite));
            var needle = (query ?? string.Empty).Trim();
            var result = new List<AtlasCatalogEntry>();
            foreach (var entry in Entries)
            {
                if (!string.IsNullOrEmpty(group) && !string.Equals(entry.Group, group, StringComparison.Ordinal))
                    continue;
                if (onlyFavorites && !isFavorite(entry.Id)) continue;
                if (needle.Length > 0 &&
                    entry.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0 &&
                    entry.Description.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0 &&
                    entry.Keywords.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0 &&
                    entry.Group.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                result.Add(entry);
            }
            return result.AsReadOnly();
        }

        public AtlasSession CreateSession()
        {
            var structures = new List<StructureDefinition>();
            foreach (var entry in Entries) structures.Add(entry.Structure);
            return new AtlasSession(structures);
        }

        public static AtlasCatalog CreateSyntheticDemo()
        {
            return new AtlasCatalog(new[]
            {
                new AtlasCatalogEntry("demo.object-a", "Объект A", "Куб. Проверка выбора и выделения.", "Базовые формы", "куб грань форма"),
                new AtlasCatalogEntry("demo.object-b", "Объект B", "Капсула. Проверка скрытия и восстановления.", "Базовые формы", "капсула объем"),
                new AtlasCatalogEntry("demo.prism", "Призма C", "Условный объём для вращения камеры.", "Объёмные формы", "призма цилиндр"),
                new AtlasCatalogEntry("demo.sphere", "Сфера D", "Условный округлый объект.", "Объёмные формы", "сфера шар"),
                new AtlasCatalogEntry("demo.marker", "Маркер E", "Технический ориентир для пространственного выбора.", "Ориентиры", "маркер позиция"),
                new AtlasCatalogEntry("demo.pillar", "Стойка F", "Условная вертикальная структура.", "Ориентиры", "стойка колонна"),
                new AtlasCatalogEntry("demo.node", "Узел G", "Синтетический элемент учебной сцены.", "Связанные элементы", "узел элемент"),
                new AtlasCatalogEntry("demo.link", "Связь H", "Условный соединительный элемент, не анатомия.", "Связанные элементы", "связь соединение")
            });
        }
    }
}
