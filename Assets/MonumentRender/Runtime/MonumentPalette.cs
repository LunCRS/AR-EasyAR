using UnityEngine;

namespace MonumentRender
{
    [CreateAssetMenu(menuName = "Monument Render/Palette", fileName = "MonumentPalette")]
    public sealed class MonumentPalette : ScriptableObject
    {
        [Header("五个材质色槽：建筑 / 强调 / 台基 / 水面 / 装饰")]
        public Color architecture = new Color(0.96f, 0.83f, 0.72f);
        public Color accent = new Color(0.90f, 0.43f, 0.46f);
        public Color foundation = new Color(0.46f, 0.65f, 0.68f);
        public Color water = new Color(0.36f, 0.70f, 0.74f);
        public Color ornament = new Color(0.97f, 0.73f, 0.38f);

        [Header("整套半透明")]
        public bool transparent;
        [Range(0, 1)] public float opacity = 0.5f;

        [Header("分面与高度渐变（世界坐标）")]
        public Color topTint = Color.white;
        public Color sideXTint = new Color(0.91f, 0.83f, 0.91f);
        public Color sideZTint = new Color(0.66f, 0.72f, 0.84f);
        public Color bottomTint = new Color(0.46f, 0.50f, 0.65f);
        [Range(0, 1)] public float faceStrength = 0.8f;
        public Color heightTint = new Color(0.65f, 0.72f, 0.83f);
        public float heightBottom = 0;
        public float heightTop = 7;
        [Range(0, 1)] public float heightStrength = 0.18f;

        [Header("面内渐变（模型原始 UV0）")]
        public Color faceGradientTint = new Color(0.8f, 0.85f, 0.95f);
        [Range(0, 1)] public float faceGradientStrength = 0;
        [Range(0, 360)] public float faceGradientAngle = 90;

        [Header("AO 与可选实时阴影")]
        public Color occlusionTint = new Color(0.32f, 0.36f, 0.53f);
        [Range(0, 1)] public float occlusionStrength = 0.7f;
        [Range(0, 1)] public float realtimeShadowStrength = 0.15f;

        [Header("相机叠色（Game 视图）")]
        public Color background = new Color(0.76f, 0.85f, 0.86f);
        public Color overlayBottom = new Color(0.47f, 0.64f, 0.78f);
        public Color overlayTop = new Color(1f, 0.86f, 0.74f);
        [Range(0, 1)] public float overlayStrength = 0.12f;
        [Range(0, 2)] public float saturation = 0.92f;
        [Range(-2, 2)] public float exposure = 0;
        public Color vignetteColor = new Color(0.23f, 0.28f, 0.41f);
        [Range(0, 1)] public float vignetteStrength = 0.16f;
        [Range(0.1f, 1)] public float vignetteSoftness = 0.65f;

        [Header("生成资源（由工具维护）")]
        public Shader surfaceShader;
        public Shader compositeShader;
        public Material[] materials = new Material[0];

        public Color GetColor(int slot)
        {
            switch (slot)
            {
                case 1: return accent;
                case 2: return foundation;
                case 3: return water;
                case 4: return ornament;
                default: return architecture;
            }
        }
    }
}
