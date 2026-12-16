using System;
using System.Collections.Generic;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Content
{
    /// <summary>
    /// One source-of-truth content pack. ScriptableObject references remain editable,
    /// while hierarchy validation and search live in pure Atlas.Core.
    /// </summary>
    [CreateAssetMenu(fileName = "AnatomyPack", menuName = "Medical Atlas/Content/Content Pack")]
    public sealed class AtlasAnatomyPack : ScriptableObject
    {
        public const int CurrentSchema = 1;

        [SerializeField] private string packId = "anatomy.draft";
        [SerializeField] private int schemaVersion = CurrentSchema;
        [SerializeField] private bool explicitlySynthetic;
        [SerializeField] private List<AtlasAnatomyAsset> entries = new List<AtlasAnatomyAsset>();

        public string PackId => packId;
        public int SchemaVersion => schemaVersion;
        public bool IsSynthetic => explicitlySynthetic;
        public IReadOnlyList<AtlasAnatomyAsset> Entries => entries.AsReadOnly();

        public IReadOnlyList<AtlasAnatomyRecord> Records()
        {
            var result = new List<AtlasAnatomyRecord>();
            if (entries != null)
                foreach (var asset in entries)
                    result.Add(asset != null ? asset.ToRecord() : null);
            return result.AsReadOnly();
        }

        public AtlasContentReport Validate() => AtlasAnatomyGraph.Validate(Records());

        public AtlasAnatomyGraph BuildGraph()
        {
            if (schemaVersion != CurrentSchema)
                throw new InvalidOperationException("Unsupported anatomy pack schema: " +
                    schemaVersion);
            return AtlasAnatomyGraph.Create(Records());
        }
    }
}
