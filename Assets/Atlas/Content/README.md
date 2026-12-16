# Atlas.Content — isolated anatomy content foundation

This folder contains a **draft content authoring pipeline**, not medically
verified anatomical data and not a runtime model importer.

- `AtlasAnatomyAsset`: persistent ID, hierarchy, metadata, source/license,
  review status, geometry units and a saved prefab binding.
- `AtlasAnatomyPack`: ordered, versioned ScriptableObject pack; builds a
  validated pure `Atlas.Core` graph and a selectable catalog.
- `Editor/AtlasContentValidation`: schema, provenance, relations, prefab IDs,
  geometry/collider, and metadata checks.
- `Editor/AtlasSyntheticContentAuthoring`: creates three **synthetic**
  demonstration primitives and one group; never invents anatomical claims.
- `Preview/AtlasContentPreviewController`: independent runtime viewer of
  serialized scene objects (click to select, orbit, zoom, visibility, isolate).
- `Editor/AtlasContentPreviewSceneAuthoring`: creates a **new** scene with
  editable Canvas/uGUI controls from a selected valid Content Pack. Does not
  modify or replace the existing DemoStand/LearningPrototype scenes.

**Unity 6.3 Editor usage**

1. Tools → Medical Atlas → Content → Create Synthetic Sample Pack.
2. Select the generated `SyntheticSamplePack.asset` in the Project window.
3. Tools → Medical Atlas → Content → Validate Selected Pack.
4. Tools → Medical Atlas → Content → Create Preview Scene From Selected Pack.
5. Play the generated preview scene. Test controls and save the scene.

The generated `Samples/` and `Scenes/` assets exist **only after these Editor
commands run locally**. Verify them in Unity before committing them. The original
medical-content pipeline's broader Workspace/scene integration was intentionally
not migrated in this first non-destructive step.

See `docs/CONTENT_FOUNDATION.md` and `docs/PROJECT_PLAN.md`.
