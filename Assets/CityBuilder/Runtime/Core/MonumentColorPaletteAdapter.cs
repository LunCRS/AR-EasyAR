using System.Reflection;
using UnityEngine;

namespace CityBuilder
{
    /// <summary>
    /// Runtime equivalent of MonumentRender's GenerateSeries operation. It keeps the
    /// primary building color as a hue choice and derives the five role colors and
    /// surface tints without editing imported materials.
    /// </summary>
    public static class MonumentColorPaletteAdapter
    {
        public struct Series
        {
            public Color Architecture, Accent, Foundation, Water, Ornament;
            public Color TopTint, SideXTint, SideZTint, BottomTint, HeightTint, FaceGradientTint, OcclusionTint;
        }

        private static readonly Color BasisArchitecture = Hex("F5D4B8");
        private static readonly Color BasisAccent = Hex("E66E75");
        private static readonly Color BasisFoundation = Hex("75A6AD");
        private static readonly Color BasisWater = Hex("5CB3BD");
        private static readonly Color BasisOrnament = Hex("F7BA61");
        private static readonly Color BasisTop = Color.white;
        private static readonly Color BasisSideX = Hex("E8D4E8");
        private static readonly Color BasisSideZ = Hex("A8B8D6");
        private static readonly Color BasisBottom = Hex("7580A6");
        private static readonly Color BasisHeight = Hex("A6B8D4");
        private static readonly Color BasisOcclusion = Hex("525C87");
        private const float ModelHueWeight = .4f;

        // These hues follow the V2 MonumentRender model buttons. Batch models
        // without an art-directed entry fall back to their source architecture material.
        private static readonly System.Collections.Generic.Dictionary<string, float> ModelHues =
            new System.Collections.Generic.Dictionary<string, float>(System.StringComparer.Ordinal)
            {
                { "monument.brick-hall", 16 }, { "monument.manhole-pavilion", 211 },
                { "monument.bookshelf", 34 }, { "monument.bin-altar", 45 },
                { "monument.pebble-house", 37 }, { "monument.black-cat", 265 },
                { "monument.red-flower-park", 358 }, { "monument.tree-park", 112 },
                { "monument.hydrant-house", 4 }, { "monument.desk-lamp", 43 },
                { "monument.leaf", 104 }, { "monument.floor-tile", 39 },
                { "monument.plastic-wall", 191 }, { "monument.rail-4", 218 },
                { "monument.tree-fence", 28 }
            };

        private struct PaletteBasis
        {
            public Color Architecture, Accent, Foundation, Water, Ornament;
            public Color TopTint, SideXTint, SideZTint, BottomTint, HeightTint, FaceGradientTint, OcclusionTint;
        }

        public static Series Evaluate(Color primary, UnityEngine.Object palette = null,
            string buildingId = null, float modelBaseHue = -1)
        {
            float baseHueDegrees = modelBaseHue >= 0 ? modelBaseHue : GetKnownModelHue(buildingId);
            if (baseHueDegrees < 0)
            {
                Color fallbackArchitecture = ReadColor(palette, "architecture", BasisArchitecture);
                Color.RGBToHSV(fallbackArchitecture, out float fallbackHue, out _, out _);
                baseHueDegrees = fallbackHue * 360f;
            }
            Color.RGBToHSV(primary, out float inputHue, out _, out _);
            float hueDegrees = Mathf.Repeat(baseHueDegrees + ModelHueWeight * Mathf.DeltaAngle(baseHueDegrees, inputHue * 360f), 360f);
            float hue = hueDegrees / 360f;
            int hueBand = Mathf.CeilToInt(hueDegrees);
            // Match the V2 theme thresholds: Mist through 120, Moon through 240, Sunset after.
            int preset = hueBand <= 120 ? 0 : hueBand <= 240 ? 2 : 1;
            PaletteBasis basis = ReadPresetBasis(preset);
            Color.RGBToHSV(basis.Architecture, out float baseHue, out float baseSaturation, out float baseValue);
            float saturation = CityBuilderSettings.BuildingSaturation;
            float value = CityBuilderSettings.BuildingValue;
            var series = new Series
            {
                Architecture = Color.HSVToRGB(hue, saturation, value),
                Accent = Remap(basis.Accent, hue, saturation, value, baseHue, baseSaturation, baseValue),
                Foundation = Remap(basis.Foundation, hue, saturation, value, baseHue, baseSaturation, baseValue),
                Water = Remap(basis.Water, hue, saturation, value, baseHue, baseSaturation, baseValue),
                Ornament = Remap(basis.Ornament, hue, saturation, value, baseHue, baseSaturation, baseValue),
                TopTint = RemapTint(basis.TopTint, hue, saturation, baseHue, baseSaturation),
                SideXTint = RemapTint(basis.SideXTint, hue, saturation, baseHue, baseSaturation),
                SideZTint = RemapTint(basis.SideZTint, hue, saturation, baseHue, baseSaturation),
                BottomTint = RemapTint(basis.BottomTint, hue, saturation, baseHue, baseSaturation),
                HeightTint = RemapTint(basis.HeightTint, hue, saturation, baseHue, baseSaturation),
                FaceGradientTint = RemapTint(basis.FaceGradientTint, hue, saturation, baseHue, baseSaturation),
                OcclusionTint = RemapTint(basis.OcclusionTint, hue, saturation, baseHue, baseSaturation)
            };
            return series;
        }

