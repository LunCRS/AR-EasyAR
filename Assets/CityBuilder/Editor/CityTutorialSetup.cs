using ARPlacement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder.Editor
{
    public static class CityTutorialSetup
    {
        [MenuItem("Tools/City Builder/Tutorial/Apply Tutorial and Clean UI")]
        public static void Apply()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(CityBuilderSetup.ScenePath);
            Configure(Object.FindObjectOfType<CityGameController>(), Object.FindObjectOfType<EasyARCityBridge>(), Object.FindObjectOfType<HandInteractionController>());
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Debug.Log("[CityTutorial] Four lessons, thumbs-up confirmation, clean placement UI and backpack sign configured.");
        }

        public static void Configure(CityGameController game, EasyARCityBridge bridge, HandInteractionController interaction)
        {
            var tutorial = game.GetComponent<CityTutorialController>();
            if (!tutorial) tutorial = game.gameObject.AddComponent<CityTutorialController>();
            tutorial.Game = game; tutorial.Interaction = interaction;
            var diagnostics = game.GetComponent<CityBuilderDiagnostics>();
            if (diagnostics)
            {
                diagnostics.enabled = true; diagnostics.ShowDebugOverlay = false;
                EditorUtility.SetDirty(diagnostics);
            }
            // Keep the hand skeleton available for gesture guidance; the
            // diagnostics text overlay remains hidden separately above.
            game.Settings.ShowHandDebug = true; EditorUtility.SetDirty(game.Settings);
            var placement = bridge.Placement;
            if (placement.Diagnostics) placement.Diagnostics.gameObject.SetActive(false);
            if (bridge.SessionNote) bridge.SessionNote.gameObject.SetActive(false);
            var card = bridge.PlacementStatusCard.GetComponent<RectTransform>();
            card.anchoredPosition = new Vector2(0, -82); card.sizeDelta = new Vector2(-72, 100);
            var heading = card.Find("Heading"); if (heading) heading.gameObject.SetActive(false);
            if (placement.StatusDetail) placement.StatusDetail.gameObject.SetActive(false);
            var status = placement.StatusTitle;
            status.text = "寻找水平面"; status.fontSize = 34; status.alignment = TextAnchor.MiddleCenter;
            Stretch(status.rectTransform, 18, 12);

            var help = card.parent.Find("Plane Search Help") as RectTransform;
            if (!help)
            {
                help = new GameObject("Plane Search Help", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                help.SetParent(card.parent, false);
                var textObject = new GameObject("Search guidance", typeof(RectTransform), typeof(Text));
                textObject.transform.SetParent(help, false);
            }
            help.anchorMin = new Vector2(0, 1); help.anchorMax = Vector2.one; help.pivot = new Vector2(.5f, 1);
            help.anchoredPosition = new Vector2(0, -148); help.sizeDelta = new Vector2(-72, 300);
            var background = help.GetComponent<Image>(); background.color = new Color(.025f, .045f, .065f, .9f); background.raycastTarget = false;
            var guidance = help.GetComponentInChildren<Text>(true); guidance.font = game.HintFont ? game.HintFont : status.font;
            guidance.fontSize = 38; guidance.color = Color.white; guidance.alignment = TextAnchor.MiddleCenter;
            guidance.horizontalOverflow = HorizontalWrapMode.Wrap; guidance.verticalOverflow = VerticalWrapMode.Truncate;
            guidance.raycastTarget = false; guidance.lineSpacing = 1.15f;
            guidance.text = "寻找一个平面展开你的城市！\n平面需要尽量图案丰富，画面杂乱一些\n平整的桌面和地面可能难以识别！";
            Stretch(guidance.rectTransform, 24, 16);
            bridge.PlaneSearchHelp = help.gameObject;
            EditorUtility.SetDirty(tutorial); EditorUtility.SetDirty(bridge);
        }

        private static void Stretch(RectTransform rect, float horizontal, float vertical)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(horizontal, vertical); rect.offsetMax = new Vector2(-horizontal, -vertical);
        }

        [MenuItem("Tools/City Builder/Tutorial/Reset Saved Tutorial Progress")]
        public static void ResetProgress()
        {
            PlayerPrefs.DeleteKey(CityTutorialController.ProgressKey); PlayerPrefs.Save();
            CitySaveStorage.ClearTutorialCompletion(); CitySaveStorage.ResetCacheForEditor();
            foreach (var tutorial in Object.FindObjectsOfType<CityTutorialController>(true)) tutorial.RestartTutorial();
            Debug.Log("[CityTutorial] Current tutorial restarted from lesson one. Persistent tutorial completion cleared.");
        }

        public static void ApplyAndValidate()
        {
            Apply(); CityTutorialChecks.Run(); CityBuilderChecks.Run();
        }

        public static void ApplyAndValidateAndroid()
        {
            Apply(); CityBuilderChecks.Run(); CityTutorialChecks.ValidateAndroidScripts();
        }
    }
}
