using UnityEngine;

namespace MonumentRender
{
    [ExecuteAlways, RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    [AddComponentMenu("Monument Render/Camera Composite")]
    public sealed class MonumentComposite : MonoBehaviour
    {
        public MonumentPalette palette;
        // Explicit serialized reference prevents the hidden shader being stripped in builds.
        public Shader compositeShader;
        private Material material;

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            Shader shader = compositeShader != null ? compositeShader :
                (palette != null ? palette.compositeShader : null);
            if (palette == null || shader == null || !shader.isSupported)
            {
                Graphics.Blit(source, destination);
                return;
            }
            if (material != null && material.shader != shader) Release();
            if (material == null)
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

            material.SetColor("_Bottom", palette.overlayBottom);
            material.SetColor("_Top", palette.overlayTop);
            material.SetFloat("_Overlay", palette.overlayStrength);
            material.SetFloat("_Saturation", palette.saturation);
            material.SetFloat("_Exposure", palette.exposure);
            material.SetColor("_VignetteColor", palette.vignetteColor);
            material.SetFloat("_Vignette", palette.vignetteStrength);
            material.SetFloat("_Softness", palette.vignetteSoftness);
            Graphics.Blit(source, destination, material);
        }

        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
        private void Release()
        {
            if (material == null) return;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
            material = null;
        }
    }
}
