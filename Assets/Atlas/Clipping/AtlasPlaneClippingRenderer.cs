using System;
using System.Collections.Generic;
using Atlas.Stand;
using UnityEngine;

namespace Atlas.Clipping
{
    /// <summary>
    /// Non-destructive runtime material adapter for the dedicated URP clipping
    /// shader. Never edits material/shader/prefab assets; no global shader state.
    /// Source materials and per-renderer MaterialPropertyBlocks are preserved.
    ///
    /// Fail-closed: if any relevant Renderer is unsupported, the whole clipping
    /// preview is refused, rather than suggesting an incomplete medical slice.
    /// </summary>
    internal sealed class AtlasPlaneClippingRenderer : IDisposable
    {
        private sealed class Binding
        {
            public Renderer Renderer;
            public Material[] Originals;
            public Material[] Temporaries;
        }

        private readonly List<Binding> bindings = new List<Binding>();
        private readonly Shader clippingShader;
        private bool enabled;

        public bool IsEnabled => enabled;
        public int RendererCount => bindings.Count;

        public AtlasPlaneClippingRenderer(
            IEnumerable<AtlasStandObject> objects, Shader shader)
        {
            if (objects == null) throw new ArgumentNullException(nameof(objects));
            if (shader == null || !shader.isSupported ||
                shader.name != "MedicalAtlas/URP/ClippedSurface")
                throw new InvalidOperationException(
                    "The URP ClippedSurface shader is unavailable or unsupported.");
            clippingShader = shader;
            var seen = new HashSet<Renderer>();
            foreach (var model in objects)
            {
                if (model == null)
                    throw new InvalidOperationException("A clipped model binding is null.");
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null || !seen.Add(renderer)) continue;
                    var originals = renderer.sharedMaterials;
                    if (originals == null || originals.Length == 0)
                        throw new InvalidOperationException(
                            "A clipped Renderer has no material slot.");
                    foreach (var material in originals)
                    {
                        if (material == null || material.shader == null ||
                            !material.shader.name.StartsWith(
                                "Universal Render Pipeline/", StringComparison.Ordinal) ||
                            !(material.HasProperty("_BaseColor") ||
                              material.HasProperty("_Color")))
                            throw new InvalidOperationException(
                                "A model uses an unsupported shader. Only authored " +
                                "URP materials are supported by this preview.");
                    }
                    bindings.Add(new Binding
                    {
                        Renderer = renderer,
                        Originals = originals
                    });
                }
            }
            if (bindings.Count == 0)
                throw new InvalidOperationException("No renderers found to clip.");
        }

        public void SetEnabled(bool value, Vector4 equation)
        {
            if (!value)
            {
                Restore();
                return;
            }
            if (!Finite(equation.x) || !Finite(equation.y) ||
                !Finite(equation.z) || !Finite(equation.w))
                throw new ArgumentOutOfRangeException(nameof(equation));

            if (!enabled)
                Enable(equation);
            else
                SetPlane(equation);
        }

        private static bool Finite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        private void Enable(Vector4 equation)
        {
            // Build every temporary first; never partially reconfigure scene.
            try
            {
                foreach (var binding in bindings)
                {
                    var originals = binding.Originals;
                    var clones = new Material[originals.Length];
                    binding.Temporaries = clones;
                    for (int i = 0; i < originals.Length; i++)
                    {
                        var old = originals[i];
                        var clone = new Material(clippingShader)
                        {
                            hideFlags = HideFlags.DontSave
                        };
                        clones[i] = clone;
                        string colorField = old.HasProperty("_BaseColor") ?
                            "_BaseColor" : "_Color";
                        clone.SetColor("_BaseColor", old.GetColor(colorField));
                        string texField = old.HasProperty("_BaseMap") ? "_BaseMap" :
                            old.HasProperty("_MainTex") ? "_MainTex" : null;
                        if (texField != null)
                        {
                            var texture = old.GetTexture(texField);
                            if (texture != null) clone.SetTexture("_BaseMap", texture);
                            clone.SetTextureScale("_BaseMap",
                                old.GetTextureScale(texField));
                            clone.SetTextureOffset("_BaseMap",
                                old.GetTextureOffset(texField));
                        }
                        clone.SetVector("_ClipPlane", equation);
                        clone.SetFloat("_ClipEnabled", 1f);
                    }
                }
            }
            catch
            {
                DestroyTemporaryMaterials();
                throw;
            }

            try
            {
                foreach (var binding in bindings)
                    if (binding.Renderer != null)
                        binding.Renderer.sharedMaterials = binding.Temporaries;
                enabled = true;
            }
            catch
            {
                Restore();
                throw;
            }
        }

        public void SetPlane(Vector4 equation)
        {
            if (!enabled) return;
            if (!Finite(equation.x) || !Finite(equation.y) ||
                !Finite(equation.z) || !Finite(equation.w))
                throw new ArgumentOutOfRangeException(nameof(equation));
            foreach (var binding in bindings)
                foreach (var material in binding.Temporaries)
                    if (material != null)
                        material.SetVector("_ClipPlane", equation);
        }

        public void Restore()
        {
            // Restore even if a partial renderer assignment failed.
            foreach (var binding in bindings)
            {
                if (binding.Renderer != null && binding.Temporaries != null)
                    binding.Renderer.sharedMaterials = binding.Originals;
            }
            enabled = false;
            DestroyTemporaryMaterials();
        }

        private void DestroyTemporaryMaterials()
        {
            foreach (var binding in bindings)
            {
                if (binding.Temporaries == null) continue;
                foreach (var material in binding.Temporaries)
                    if (material != null) UnityEngine.Object.Destroy(material);
                binding.Temporaries = null;
            }
        }

        public void Dispose() => Restore();
    }
}
