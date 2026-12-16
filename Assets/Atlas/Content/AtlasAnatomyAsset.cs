using System;
using System.Collections.Generic;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Content
{
    /// <summary>
    /// Editable metadata entry; no medical claim is generated from a model filename.
    /// Each selectable Structure is bound to an authored GameObject prefab.
    /// </summary>
    [CreateAssetMenu(fileName = "AnatomyEntry", menuName = "Medical Atlas/Content/Structure")]
    public sealed class AtlasAnatomyAsset : ScriptableObject
    {
        [Serializable]
        public sealed class SourceData
        {
            public string title;
            [TextArea(2, 4)] public string citation;
            public string uri;
            public string license;
            public string attribution;
        }

        [Serializable]
        public sealed class GeometryData
        {
            public AtlasSpatialUnit unit = AtlasSpatialUnit.Meter;
            public string coordinateFrame = "Unity world, Y up";
            public float metersPerUnityUnit = 1f;
            public string acquisitionMethod;
            public string modelRevision = "1";
        }

        [Serializable]
        public sealed class RelationData
        {
            public AtlasRelationType kind = AtlasRelationType.AssociatedWith;
            public string targetId;
            [TextArea(1, 3)] public string note;
        }

        [Header("Persistent identity")]
        [SerializeField] private string stableId;
        [SerializeField] private string parentId;
        [SerializeField] private AtlasAnatomyKind kind = AtlasAnatomyKind.Structure;

        [Header("Display and discovery")]
        [SerializeField] private string displayName;
        [SerializeField, TextArea(2, 6)] private string description;
        [SerializeField] private string keywords;

        [Header("Source and verification - never infer approval automatically")]
        [SerializeField] private AtlasContentReview reviewState = AtlasContentReview.Draft;
        [SerializeField] private string reviewer;
        [SerializeField] private string reviewDate;
        [SerializeField] private SourceData source = new SourceData();

        [Header("Geometry - only for Structure entries")]
        [SerializeField] private GameObject prefab;
        [SerializeField] private Vector3 editorPlacement;
        [SerializeField] private GeometryData geometry = new GeometryData();

        [Header("Directed semantic relationships")]
        [SerializeField] private List<RelationData> relations = new List<RelationData>();

        public string Id => stableId;
        public string ParentId => parentId;
        public AtlasAnatomyKind Kind => kind;
        public GameObject Prefab => prefab;
        public Vector3 EditorPlacement => editorPlacement;

        public AtlasAnatomyRecord ToRecord()
        {
            var links = new List<AtlasAnatomyRelation>();
            if (relations != null)
                foreach (var link in relations)
                    links.Add(link == null ? null :
                        new AtlasAnatomyRelation(link.kind, link.targetId, link.note));
            return new AtlasAnatomyRecord(
                stableId, parentId, kind, displayName, description, keywords,
                reviewState, reviewer, reviewDate,
                source == null ? null :
                    new AtlasContentSource(source.title, source.citation,
                        source.uri, source.license, source.attribution),
                geometry == null ? null :
                    new AtlasGeometryMetadata(geometry.unit, geometry.coordinateFrame,
                        geometry.metersPerUnityUnit, geometry.acquisitionMethod,
                        geometry.modelRevision),
                links);
        }
    }
}
