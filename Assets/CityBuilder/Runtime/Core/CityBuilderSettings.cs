using System;
using System.Reflection;
using UnityEngine;

namespace CityBuilder
{
    [CreateAssetMenu(menuName = "City Builder/Settings")]
    public sealed class CityBuilderSettings : ScriptableObject
    {
        public const int BuildingColorCount = 12;
        // Match MonumentRender's main-color controls. Selection and randomization
        // provide only hue; the shader palette owns saturation/value relationships.
        public const float BuildingSaturation = .25f;
        public const float BuildingValue = .96f;
        public GameObject[] BuildingPrefabs;
        public CityBuildingCatalog BuildingCatalog;
        [Tooltip("Capsule residents; each prefab carries a different expression.")]
        public GameObject[] ResidentPrefabs;
        public GameObject BaseFountainPrefab;
        public Material ArchitectureMaterial;
        public Material AccentMaterial;
        public Material FoundationMaterial;
        [Tooltip("MonumentRender/Generated/MonumentKit/Palette.asset")]
        public UnityEngine.Object MonumentPalette;
        public float CellSize = 0.048905864f;
        [HideInInspector] public int CollectionCount = 6; // Legacy serialized field; batches now contain 2 or 3.
        public int RandomSeed = 20261026;
        public float CollectionMinRadius = 1.6f;
        public float CollectionMaxRadius = 3.2f;
        public float SnapRadiusInCells = 1.35f;
        public float SnapDuration = 0.18f;
        public float InventoryDuration = 0.35f;
        public float InventoryScale = 0.72f;
        public float PinchStart = 0.35f;
        public float PinchRelease = 0.48f;
        public int ConfirmFrames = 2;
        public float LostHandGrace = 0.2f;
        public float LandmarkSmoothing = 0.04f;
        public float DragSmoothing = 0.06f;
        public float RayDistance = 20f;
        public float GrabRadius = 0.02f;
        public float ColorOpenDelay = 1.5f;
        public float ColorConfirmDelay = 1f;
        public float ColorTimeout = 8f;
        public float ColorCooldown = 0.6f;
        [Min(0.1f)] public float MinimumBuildingAreaScale = 0.1f;
        [Header("City scale")]
        [Min(0.01f)] public float AreaScaleSmoothing = 0.12f;
        [Header("City reveal gesture")]
        [Min(0.1f)] public float RevealFistHoldSeconds = 1f;
        [Range(0f, 1f)] public float PalmUpMinimumAlignment = 0.35f;
        [Range(5, 30)] public int HandFramesPerSecond = 20;
        [Range(256, 1280)] public int HandImageMaxDimension = 640;
        public bool ShowHandDebug = true;

        private static readonly Color[] FallbackColors = {
            new Color(.96f, .83f, .72f), new Color(.90f, .43f, .46f), new Color(.46f, .65f, .68f),
            new Color(.36f, .70f, .74f), new Color(.97f, .73f, .38f), new Color(.78f, .63f, .72f)
        };

        // The palette is deliberately read through UnityEngine.Object so the Core assembly does not
        // acquire a dependency on the artist-owned MonumentRender runtime assembly.
        public Color PaletteArchitecture => LimitBuildingSaturation(ReadPaletteColor("architecture", FallbackColors[0]));
        public Color PaletteAccent => LimitBuildingSaturation(ReadPaletteColor("accent", FallbackColors[1]));
        public Color PaletteFoundation => LimitBuildingSaturation(ReadPaletteColor("foundation", FallbackColors[2]));
        public Color PaletteWater => LimitBuildingSaturation(ReadPaletteColor("water", FallbackColors[3]));
        public Color PaletteOrnament => LimitBuildingSaturation(ReadPaletteColor("ornament", FallbackColors[4]));

        public Color BaseColor => Color.Lerp(PaletteFoundation, new Color(.34f, .35f, .36f), .42f);

        public Color ColorFromSeed(int seed)
        {
            int index = (int)((uint)seed % BuildingColorCount);
            return GetSelectionColor(index);
        }

        public Color GetSelectionColor(int sector)
        {
            // Retain the old inner ring's middle hues: 10, 40, ... 340 degrees.
            return ColorFromHue(Mathf.Repeat(sector, BuildingColorCount) / BuildingColorCount + 1f / 36f);
        }

        public Color[] GetBuildingColors()
        {
            var colors = new Color[BuildingColorCount];
            for (int i = 0; i < colors.Length; i++) colors[i] = GetSelectionColor(i);
            return colors;
        }

        public Color[] GetSelectionColors()
        {
            return GetBuildingColors();
        }

        public Color ColorFromHue(float hue)
        {
            return Color.HSVToRGB(Mathf.Repeat(hue, 1f), BuildingSaturation, BuildingValue);
        }

        public static Color NormalizeBuildingColor(Color color)
        {
            Color.RGBToHSV(color, out float hue, out _, out _);
            return Color.HSVToRGB(hue, BuildingSaturation, BuildingValue);
        }

        public static Color LimitBuildingSaturation(Color color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out float value);
            var result = Color.HSVToRGB(hue, Mathf.Min(saturation, BuildingSaturation), value);
            result.a = color.a;
            return result;
        }

        private Color ReadPaletteColor(string fieldName, Color fallback)
        {
            if (!MonumentPalette) return fallback;
            FieldInfo field = MonumentPalette.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.Public);
            if (field != null && field.FieldType == typeof(Color) && field.GetValue(MonumentPalette) is Color value)
                return value;
            return fallback;
        }

        // Fallback for editor-only callers that do not yet have a settings instance.
        public static Color FallbackColorFromSeed(int seed)
        {
            int index = (int)((uint)seed % BuildingColorCount);
            return Color.HSVToRGB(index / (float)BuildingColorCount + 1f / 36f, BuildingSaturation, BuildingValue);
        }
    }
}
