using System;
using System.Collections.Generic;
using Atlas.Stand;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atlas.Inspection
{
    /// <summary>
    /// Opt-in, local-only opacity preview. Never touches shared material assets,
    /// prefab sources, shader assets or serialized scene renderers. Only the
    /// temporary per-renderer material copies are switched to transparent mode.
    ///
    /// Tested shader families must include URP Lit or Built-in Standard. Other
    /// shaders are left unchanged and counted as unsupported, not faked as alpha.
    /// This is NOT a medical volumetric transparency/segmentation algorithm.
    /// </summary>
    internal sealed class AtlasOpacityPreview : IDisposable
    {
        private sealed class State
        {
            public Renderer Renderer;
            public Material[] Originals;
            public Material[] Copies;
            public MaterialPropertyBlock OriginalProperties;
            public bool Supported;
        }

        private readonly List<State> states = new List<State>();
        private bool active;
        private float alpha = 1f;

        public float Alpha => alpha;
        public int UnsupportedRendererCount { get; private set; }

        public AtlasOpacityPreview(IEnumerable<AtlasStandObject> objects)
        {
            if (objects == null) throw new ArgumentNullException(nameof(objects));
            var seen = new HashSet<Renderer>();
            foreach (var model in objects)
            {
                if (model == null) continue;
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null || !seen.Add(renderer)) continue;
                    var state = new State
                    {
                        Renderer = renderer,
                        Originals = renderer.sharedMaterials,
                        OriginalProperties = new MaterialPropertyBlock()
                    };
                    renderer.GetPropertyBlock(state.OriginalProperties);
                    state.Supported = state.Originals.Length > 0;
                    foreach (var material in state.Originals)
                        if (material == null ||
                            !(material.HasProperty("_Surface") ||
                              material.HasProperty("_Mode")))
                        {
                            state.Supported = false;
                            break;
                        }
                    states.Add(state);
                    if (!state.Supported) UnsupportedRendererCount++;
                }
            }
        }

        public void SetAlpha(float next)
        {
            if (float.IsNaN(next) || float.IsInfinity(next) ||
                next < 0.2f || next > 1f)
                throw new ArgumentOutOfRangeException(nameof(next));
            alpha = next;
            if (alpha >= 0.999f)
            {
                Restore();
                return;
            }

            if (!active)
            {
                foreach (var state in states)
                {
                    if (!state.Supported || state.Renderer == null) continue;
                    var clones = new Material[state.Originals.Length];
                    for (int i = 0; i < state.Originals.Length; i++)
                    {
                        clones[i] = new Material(state.Originals[i])
                        {
                            hideFlags = HideFlags.DontSave
                        };
                        ConfigureTransparent(clones[i]);
                    }
                    state.Copies = clones;
                    state.Renderer.sharedMaterials = clones;
                }
                active = true;
            }
            ReapplyAlphaAfterSelection();
        }

        /// <summary>
        /// Called after AtlasStandObject.SetSelected() may have rewritten its
        /// MaterialPropertyBlock, to preserve selection hue while fading alpha.
        /// </summary>
        public void ReapplyAlphaAfterSelection()
        {
            if (!active) return;
            foreach (var state in states)
            {
                if (!state.Supported || state.Renderer == null) continue;
                foreach (var material in state.Copies)
                {
                    if (material == null) continue;
                    if (material.HasProperty("_BaseColor"))
                    {
                        var baseColor = material.GetColor("_BaseColor");
                        baseColor.a = alpha;
                        material.SetColor("_BaseColor", baseColor);
                    }
                    if (material.HasProperty("_Color"))
                    {
                        var baseColor = material.GetColor("_Color");
                        baseColor.a = alpha;
                        material.SetColor("_Color", baseColor);
                    }
                }
                var block = new MaterialPropertyBlock();
                state.Renderer.GetPropertyBlock(block);
                if (UsesUrp(state.Copies))
                {
                    // Preview's AtlasStandObject.SetSelected writes _BaseColor
                    // with opaque alpha, so preserve its RGB and lower only A.
                    var tint = block.GetColor("_BaseColor");
                    tint.a = alpha;
                    block.SetColor("_BaseColor", tint);
                }
                state.Renderer.SetPropertyBlock(block);
            }
        }

        private static bool UsesUrp(Material[] materials)
        {
            foreach (var m in materials)
                if (m != null && m.HasProperty("_Surface")) return true;
            return false;
        }

        private static void ConfigureTransparent(Material material)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.renderQueue = (int)RenderQueue.Transparent;
            if (material.HasProperty("_Surface"))
            {
                // Universal RP Lit.
                material.SetFloat("_Surface", 1f);
                if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.DisableKeyword("_ALPHATEST_ON");
            }
            else if (material.HasProperty("_Mode"))
            {
                // Legacy Standard shader Fade mode (not premultiplied).
                material.SetFloat("_Mode", 2f);
                material.EnableKeyword("_ALPHABLEND_ON");
                material.DisableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }
        }

        public void Restore()
        {
            if (!active) return;
            foreach (var state in states)
            {
                if (state.Renderer != null)
                {
                    state.Renderer.sharedMaterials = state.Originals;
                    state.Renderer.SetPropertyBlock(state.OriginalProperties);
                }
                if (state.Copies != null)
                {
                    foreach (var material in state.Copies)
                        if (material != null) UnityEngine.Object.Destroy(material);
                    state.Copies = null;
                }
            }
            active = false;
        }

        public void Dispose() => Restore();
    }
}