        public static void Apply(Renderer renderer, int materialIndex, Color primary,
            MaterialPropertyBlock block, UnityEngine.Object palette = null, string buildingId = null,
            float modelBaseHue = -1)
        {
            if (!renderer) return;
            var materials = renderer.sharedMaterials;
            if (materialIndex < 0 || materialIndex >= materials.Length || !materials[materialIndex]) return;
            var material = materials[materialIndex];
            var series = Evaluate(primary, palette, buildingId, modelBaseHue);
            Color original = material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
            PaletteBasis basis = ReadBasis(palette);
            Color role = RoleColor(material.name, original, series, basis);
            renderer.GetPropertyBlock(block, materialIndex);
            if (material.HasProperty("_Color")) block.SetColor("_Color", role);
            if (material.HasProperty("_MainHue"))
            {
                Color.RGBToHSV(series.Architecture, out float hue, out _, out _);
                block.SetFloat("_MainHue", hue);
            }
            if (material.HasProperty("_TopTint")) block.SetColor("_TopTint", series.TopTint);
            if (material.HasProperty("_SideXTint")) block.SetColor("_SideXTint", series.SideXTint);
            if (material.HasProperty("_SideZTint")) block.SetColor("_SideZTint", series.SideZTint);
            if (material.HasProperty("_BottomTint")) block.SetColor("_BottomTint", series.BottomTint);
            if (material.HasProperty("_HeightTint")) block.SetColor("_HeightTint", series.HeightTint);
            if (material.HasProperty("_FaceGradientTint")) block.SetColor("_FaceGradientTint", series.FaceGradientTint);
            if (material.HasProperty("_OcclusionTint")) block.SetColor("_OcclusionTint", series.OcclusionTint);
            renderer.SetPropertyBlock(block, materialIndex);
        }

        private static Color RoleColor(string materialName, Color original, Series series, PaletteBasis basis)
        {
            string name = (materialName ?? string.Empty).ToLowerInvariant();
            if (name.Contains("color0") || name.Contains("architecture")) return series.Architecture;
            if (name.Contains("color1") || name.Contains("accent")) return series.Accent;
            if (name.Contains("color2") || name.Contains("foundation")) return series.Foundation;
            if (name.Contains("color3") || name.Contains("water")) return series.Water;
            if (name.Contains("color4") || name.Contains("ornament")) return series.Ornament;

            Color[] roles = { series.Architecture, series.Accent, series.Foundation, series.Water, series.Ornament };
            Color[] basisColors = { basis.Architecture, basis.Accent, basis.Foundation, basis.Water, basis.Ornament };
            int nearest = 0; float distance = float.PositiveInfinity;
            for (int i = 0; i < basisColors.Length; i++)
            {
                float d = (original.r - basisColors[i].r) * (original.r - basisColors[i].r) +
                    (original.g - basisColors[i].g) * (original.g - basisColors[i].g) +
                    (original.b - basisColors[i].b) * (original.b - basisColors[i].b);
                if (d < distance) { distance = d; nearest = i; }
            }
            return roles[nearest];
        }

        private static PaletteBasis ReadBasis(UnityEngine.Object palette)
        {
            var result = new PaletteBasis
            {
                Architecture = BasisArchitecture, Accent = BasisAccent, Foundation = BasisFoundation,
                Water = BasisWater, Ornament = BasisOrnament, TopTint = BasisTop, SideXTint = BasisSideX,
                SideZTint = BasisSideZ, BottomTint = BasisBottom, HeightTint = BasisHeight,
                FaceGradientTint = BasisHeight, OcclusionTint = BasisOcclusion
            };
            if (!palette) return result;
            result.Architecture = ReadColor(palette, "architecture", result.Architecture);
            result.Accent = ReadColor(palette, "accent", result.Accent);
            result.Foundation = ReadColor(palette, "foundation", result.Foundation);
            result.Water = ReadColor(palette, "water", result.Water);
            result.Ornament = ReadColor(palette, "ornament", result.Ornament);
            result.TopTint = ReadColor(palette, "topTint", result.TopTint);
            result.SideXTint = ReadColor(palette, "sideXTint", result.SideXTint);
            result.SideZTint = ReadColor(palette, "sideZTint", result.SideZTint);
            result.BottomTint = ReadColor(palette, "bottomTint", result.BottomTint);
            result.HeightTint = ReadColor(palette, "heightTint", result.HeightTint);
            result.FaceGradientTint = ReadColor(palette, "faceGradientTint", result.FaceGradientTint);
            result.OcclusionTint = ReadColor(palette, "occlusionTint", result.OcclusionTint);
            return result;
        }

