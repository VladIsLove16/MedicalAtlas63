using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>Single owner of selection and visibility state for one atlas session.</summary>
    public sealed class AtlasSession
    {
        private readonly Dictionary<string, StructureDefinition> byId;
        private readonly HashSet<string> hidden = new HashSet<string>(StringComparer.Ordinal);

        public IReadOnlyList<StructureDefinition> Structures { get; }
        public StructureDefinition Selected { get; private set; }
        public event Action Changed;

        public AtlasSession(IEnumerable<StructureDefinition> definitions)
        {
            if (definitions == null) throw new ArgumentNullException(nameof(definitions));
            byId = new Dictionary<string, StructureDefinition>(StringComparer.Ordinal);
            var items = new List<StructureDefinition>();
            foreach (var definition in definitions)
            {
                if (definition == null)
                    throw new ArgumentException("The catalog contains a null entry.", nameof(definitions));
                if (byId.ContainsKey(definition.Id))
                    throw new ArgumentException("Duplicate structure ID: " + definition.Id, nameof(definitions));
                byId.Add(definition.Id, definition);
                items.Add(definition);
            }
            Structures = items.AsReadOnly();
        }

        public bool Contains(string id) => id != null && byId.ContainsKey(id);

        public bool TrySelect(string id)
        {
            if (id == null || !byId.TryGetValue(id, out var definition)) return false;
            if (ReferenceEquals(Selected, definition)) return true;
            Selected = definition;
            Changed?.Invoke();
            return true;
        }

        public bool IsVisible(string id)
        {
            if (!Contains(id)) throw new ArgumentException("Unknown structure ID.", nameof(id));
            return !hidden.Contains(id);
        }

        /// <summary>
        /// Change a known object's visibility by stable ID. Returns false for
        /// unknown IDs; no event is emitted when the value is unchanged.
        /// </summary>
        public bool TrySetVisibility(string id, bool visible)
        {
            if (!Contains(id)) return false;
            if (IsVisible(id) == visible) return true;

            if (visible) hidden.Remove(id);
            else hidden.Add(id);

            Changed?.Invoke();
            return true;
        }

        public bool ToggleSelectedVisibility()
        {
            if (Selected == null) return false;
            return TrySetVisibility(Selected.Id, !IsVisible(Selected.Id));
        }

        public void Reset()
        {
            if (Selected == null && hidden.Count == 0) return;
            Selected = null;
            hidden.Clear();
            Changed?.Invoke();
        }
    }
}
