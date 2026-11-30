using UnityEngine;

namespace CityBuilder
{
    /// <summary>
    /// Shared colour tokens for the light and dark mobile interfaces defined in Figma.
    /// Asset variants are resolved independently; these values keep runtime labels,
    /// buttons and overlays consistent with the selected appearance.
    /// </summary>
    public enum CityThemeMode
    {
        Light,
        Dark,
    }

    public static class CityTheme
    {
        private const string PreferenceKey = "CityBuilder.Theme";

        public static CityThemeMode Mode
        {
            get => (CityThemeMode)PlayerPrefs.GetInt(PreferenceKey, (int)CityThemeMode.Light);
            set
            {
                PlayerPrefs.SetInt(PreferenceKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static bool IsDark => Mode == CityThemeMode.Dark;
        public static Color Ink => IsDark ? new Color(.96f, .97f, 1f) : new Color(.09f, .09f, .16f);
        public static Color Accent => IsDark ? new Color(.98f, .25f, .46f) : new Color(.98f, .15f, .34f);
        public static Color Overlay => IsDark ? new Color(0f, 0f, 0f, .62f) : new Color(0f, 0f, 0f, .28f);
        public static Color BodyText => IsDark ? new Color(.96f, .97f, 1f) : new Color(.08f, .08f, .10f);
    }
}
