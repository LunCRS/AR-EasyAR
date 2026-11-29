using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    public static class CityInterfaceArt
    {
        public const string Root = "CityInterface/";
        public static readonly Color Ink = new Color(.10f, .10f, .18f);
        public static readonly Color Pink = new Color(1f, .25f, .48f);
        public static readonly Color Teal = new Color(.29f, .80f, .76f);

        public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position; rect.sizeDelta = size; return rect;
        }

        public static Image Art(string asset, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var image = Rect(asset, parent, anchor, position, size).gameObject.AddComponent<Image>();
            image.sprite = Resources.Load<Sprite>(Root + asset);
            image.preserveAspect = true; image.raycastTarget = false;
            return image;
        }

        public static Button Button(string asset, Transform parent, Vector2 anchor, Vector2 position,
            Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var image = Art(asset, parent, anchor, position, size); image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            var colors = button.colors; colors.disabledColor = new Color(1, 1, 1, .55f); button.colors = colors;
            button.onClick.AddListener(action); return button;
        }

        public static Text Text(string name, Transform parent, Font font, int size, Color color)
        {
            var text = Rect(name, parent, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject.AddComponent<Text>();
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(18, 10); text.rectTransform.offsetMax = new Vector2(-18, -10);
            text.font = font ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size; text.color = color; text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false; text.raycastTarget = false;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = Mathf.Max(18, size / 2); text.resizeTextMaxSize = size;
            return text;
        }
    }
}
