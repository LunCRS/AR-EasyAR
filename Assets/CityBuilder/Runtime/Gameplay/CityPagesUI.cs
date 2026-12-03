using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // Local account and collection pages; online features remain placeholders.
    public sealed partial class CityPagesUI : MonoBehaviour
    {
        private EasyARCityBridge bridge;
        private RectTransform safe, fullScreenParent, page;
        private RectTransform inventoryContent;
        private InputField player;
        public bool IsOpen => page;
        // Shared with CityPagesInventory.cs (this class is split across partial files).
        private string pageKind;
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
            inventoryContent = null;
            if (page) { page.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(page.gameObject); }
            pageKind = kind;
            bridge.Interaction?.CancelAll();
            bridge.Game.UIOverlayOpen = true;
            string figmaResource = FigmaResource(kind);
            bool figmaPage = !string.IsNullOrEmpty(figmaResource) && LoadPageTexture(figmaResource);
            // Figma exports are artwork meant to reach under the system insets.
            // Backpack is the exception: it is a content panel below the persistent
            // Home/Loot/Build header, rather than a page that replaces that header.
            bool belowGameplayHeader = kind == "inventory";
            var parent = figmaPage && !belowGameplayHeader ? fullScreenParent : safe;
            page = Rect("Page " + kind, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            page.offsetMin = belowGameplayHeader ? new Vector2(0, -80) : Vector2.zero;
            page.offsetMax = Vector2.zero;
            page.SetAsLastSibling();
            if (figmaPage)
            {
                if (kind == "inventory")
                {
                    // Fill the complete available page first, including the bottom
                    // safe-area inset. The Figma backpack artwork itself begins
                    // below the persistent gameplay header.
                    var fill = page.gameObject.AddComponent<Image>();
                    fill.color = new Color(.965f, .95f, .92f, 1f);
                    fill.raycastTarget = false;
                    inventoryContent = Rect("Backpack Figma content", page, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    inventoryContent.offsetMin = new Vector2(0, 80);
                    inventoryContent.offsetMax = new Vector2(0, -290);
                    var foreground = inventoryContent.gameObject.AddComponent<RawImage>();
                    foreground.texture = LoadPageTexture(figmaResource);
                    foreground.color = Color.white;
                    foreground.raycastTarget = false;
                }
                else
                {
                // The settings export intentionally has transparent areas between
                // its cards. Use its Figma background beneath it so the AR camera
                // never leaks through those areas.
                var settingsBackground = kind == "settings"
                    ? Resources.Load<Texture2D>("背景界面/iPhone 17 - 253") : null;
                bool needsForegroundLayer = settingsBackground || kind == "npc-log";
                if (settingsBackground)
                {
                    var background = page.gameObject.AddComponent<RawImage>();
                    background.texture = settingsBackground;
                    background.color = Color.white;
                    background.raycastTarget = false;
                }
                else if (kind == "npc-log")
                {
                    var background = page.gameObject.AddComponent<Image>();
                    background.color = new Color(.08f, .10f, .18f, 1f);
                    background.raycastTarget = false;
                }
                else
                {
                    var background = page.gameObject.AddComponent<RawImage>();
                    background.texture = LoadPageTexture(figmaResource);
                    background.color = Color.white;
                    background.raycastTarget = false;
                }
                if (needsForegroundLayer)
                {
                    var foreground = Rect(kind + " foreground", page, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    foreground.offsetMin = foreground.offsetMax = Vector2.zero;
                    var foregroundImage = foreground.gameObject.AddComponent<RawImage>();
                    foregroundImage.texture = LoadPageTexture(figmaResource);
                    foregroundImage.color = Color.white;
                    foregroundImage.raycastTarget = false;
                }
                }
                BuildFigmaNavigation(kind);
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
            else if (kind == "settings") BuildSettings();
            // These pages are complete Figma exports.  They must not fall
            // through to BuildProgress(), which otherwise overlays progress
            // rings/cards and achievement UI on top of their artwork.
            else if (kind == "album" || kind == "others-creations") { }
            else BuildProgress();
        }

        private void Close()
        {
            if (page) { page.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(page.gameObject); }
            page = null;
            inventoryContent = null;
            ReleaseInventoryPreviews();
            inventoryRevision = null;
            if (bridge && bridge.Game) bridge.Game.UIOverlayOpen = false;
        }

        // Used by the persistent Home control in the gameplay navigation bar.
        // It returns to the AR/game view without restarting the onboarding scene.
        public void ReturnToGameView() => Close();

        private void BuildFigmaNavigation(string activePage)
        {
            if (activePage == "settings")
            {
                BuildSettingsHeader();
                return;
            }
            if (activePage == "npc-log")
            {
                BuildNpcLogBackButton();
                return;
            }
            if (activePage == "inventory")
            {
                BuildInventoryCloseButton();
                return;
            }
            if (activePage == "album")
            {
                BuildDetailBackButton(() => Open("profile"));
                return;
            }
            if (activePage == "others-creations")
            {
                BuildDetailBackButton(() => Open("community"));
                return;
            }
            // This header stays identical as the user switches among the three
            // Figma pages; only its underline and the page content change.
            // The exported artwork has no reusable header behind the controls.
            // Keep this panel separate from the page artwork so every tab has the
            // same readable navigation area, including beneath the device notch.
            var header = Rect("Navigation background", page, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 290));
            header.pivot = new Vector2(.5f, 1f);
            var headerImage = header.gameObject.AddComponent<Image>();
            headerImage.color = Color.white;
            headerImage.raycastTarget = false;

            // Keep every control inside the header.  CityModeUI uses this same
            // centre line for its Home/Build/Loot controls, preventing a visual
            // jump when the player changes between gameplay and these pages.
            // Match the compact arrow in the Citizen Log header.  The old 76 px
            // artwork was visibly larger than the detail-page back affordance.
            var back = Rect("Back", header, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(105, -35), new Vector2(120, 110));
            var backImage = back.gameObject.AddComponent<Image>();
            backImage.color = Color.clear;
            var backButton = back.gameObject.AddComponent<Button>();
            backButton.targetGraphic = backImage;
            backButton.onClick.AddListener(Close);
            var backIcon = Rect("Back icon", back, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(56, 56));
            var backIconImage = backIcon.gameObject.AddComponent<RawImage>();
            backIconImage.texture = Resources.Load<Texture2D>("社区界面/Vector 45");
            backIconImage.color = Color.white;
            backIconImage.raycastTarget = false;

            CommunityIconButton("world_icon", header, new Vector2(-180, -35), () => Open("community"));
            CommunityIconButton("achievement", header, new Vector2(0, -35), () => Open("progress"));
            CommunityIconButton("profile_icon", header, new Vector2(180, -35), () => Open("profile"));
            float selectedX = activePage == "community" ? -180 : activePage == "progress" ? 0 : 180;
            var underline = Rect("Selected navigation", header, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(selectedX, -113), new Vector2(92, 9));
            var underlineImage = underline.gameObject.AddComponent<Image>();
            underlineImage.color = Ink;
            underlineImage.raycastTarget = false;
        }

        private void BuildSettingsHeader()
        {
            // Settings is a detail page, not one of the three top-level tabs.
            // Keep the Figma "back + SETTINGS" header and return to the profile
            // that opened it.
            var header = Rect("Settings navigation", page, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 290));
            header.pivot = new Vector2(.5f, 1f);
            var headerImage = header.gameObject.AddComponent<Image>();
            headerImage.color = Color.white;
            headerImage.raycastTarget = false;

            // Keep this detail-page arrow identical to Citizen Log and the
            // top-level pages: same touch target, icon scale and left inset.
            var back = Rect("Back to profile", header, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(105, -35), new Vector2(120, 110));
            var backImage = back.gameObject.AddComponent<Image>();
            backImage.color = Color.clear;
            var backButton = back.gameObject.AddComponent<Button>();
            backButton.targetGraphic = backImage;
            backButton.onClick.AddListener(() => Open("profile"));
            var backIcon = Rect("Back icon", back, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(56, 56));
            var backIconImage = backIcon.gameObject.AddComponent<RawImage>();
            backIconImage.texture = Resources.Load<Texture2D>("社区界面/Vector 45");
            backIconImage.color = Color.white;
            backIconImage.raycastTarget = false;

            var title = Label("SETTINGS", new Vector2(.5f, .5f), new Vector2(0, -35), new Vector2(500, 100), 56, Ink, header);
            title.fontStyle = FontStyle.Bold;
        }

        private void BuildNpcLogBackButton()
        {
            // The Figma export already contains the CITIZEN LOG header and its
            // arrow. Add only the invisible hit target so the artwork is not
            // replaced by the top-level navigation bar.
            var back = Rect("Back to profile", page, new Vector2(0, 1), new Vector2(0, 1), new Vector2(85, -185), new Vector2(140, 130));
            var image = back.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            var button = back.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => Open("profile"));
        }

        private void BuildInventoryCloseButton()
        {
            // Group 611 already draws the red X. This is its hit target only;
            // closing returns to the normal AR/game view via the existing Close().
            var parent = inventoryContent ? inventoryContent : page;
            var close = Rect("Close backpack", parent, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-110, -100), new Vector2(175, 175));
            var image = close.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            var button = close.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(Close);
        }

        private void CommunityIconButton(string asset, Transform parent, Vector2 position, UnityEngine.Events.UnityAction action)
        {
            CityInterfaceArt.Button(asset, parent, new Vector2(.5f, .5f), position, new Vector2(92, 92), action);
        }

        private static string FigmaResource(string kind)
        {
            if (kind == "community") return "社区界面/iPhone 17 - 250";
            if (kind == "progress") return "收集进度界面/iPhone 17 - 250";
            if (kind == "profile") return "个人主页界面/iPhone 17 - 250";
            if (kind == "settings") return "设置页面/iPhone 17 - 246";
            if (kind == "npc-log") return "NPC Log 界面/iPhone 17 - 251";
            if (kind == "inventory") return "背包界面/Group 611";
            if (kind == "album") return "Album界面/iPhone 17 - 249";
            if (kind == "others-creations") return "其他人的创造/iPhone 17 - 245";
            return null;
        }

        private void BuildProfile()
        {
            if (Resources.Load<Texture2D>(FigmaResource("profile")))
            {
                BuildFigmaProfileEditor();
                return;
            }
            BuildProfileEditor();
        }

        private void BuildFigmaProfileEditor()
        {
            // Keep profile editing on the Figma profile page.  This deliberately
            // avoids the previous invisible pencil/Settings hotspots that opened
            // the old dark profile page.
            player = FigmaNameField();
            player.onEndEdit.AddListener(_ => SaveProfileValues());
            FigmaProfileMenuArrow("Citizen Log", new Vector2(365, -1420), () => Open("npc-log"));
            FigmaProfileMenuArrow("My Cities", new Vector2(365, -1625));
            FigmaProfileMenuArrow("Album", new Vector2(365, -1850), () => Open("album"));
            FigmaProfileMenuArrow("Settings", new Vector2(365, -2070), () => Open("settings"));
        }

        private void BuildProfileEditor()
        {
            Label("Profile", new Vector2(.5f, 1), new Vector2(0, -175), new Vector2(800, 80), 58, Color.white);
            NewArt("profile_icon", new Vector2(.5f, 1), new Vector2(0, -365), new Vector2(240, 240));
            NewArt("world_icon", new Vector2(.5f, 1), new Vector2(-390, -775), new Vector2(68, 68));
            Label("PLAYER NAME", new Vector2(.5f, 1), new Vector2(0, -545), new Vector2(750, 48), 27, Color.white);
            player = Field(new Vector2(0, -610), PlayerPrefs.GetString(CityOnboarding.PlayerNameKey, ""));
            Button("Save", "SAVE PROFILE", new Vector2(.5f, 1), new Vector2(0, -735), new Vector2(370, 72), Pink, () => {
                SaveProfileValues(); Close();
            });
            Art("album", new Vector2(.5f, 1), new Vector2(0, -1045), new Vector2(220, 54));
            Label("No photos yet", new Vector2(.5f, 1), new Vector2(0, -1160), new Vector2(750, 80), 36, Color.white);
            Label("Photo album coming soon", new Vector2(.5f, 1), new Vector2(0, -1230), new Vector2(750, 60), 27, new Color(.75f, .82f, .84f));
            Art("pink_character", new Vector2(.2f, 0), new Vector2(0, 180), new Vector2(100, 140));
            Art("white_character", new Vector2(.8f, 0), new Vector2(0, 180), new Vector2(100, 110));
        }

        private void SaveProfileValues()
        {
            if (player != null && !string.IsNullOrWhiteSpace(player.text))
                PlayerPrefs.SetString(CityOnboarding.PlayerNameKey, player.text.Trim());
            PlayerPrefs.Save();
        }

        private void BuildCommunity()
        {
            // When the Figma export is present, it is the complete page artwork.
            if (Resources.Load<Texture2D>("社区界面/iPhone 17 - 250"))
            {
                // Reuse the turquoise circular arrow used by the Updates row.
                // Same right-edge alignment as the Updates arrow baked into the
                // community export.
                FigmaProfileMenuArrow("Others' Creations", new Vector2(395, -1455), () => Open("others-creations"));
                return;
            }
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
                int figmaResidents = currentModel != null && currentModel.Population != null ? currentModel.Population.Count : 0;
                int figmaPlaced = currentModel != null ? currentModel.PlacedBuildingCount : 0;
                FigmaProgressRing(completion);

                // The reference layout uses cards, rather than a vertical list of
                // labels.  Keep each card driven by the live game values.
                FigmaProgressCard("Structure type", new Vector2(0, -1510),
                    "STRUCTURE TYPE : " + ownedDefinitions.Count + "/" + totalTypes, completion, Teal);
                float residentProgress = figmaResidents <= 0 ? 0 : Mathf.Clamp01(figmaResidents / 8f);
                FigmaProgressCard("Residents", new Vector2(0, -1740),
                    "RESIDENTS : " + figmaResidents, residentProgress, Teal);
                float placedProgress = figmaPlaced <= 0 ? 0 : Mathf.Clamp01(figmaPlaced / 8f);
                FigmaProgressCard("Buildings placed", new Vector2(0, -1970),
                    "BUILDINGS PLACED : " + figmaPlaced, placedProgress, Pink);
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
            if (Resources.Load<Texture2D>(FigmaResource("npc-log"))) return;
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

        private void BuildSettings()
        {
            if (Resources.Load<Texture2D>(FigmaResource("settings"))) return;
            // The page normally arrives as a Figma Converter export at the resource
            // path above. Keep a usable, explicit fallback if that export has not
            // been generated into Resources yet.
            Label("SETTINGS", new Vector2(.5f, 1), new Vector2(0, -175), new Vector2(900, 80), 52, Color.white);
            Label("The iPhone 17-246 settings design has not been exported to Resources.",
                new Vector2(.5f, 1), new Vector2(0, -340), new Vector2(900, 120), 30,
                new Color(.78f, .86f, .88f));
        }

        private void BuildDetailBackButton(UnityEngine.Events.UnityAction action)
        {
            // These full-page exports already draw their own header/back glyph.
            // Only add the interaction target, leaving the artwork untouched.
            var back = Rect("Detail back", page, new Vector2(0, 1), new Vector2(0, 1), new Vector2(105, -185), new Vector2(140, 130));
            var image = back.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            var button = back.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
        }

        private static readonly Regex EmbeddedPng = new Regex("data:image/png;base64,([^\"]+)", RegexOptions.Compiled);
        private static readonly Dictionary<string, Texture2D> DecodedPageTextures = new Dictionary<string, Texture2D>();
        private static Texture2D LoadPageTexture(string resourcePath)
        {
            var texture = Resources.Load<Texture2D>(resourcePath);
            if (texture) return texture;
            if (DecodedPageTextures.TryGetValue(resourcePath, out texture)) return texture;
            var svg = Resources.Load<TextAsset>(resourcePath);
            if (!svg) return null;
            var match = EmbeddedPng.Match(svg.text);
            if (!match.Success) return null;
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(Convert.FromBase64String(match.Groups[1].Value))) return null;
            DecodedPageTextures[resourcePath] = texture;
            return texture;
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
        private InputField FigmaNameField()
        {
            // Align the editable name with the pencil baked into the Figma page.
            var rect = Rect("Player name", page, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -990), new Vector2(420, 88));
            var background = rect.gameObject.AddComponent<RawImage>();
            background.texture = Resources.Load<Texture2D>("个人主页界面/Rectangle 2138");
            background.color = Color.white;
            var input = rect.gameObject.AddComponent<InputField>(); input.targetGraphic = background; input.characterLimit = 32;
            var text = Label("", new Vector2(.5f, .5f), Vector2.zero, new Vector2(370, 70), 44, Ink, rect);
            text.fontStyle = FontStyle.Bold; text.alignment = TextAnchor.MiddleCenter; text.supportRichText = false;
            input.textComponent = text;
            input.text = PlayerPrefs.GetString(CityOnboarding.PlayerNameKey, "USER 1");
            return input;
        }
        private void FigmaProfileMenuArrow(string rowName, Vector2 position, UnityEngine.Events.UnityAction action = null)
        {
            var rect = Rect(rowName + " navigation", page, new Vector2(.5f, 1), new Vector2(.5f, 1), position, new Vector2(76, 76));
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("个人主页界面/Group 454");
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            if (action != null) button.onClick.AddListener(action);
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
        private void FigmaProgressRing(float progress)
        {
            var ring = Rect("Overall progress ring", page, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -720), new Vector2(540, 540));
            var image = ring.gameObject.AddComponent<RawImage>();
            image.texture = ProgressRingTexture(progress);
            image.raycastTarget = false;
            Label(Mathf.RoundToInt(progress * 100) + "%", new Vector2(.5f, .5f), Vector2.zero, new Vector2(390, 170), 128, Teal, ring);
        }

        private void FigmaProgressCard(string name, Vector2 position, string caption, float progress, Color accent)
        {
            var card = Rect(name, page, new Vector2(.5f, 1), new Vector2(.5f, 1), position, new Vector2(820, 150));
            var baseImage = card.gameObject.AddComponent<RawImage>();
            baseImage.texture = RoundedRectTexture(Color.white);
            baseImage.raycastTarget = false;
            var fill = Rect("Fill", card, Vector2.zero, new Vector2(Mathf.Clamp01(progress), 1), Vector2.zero, Vector2.zero);
            fill.offsetMin = new Vector2(8, 8); fill.offsetMax = new Vector2(-8, -8);
            var fillImage = fill.gameObject.AddComponent<RawImage>();
            fillImage.texture = RoundedRectTexture(accent);
            fillImage.raycastTarget = false;
            var text = Label(caption, new Vector2(.5f, .5f), new Vector2(-18, 0), new Vector2(660, 92), 34, Ink, card);
            text.alignment = TextAnchor.MiddleLeft; text.fontStyle = FontStyle.Bold;
            var arrow = Label(">", new Vector2(1, .5f), new Vector2(-62, 0), new Vector2(70, 90), 76, Ink, card);
            arrow.fontStyle = FontStyle.Bold;
        }

        private static Texture2D RoundedRectTexture(Color color)
        {
            const int size = 128;
            const float radius = 32f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(radius - x, x - (size - radius - 1));
                    float dy = Mathf.Max(radius - y, y - (size - radius - 1));
                    bool corner = dx > 0 && dy > 0;
                    pixels[y * size + x] = !corner || dx * dx + dy * dy <= radius * radius ? color : Color.clear;
                }
            texture.SetPixels(pixels); texture.Apply(false, true); return texture;
        }

        private static Texture2D ProgressRingTexture(float progress)
        {
            const int size = 256;
            const float outerRadius = 116f;
            const float innerRadius = 78f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - size / 2f, dy = y - size / 2f, distance = Mathf.Sqrt(dx * dx + dy * dy);
                    if (distance < innerRadius || distance > outerRadius) { pixels[y * size + x] = Color.clear; continue; }
                    // 0° is the top of the dial, then increases clockwise.
                    float angle = Mathf.Repeat(90f - Mathf.Atan2(dy, dx) * Mathf.Rad2Deg, 360f);
                    pixels[y * size + x] = angle <= progress * 360f ? Teal : new Color(1f, 1f, 1f, .9f);
                }
            texture.SetPixels(pixels); texture.Apply(false, true); return texture;
        }
        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 pos, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform; rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max; rect.anchoredPosition = pos; rect.sizeDelta = size; return rect;
        }
        private void OnDisable() { if (bridge && bridge.Game && page) bridge.Game.UIOverlayOpen = false; }
    }
}
