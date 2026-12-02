using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // Local account and collection pages; online features remain placeholders.
    public sealed partial class CityPagesUI : MonoBehaviour
    {
        private EasyARCityBridge bridge;
        private RectTransform safe, fullScreenParent, page;
        private InputField player, world;
        public bool IsOpen => page;
        private string pageKind;
        private bool returnToCommunity;
        private static readonly Color Ink = new Color(.08f, .12f, .19f);
        private static readonly Color Pink = new Color(.99f, .22f, .37f);
        private static readonly Color Teal = new Color(.28f, .78f, .73f);

        public void Bind(EasyARCityBridge owner, RectTransform parent, RectTransform fullScreen = null)
        {
            bridge = owner;
            safe = parent;
            fullScreenParent = fullScreen ? fullScreen : parent;
        }

        public void Open(string kind)
        {
            if (!bridge || !bridge.Game || !safe) return;
            ReleaseInventoryPreviews();
            discardDialog = null;
            if (page) { page.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(page.gameObject); }
            pageKind = kind;
            bridge.Interaction?.CancelAll();
            bridge.Game.UIOverlayOpen = true;
            string figmaResource = FigmaResource(kind);
            bool figmaPage = !string.IsNullOrEmpty(figmaResource) && Resources.Load<Texture2D>(figmaResource);
            // Figma exports are artwork meant to reach under the system insets.
            // The plain editing page retains the original safe-area layout.
            var parent = figmaPage ? fullScreenParent : safe;
            page = Rect("Page " + kind, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            page.offsetMin = page.offsetMax = Vector2.zero;
            page.SetAsLastSibling();
            if (figmaPage)
            {
                var background = page.gameObject.AddComponent<RawImage>();
                background.texture = Resources.Load<Texture2D>(figmaResource);
                background.color = Color.white;
                background.raycastTarget = false;
                if (kind == "community") BuildCommunityNavigation();
                else BuildFigmaBackNavigation();
            }
            else
            {
                page.gameObject.AddComponent<Image>().color = new Color(.09f, .12f, .18f, 1f);
                Button("Back", "<  BACK", new Vector2(0, 1), new Vector2(130, -80), new Vector2(200, 64), Teal, Close);
            }
            if (kind == "profile") BuildProfile();
            else if (kind == "profile-edit") BuildProfileEditor();
            else if (kind == "inventory") BuildInventory();
            else if (kind == "community") BuildCommunity();
            else if (kind == "npc-log") BuildNpcLog();
            else BuildProgress();
        }

        private void Close()
        {
            bool restoreCommunity = returnToCommunity && pageKind != "community";
            if (page) { page.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(page.gameObject); }
            page = null;
            ReleaseInventoryPreviews();
            inventoryRevision = null;
            if (restoreCommunity)
            {
                returnToCommunity = false;
                Open("community");
                return;
            }
            if (bridge && bridge.Game) bridge.Game.UIOverlayOpen = false;
        }

        // Used by the persistent Home control in the gameplay navigation bar.
        // It returns to the AR/game view without restarting the onboarding scene.
        public void ReturnToGameView() => Close();

        private void OpenFromCommunity(string kind)
        {
            returnToCommunity = true;
            Open(kind);
        }

        private void BuildCommunityNavigation()
        {
            // The Figma export supplies the artwork; live buttons preserve the
            // Community, Achievement, and Profile feature links.
            var back = Rect("Back", page, new Vector2(0, 1), new Vector2(0, 1), new Vector2(105, -125), new Vector2(110, 110));
            var backImage = back.gameObject.AddComponent<Image>();
            backImage.color = Color.clear;
            var backButton = back.gameObject.AddComponent<Button>();
            backButton.targetGraphic = backImage;
            backButton.onClick.AddListener(Close);
            Label("<", new Vector2(.5f, .5f), Vector2.zero, new Vector2(100, 110), 105, Ink, back);

            CommunityIconButton("world_icon", new Vector2(-180, -125), () => { });
            var communityUnderline = Rect("Community selected", page, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(-180, -202), new Vector2(92, 9));
            var underlineImage = communityUnderline.gameObject.AddComponent<Image>();
            underlineImage.color = Ink;
            underlineImage.raycastTarget = false;
            CommunityIconButton("achievement", new Vector2(0, -125), () => OpenFromCommunity("progress"));
            CommunityIconButton("profile_icon", new Vector2(180, -125), () => OpenFromCommunity("profile"));
        }

        private void CommunityIconButton(string asset, Vector2 position, UnityEngine.Events.UnityAction action)
        {
            CityInterfaceArt.Button(asset, page, new Vector2(.5f, 1), position, new Vector2(92, 92), action);
        }

        private static string FigmaResource(string kind)
        {
            if (kind == "community") return "社区界面/iPhone 17 - 250";
            if (kind == "progress") return "收集进度界面/iPhone 17 - 250";
            if (kind == "profile") return "个人主页界面/iPhone 17 - 250";
            return null;
        }

        private void BuildFigmaBackNavigation()
        {
            var back = Rect("Back", page, new Vector2(0, 1), new Vector2(0, 1), new Vector2(105, -125), new Vector2(110, 110));
            var image = back.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            var button = back.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(Close);
            Label("<", new Vector2(.5f, .5f), Vector2.zero, new Vector2(100, 110), 105, Ink, back);
        }

        private void BuildProfile()
        {
            if (Resources.Load<Texture2D>(FigmaResource("profile")))
            {
                // The pencil and Settings row lead to the existing editable profile
                // form, while this screen keeps the Figma profile layout intact.
                TransparentButton("Edit profile", new Vector2(.5f, 1), new Vector2(250, -500), new Vector2(140, 140), () => Open("profile-edit"));
                TransparentButton("Profile settings", new Vector2(.5f, 1), new Vector2(0, -2050), new Vector2(820, 170), () => Open("profile-edit"));
                return;
            }
            BuildProfileEditor();
        }

        private void BuildProfileEditor()
        {
            Label("Profile", new Vector2(.5f, 1), new Vector2(0, -175), new Vector2(800, 80), 58, Color.white);
            NewArt("profile_icon", new Vector2(.5f, 1), new Vector2(0, -365), new Vector2(240, 240));
            NewArt("world_icon", new Vector2(.5f, 1), new Vector2(-390, -775), new Vector2(68, 68));
            Label("PLAYER NAME", new Vector2(.5f, 1), new Vector2(0, -545), new Vector2(750, 48), 27, Color.white);
            player = Field(new Vector2(0, -610), PlayerPrefs.GetString(CityOnboarding.PlayerNameKey, ""));
            Label("WORLD NAME", new Vector2(.5f, 1), new Vector2(0, -710), new Vector2(750, 48), 27, Color.white);
            world = Field(new Vector2(0, -775), PlayerPrefs.GetString(CityOnboarding.WorldNameKey, ""));
            Button("Save", "SAVE PROFILE", new Vector2(.5f, 1), new Vector2(0, -875), new Vector2(370, 72), Pink, () => {
                if (!string.IsNullOrWhiteSpace(player.text)) PlayerPrefs.SetString(CityOnboarding.PlayerNameKey, player.text.Trim());
                if (!string.IsNullOrWhiteSpace(world.text)) PlayerPrefs.SetString(CityOnboarding.WorldNameKey, world.text.Trim());
                PlayerPrefs.Save(); Close();
            });
            Art("album", new Vector2(.5f, 1), new Vector2(0, -1045), new Vector2(220, 54));
            Label("No photos yet", new Vector2(.5f, 1), new Vector2(0, -1160), new Vector2(750, 80), 36, Color.white);
            Label("Photo album coming soon", new Vector2(.5f, 1), new Vector2(0, -1230), new Vector2(750, 60), 27, new Color(.75f, .82f, .84f));
            Art("pink_character", new Vector2(.2f, 0), new Vector2(0, 180), new Vector2(100, 140));
            Art("white_character", new Vector2(.8f, 0), new Vector2(0, 180), new Vector2(100, 110));
        }

        private void BuildCommunity()
        {
            // When the Figma export is present, it is the complete page artwork.
            if (Resources.Load<Texture2D>("社区界面/iPhone 17 - 250")) return;
            Label("COMMUNITY", new Vector2(.5f, 1), new Vector2(0, -175), new Vector2(800, 80), 58, Color.white);
            NewArt("others_creations", new Vector2(.5f, 1), new Vector2(0, -320), new Vector2(780, 64));
            NewArt("community_creation", new Vector2(.5f, .52f), Vector2.zero, new Vector2(650, 730));
            Label("DESIGN PREVIEW", new Vector2(.5f, .52f), new Vector2(0, -405), new Vector2(800, 50), 26, CityInterfaceArt.Teal);
            Label("社区分享即将开放", new Vector2(.5f, 0), new Vector2(0, 150), new Vector2(800, 70), 32, Color.white);
        }

        private void BuildProgress()
        {
            if (Resources.Load<Texture2D>(FigmaResource("progress")))
            {
                int totalTypes = 0;
                var validDefinitions = new HashSet<int>();
                var catalogEntries = bridge.Game.Settings && bridge.Game.Settings.BuildingCatalog ? bridge.Game.Settings.BuildingCatalog.Entries : null;
                if (catalogEntries != null)
                    for (int i = 0; i < catalogEntries.Length; i++)
                        if (catalogEntries[i] != null && catalogEntries[i].Prefab) { totalTypes++; validDefinitions.Add(i); }

                var ownedDefinitions = new HashSet<int>();
                var currentModel = bridge.Game.Model;
                if (currentModel != null)
                    foreach (var record in currentModel.Records.Values)
                        if (!record.IsBase && record.Location != BuildingLocation.Collectible &&
                            !(record.Location == BuildingLocation.Dragging && record.DragSource == BuildingLocation.Collectible) &&
                            validDefinitions.Contains(record.Definition)) ownedDefinitions.Add(record.Definition);

                float completion = totalTypes > 0 ? (float)ownedDefinitions.Count / totalTypes : 0;
                int residents = currentModel != null && currentModel.Population != null ? currentModel.Population.Count : 0;
                int placed = currentModel != null ? currentModel.PlacedBuildingCount : 0;
                Label(Mathf.RoundToInt(completion * 100) + "%", new Vector2(.5f, 1), new Vector2(0, -1260), new Vector2(600, 100), 70, Ink);
                var track = Rect("Progress track", page, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -1370), new Vector2(700, 34));
                track.gameObject.AddComponent<Image>().color = new Color(.18f, .16f, .27f, .18f);
                var fill = Rect("Progress fill", track, Vector2.zero, new Vector2(completion, 1), Vector2.zero, Vector2.zero);
                fill.offsetMin = fill.offsetMax = Vector2.zero; fill.gameObject.AddComponent<Image>().color = Teal;
                Label("CURRENTLY OWNED BUILDING TYPES", new Vector2(.5f, 1), new Vector2(0, -1480), new Vector2(850, 52), 26, Ink);
                Label(ownedDefinitions.Count + " / " + totalTypes, new Vector2(.5f, 1), new Vector2(0, -1560), new Vector2(650, 90), 48, Ink);
                Label("BUILDINGS PLACED   " + placed, new Vector2(.5f, 1), new Vector2(0, -1710), new Vector2(750, 58), 32, Ink);
                Label("RESIDENTS   " + residents, new Vector2(.5f, 1), new Vector2(0, -1790), new Vector2(750, 58), 32, Ink);
                return;
            }
            Art("progress_title", new Vector2(.5f, 1), new Vector2(0, -190), new Vector2(720, 49));
            NewArt("achievement", new Vector2(.5f, 1), new Vector2(0, -285), new Vector2(90, 104));
            int total = 0;
            var valid = new HashSet<int>();
            var entries = bridge.Game.Settings && bridge.Game.Settings.BuildingCatalog ? bridge.Game.Settings.BuildingCatalog.Entries : null;
            if (entries != null) for (int i = 0; i < entries.Length; i++) if (entries[i] != null && entries[i].Prefab) { total++; valid.Add(i); }
            var owned = new HashSet<int>();
            var model = bridge.Game.Model;
            if (model != null) foreach (var record in model.Records.Values)
                if (!record.IsBase && record.Location != BuildingLocation.Collectible &&
                    !(record.Location == BuildingLocation.Dragging && record.DragSource == BuildingLocation.Collectible) && valid.Contains(record.Definition)) owned.Add(record.Definition);
            float fraction = total > 0 ? (float)owned.Count / total : 0;
            Label(Mathf.RoundToInt(fraction * 100) + "%", new Vector2(.5f, 1), new Vector2(0, -385), new Vector2(700, 110), 82, Color.white);
            var track = Rect("Progress track", page, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -495), new Vector2(760, 45));
            track.gameObject.AddComponent<Image>().color = new Color(.85f, .88f, .89f);
            var fill = Rect("Progress fill", track, Vector2.zero, new Vector2(fraction, 1), Vector2.zero, Vector2.zero);
            fill.offsetMin = fill.offsetMax = Vector2.zero; fill.gameObject.AddComponent<Image>().color = Teal;
            Label("CURRENTLY OWNED BUILDING TYPES", new Vector2(.5f, 1), new Vector2(0, -615), new Vector2(850, 70), 32, Color.white);
            Label(owned.Count + " / " + total, new Vector2(.5f, 1), new Vector2(0, -705), new Vector2(800, 80), 50, Color.white);
            int residents = model != null && model.Population != null ? model.Population.Count : 0;
            int placed = model != null ? model.PlacedBuildingCount : 0;
            Label("BUILDINGS PLACED     " + placed, new Vector2(.5f, 1), new Vector2(0, -900), new Vector2(850, 80), 36, Color.white);
            Label("RESIDENTS     " + residents, new Vector2(.5f, 1), new Vector2(0, -1000), new Vector2(850, 80), 36, Color.white);
            Label("Progress reflects the building types currently in your town and inventory.", new Vector2(.5f, 1), new Vector2(0, -1140), new Vector2(800, 120), 28, new Color(.75f, .82f, .84f));
            Art("green_character", new Vector2(.5f, 0), new Vector2(0, 160), new Vector2(120, 180));
        }

        private void BuildNpcLog()
        {
            Label("NPC OBSERVATION LOG", new Vector2(.5f, 1), new Vector2(0, -175), new Vector2(900, 80), 48, Color.white);
            var cards = bridge.Game.Dialogue != null ? bridge.Game.Dialogue.Log.Cards : null;
            if (cards == null || cards.Count == 0)
            { Label("No observations yet", new Vector2(.5f, 1), new Vector2(0, -360), new Vector2(800, 80), 36, Color.white); return; }
            float y = -300;
            int shown = 0;
            foreach (var card in cards)
            {
                if (shown++ >= 12) break;
                string title = card.category == "tile-move" ? "Player moved " + card.tileName : "Town life";
                Label(title + (string.IsNullOrEmpty(card.worldChange) ? "" : " · " + card.worldChange), new Vector2(.5f, 1), new Vector2(0, y), new Vector2(900, 48), 28, Color.white);
                y -= 42;
                for (int i = 0; i < card.bubbles.Count && i < 6; i++)
                {
                    var bubble = card.bubbles[i];
                    Label(bubble.displayName + " · \"" + bubble.text + "\"", new Vector2(.5f, 1), new Vector2(0, y), new Vector2(930, 42), 23, new Color(.78f, .86f, .88f));
                    y -= 38;
                }
                y -= 18;
                if (y < -1700) break;
            }
        }

        private InputField Field(Vector2 position, string value)
        {
            var rect = Rect("Input", page, new Vector2(.5f, 1), new Vector2(.5f, 1), position, new Vector2(690, 70));
            var bg = rect.gameObject.AddComponent<Image>(); bg.color = Color.white;
            var input = rect.gameObject.AddComponent<InputField>(); input.targetGraphic = bg; input.characterLimit = 32;
            var text = Label("", new Vector2(.5f, .5f), Vector2.zero, new Vector2(650, 65), 32, Ink, rect);
            text.supportRichText = false; input.textComponent = text; input.text = value;
            return input;
        }

        private void Art(string asset, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rect = Rect(asset, page, anchor, anchor, pos, size);
            var art = rect.gameObject.AddComponent<RawImage>(); art.texture = Resources.Load<Texture2D>("CityPages/" + asset); art.raycastTarget = false;
        }
        private Text Label(string value, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, Color color, Transform parent = null)
        {
            var rect = Rect("Label", parent ? parent : page, anchor, anchor, pos, size);
            var label = rect.gameObject.AddComponent<Text>(); label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (bridge && bridge.Game && bridge.Game.HintFont) label.font = bridge.Game.HintFont;
            label.supportRichText = false;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 18; label.resizeTextMaxSize = fontSize;
            label.text = value; label.fontSize = fontSize; label.color = color; label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
            return label;
        }
        private void Button(string name, string caption, Vector2 anchor, Vector2 pos, Vector2 size, Color color, UnityEngine.Events.UnityAction action)
        {
            var rect = Rect(name, page, anchor, anchor, pos, size); var image = rect.gameObject.AddComponent<Image>(); image.color = color;
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(action);
            var text = Label(caption, new Vector2(.5f, .5f), Vector2.zero, size, 27, Color.white, rect); text.fontStyle = FontStyle.Bold;
        }
        private void TransparentButton(string name, Vector2 anchor, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var rect = Rect(name, page, anchor, anchor, position, size);
            var image = rect.gameObject.AddComponent<Image>(); image.color = Color.clear;
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(action);
        }
        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 pos, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform; rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max; rect.anchoredPosition = pos; rect.sizeDelta = size; return rect;
        }
        private void OnDisable() { if (bridge && bridge.Game && page) bridge.Game.UIOverlayOpen = false; }
    }
}