        private static PaletteBasis ReadPresetBasis(int preset)
        {
            var result = new PaletteBasis
            {
                Architecture = BasisArchitecture, Accent = BasisAccent, Foundation = BasisFoundation,
                Water = BasisWater, Ornament = BasisOrnament, TopTint = BasisTop, SideXTint = BasisSideX,
                SideZTint = BasisSideZ, BottomTint = BasisBottom, HeightTint = BasisHeight,
                FaceGradientTint = BasisHeight, OcclusionTint = BasisOcclusion
            };
            if (preset == 1)
            {
                result.Architecture = Hex("F4B78D"); result.Accent = Hex("BB5271");
                result.Foundation = Hex("847CA5"); result.Water = Hex("6FADBB"); result.Ornament = Hex("F4D18C");
                result.TopTint = Color.white; result.SideXTint = Hex("F0BCD0"); result.SideZTint = Hex("A599C6");
                result.BottomTint = Hex("7E648C"); result.HeightTint = Hex("B49AC4");
                result.FaceGradientTint = result.HeightTint; result.OcclusionTint = Hex("684D7E");
            }
            else if (preset == 2)
            {
                result.Architecture = Hex("ACCCE0"); result.Accent = Hex("D583A6");
                result.Foundation = Hex("657EAE"); result.Water = Hex("528FA9"); result.Ornament = Hex("F6D99C");
                result.TopTint = Color.white; result.SideXTint = Hex("B1BEE2"); result.SideZTint = Hex("8591BD");
                result.BottomTint = Hex("555981"); result.HeightTint = Hex("9299CA");
                result.FaceGradientTint = result.HeightTint; result.OcclusionTint = Hex("44436E");
            }
            return result;
        }

        public static float GetKnownModelHue(string buildingId)
        {
            if (!string.IsNullOrEmpty(buildingId))
            {
                int variant = buildingId.IndexOf('/');
                if (variant >= 0) buildingId = buildingId.Substring(0, variant);
            }
            if (string.IsNullOrEmpty(buildingId) || !ModelHues.TryGetValue(buildingId, out float hue)) return -1;
            return hue;
        }

        public static float GetModelBaseHue(string buildingId, Renderer[] renderers, UnityEngine.Object palette = null)
        {
            float knownHue = GetKnownModelHue(buildingId);
            if (knownHue >= 0) return knownHue;
            if (renderers != null)
                foreach (var renderer in renderers)
                {
                    if (!renderer) continue;
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (!material || (!material.name.ToLowerInvariant().Contains("color0") &&
                            !material.name.ToLowerInvariant().Contains("architecture"))) continue;
                        Color color = material.HasProperty("_Color") ? material.GetColor("_Color") :
                            material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.white;
                        Color.RGBToHSV(color, out float hue, out _, out _);
                        return hue * 360f;
                    }
                }
            Color fallback = ReadColor(palette, "architecture", BasisArchitecture);
            Color.RGBToHSV(fallback, out float fallbackHue, out _, out _);
            return fallbackHue * 360f;
        }

        private static Color ReadColor(UnityEngine.Object palette, string fieldName, Color fallback)
        {
            if (!palette) return fallback;
            FieldInfo field = palette.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.Public);
            if (field != null && field.FieldType == typeof(Color) && field.GetValue(palette) is Color value)
                return value;
            return fallback;
        }

        private static Color Remap(Color basis, float hue, float saturation, float value,
            float baseHue, float baseSaturation, float baseValue)
        {
            Color.RGBToHSV(basis, out float roleHue, out float roleSaturation, out float roleValue);
            return Color.HSVToRGB(Mathf.Repeat(roleHue + hue - baseHue, 1f),
                Mathf.Clamp01(roleSaturation * saturation / Mathf.Max(baseSaturation, .001f)),
                Mathf.Clamp01(roleValue * value / Mathf.Max(baseValue, .001f)));
        }

        private static Color RemapTint(Color basis, float hue, float saturation,
            float baseHue, float baseSaturation)
        {
            Color.RGBToHSV(basis, out float roleHue, out float roleSaturation, out float roleValue);
            return Color.HSVToRGB(Mathf.Repeat(roleHue + hue - baseHue, 1f),
                Mathf.Clamp01(roleSaturation * saturation / Mathf.Max(baseSaturation, .001f)), roleValue);
        }

        private static Color Hex(string value)
        {
            ColorUtility.TryParseHtmlString("#" + value, out Color color);
            return color;
        }
    }
}
