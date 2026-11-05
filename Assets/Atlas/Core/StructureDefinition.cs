using System;

namespace Atlas.Core
{
    /// <summary>Immutable content, independent of a scene and a user's session.</summary>
    public sealed class StructureDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public string Description { get; }

        public StructureDefinition(string id, string name, string description)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A stable structure ID is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("A structure name is required.", nameof(name));

            Id = id;
            Name = name;
            Description = description ?? string.Empty;
        }
    }
}
