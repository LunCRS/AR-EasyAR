using System.Collections.Generic;
using UnityEngine;
using System.Collections;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System;

namespace CityBuilder
{
    // Account settings and city snapshots are online; local saves also support interrupted connectivity.
    public sealed partial class CityPagesUI : MonoBehaviour
    {
        private EasyARCityBridge bridge;
        private RectTransform safe, fullScreenParent, page;
        // CityPagesInventory uses this optional container when the Figma
        // backpack artwork provides a dedicated content area.
        private RectTransform inventoryContent;
        private InputField player, world;
        private Text accountStatus;
        private bool accountBusy;
        // Set only while Community Place is asking the existing backpack page to
        // pick a building.  Keeping this here lets that page remain the single
        // source of truth for inventory previews and discard behaviour.
        private Action<BuildingRecord> inventorySelection;
        private Action inventorySelectionCancelled;
        public bool AccountBusy => accountBusy;
        public bool IsOpen => page;
        // Shared with CityPagesInventory.cs (this class is split across partial files).
        private string pageKind;
        private static readonly Color Ink = new Color(.08f, .12f, .19f);
        private static readonly Color Pink = new Color(.99f, .22f, .37f);
        private static readonly Color Teal = new Color(.28f, .78f, .73f);
        private static readonly Dictionary<Color, Texture2D> RoundedTextures = new Dictionary<Color, Texture2D>();
        private static readonly Dictionary<Color, Sprite> RoundedSprites = new Dictionary<Color, Sprite>();

        public void Bind(EasyARCityBridge owner, RectTransform parent, RectTransform fullScreen = null)
        {
            bridge = owner;
            safe = parent;
            fullScreenParent = fullScreen ? fullScreen : parent;
        }

        public void Open(string kind)
        {
            if (accountBusy) return;
            if (!bridge || !bridge.Game || !safe) return;
            ReleaseInventoryPreviews();
            discardDialog = null;
            inventoryContent = null;
            if (page) { page.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(page.gameObject); }
            player = world = null;
            accountStatus = null;
            pageKind = kind;
            bridge.Interaction?.CancelAll();
            bridge.Game.UIOverlayOpen = true;
            string figmaResource = FigmaResource(kind);
            bool figmaPage = !string.IsNullOrEmpty(figmaResource) && Resources.Load<Texture2D>(figmaResource);
            // The backpack stays below the persistent gameplay header; other
            // Figma pages are full-screen detail pages.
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
                    var fill = page.gameObject.AddComponent<Image>();
                    fill.color = new Color(.965f, .95f, .92f, 1f);
                    fill.raycastTarget = false;
                    inventoryContent = Rect("Backpack Figma content", page, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    inventoryContent.offsetMin = new Vector2(0, 80);
                    inventoryContent.offsetMax = new Vector2(0, -290);
                    var artwork = inventoryContent.gameObject.AddComponent<RawImage>();
                    artwork.texture = Resources.Load<Texture2D>(figmaResource);
                    artwork.color = Color.white;
                    artwork.raycastTarget = false;
                }
                else
                {
                    // The settings PNG has transparent regions. Put the supplied
                    // page background behind it so the AR camera never leaks through.
                    if (kind == "settings")
                    {
                        var baseLayer = page.gameObject.AddComponent<RawImage>();
                        baseLayer.texture = Resources.Load<Texture2D>("背景界面/iPhone 17 - 253");
                        baseLayer.color = Color.white;
                        baseLayer.raycastTarget = false;
                        var foreground = Rect("Settings artwork", page, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                        foreground.offsetMin = foreground.offsetMax = Vector2.zero;
                        var artwork = foreground.gameObject.AddComponent<RawImage>();
                        artwork.texture = Resources.Load<Texture2D>(figmaResource);
                        artwork.color = Color.white;
                        artwork.raycastTarget = false;
                    }
                    else
                    {
                        var background = page.gameObject.AddComponent<RawImage>();
                        background.texture = Resources.Load<Texture2D>(figmaResource);
                        background.color = Color.white;
                        background.raycastTarget = false;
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
            else if (kind == "album" || kind == "others-creations") { }
            else BuildProgress();
        }

        public void OpenInventoryForCommunity(Action<BuildingRecord> selected, Action cancelled)
        {
            inventorySelection = selected;
            inventorySelectionCancelled = cancelled;
            Open("inventory");
        }

        private void SelectInventoryForCommunity(BuildingRecord record)
        {
            var selected = inventorySelection;
            inventorySelection = null;
            inventorySelectionCancelled = null;
            Close();
            selected?.Invoke(record);
        }

        private void Close()
        {
            if (accountBusy) return;
            if (page) { page.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(page.gameObject); }
            page = null;
            inventoryContent = null;
            ReleaseInventoryPreviews();
            inventoryRevision = null;
            if (bridge && bridge.Game) bridge.Game.UIOverlayOpen = false;
            var cancelled = inventorySelectionCancelled;
            inventorySelection = null;
            inventorySelectionCancelled = null;
            cancelled?.Invoke();
        }

        // Used by the persistent Home control in the gameplay navigation bar.
        // It returns to the AR/game view without restarting the onboarding scene.
        public void ReturnToGameView() => Close();

        private void BuildFigmaNavigation(string activePage)
        {
            if (activePage == "inventory") { BuildInventoryCloseButton(); return; }
            if (activePage == "npc-log") { BuildDetailBackButton(() => Open("profile")); return; }
            if (activePage == "settings")
            {
                BuildDetailBackButton(() => Open("profile"));
                BuildSettingsLogoutButton();
                return;
            }
            if (activePage == "album") { BuildDetailBackButton(() => Open("profile")); return; }
            if (activePage == "others-creations") { BuildDetailBackButton(() => Open("community")); return; }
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
            var back = Rect("Back", header, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(115, -35), new Vector2(140, 130));
            var backImage = back.gameObject.AddComponent<Image>();
            backImage.color = Color.clear;
            var backButton = back.gameObject.AddComponent<Button>();
            backButton.targetGraphic = backImage;
            backButton.onClick.AddListener(Close);
            var backIcon = Rect("Back icon", back, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(76, 76));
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

        private void CommunityIconButton(string asset, Transform parent, Vector2 position, UnityEngine.Events.UnityAction action)
        {
            CityInterfaceArt.Button(asset, parent, new Vector2(.5f, .5f), position, new Vector2(92, 92), action);
        }

        private static string FigmaResource(string kind)
        {
            if (kind == "community") return "社区界面/iPhone 17 - 250";
            if (kind == "progress") return "收集进度界面/iPhone 17 - 250";
            // Use the updated profile composition: unlike the previous export,
            // it does not include the green pencil/edit affordance in the art.
            if (kind == "profile") return "个人主页界面/iPhone 17 - 261";
            if (kind == "settings") return "设置页面/iPhone 17 - 246";
            if (kind == "npc-log") return "NPC Log 界面/iPhone 17 - 251";
            if (kind == "inventory") return "背包界面/Group 611";
            if (kind == "album") return "Album界面/iPhone 17 - 249";
            if (kind == "others-creations") return "其他人的创造/iPhone 17 - 245";
            if (kind == "profile-edit") return "背景界面/iPhone 17 - 253";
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
            player = FigmaNameField();
            accountStatus = Label("Edit your name, then tap SAVE", new Vector2(.5f, 1), new Vector2(0, -1285), new Vector2(900, 60), 26, Ink);
            // SAVE and the menu arrows are already painted into the Figma
            // composition.  These are click targets only, so they do not create
            // a second, misaligned button on top of that artwork.
            FigmaProfileHitArea("Save name", new Vector2(330, -990), new Vector2(180, 88),
                () => { if (!accountBusy) StartCoroutine(SaveOnlineProfile(false)); });
            FigmaProfileMenuArrow("Citizen Log", new Vector2(365, -1420), () => Open("npc-log"));
            FigmaProfileMenuArrow("My Cities", new Vector2(365, -1625), () => StartCoroutine(ReturnToCities(false)));
            FigmaProfileMenuArrow("Album", new Vector2(365, -1850), () => Open("album"));
            FigmaProfileMenuArrow("Settings", new Vector2(365, -2070), () => Open("settings"));
        }

        private void BuildProfileEditor()
        {
            Label("ACCOUNT & CITY", new Vector2(.5f, 1), new Vector2(0, -415), new Vector2(860, 90), 54, Ink);
            NewArt("profile_icon", new Vector2(.5f, 1), new Vector2(0, -590), new Vector2(150, 150));
            Label("PLAYER NAME", new Vector2(.5f, 1), new Vector2(0, -755), new Vector2(750, 48), 27, Ink);
            player = Field(new Vector2(0, -835), CityBackendClient.Instance.Profile?.display_name ?? PlayerPrefs.GetString(CityOnboarding.PlayerNameKey, ""));
            Label("WORLD NAME", new Vector2(.5f, 1), new Vector2(0, -960), new Vector2(750, 48), 27, Ink);
            world = Field(new Vector2(0, -1040), CityBackendClient.Instance.SelectedCity?.name ?? PlayerPrefs.GetString(CityOnboarding.WorldNameKey, ""));
            world.characterLimit = 40;
            RoundedButton("Save", "SAVE PROFILE", new Vector2(0, -1200), new Vector2(760, 100), Teal,
                () => { if (!accountBusy) StartCoroutine(SaveOnlineProfile()); });
            RoundedButton("Cities", "MY CITIES / SWITCH CITY", new Vector2(0, -1340), new Vector2(760, 100), Color.white,
                () => { if (!accountBusy) StartCoroutine(ReturnToCities(false)); });
            RoundedButton("Sync", "SYNC CITY NOW", new Vector2(0, -1480), new Vector2(760, 100), Color.white,
                () => { if (!accountBusy) StartCoroutine(SyncCityNow()); });
            RoundedButton("Sign out", "SIGN OUT", new Vector2(0, -1620), new Vector2(760, 100), Pink,
                () => { if (!accountBusy) StartCoroutine(ReturnToCities(true)); });
            accountStatus = Label("", new Vector2(.5f, 1), new Vector2(0, -1810), new Vector2(900, 180), 28, Ink);
            accountStatus.text = CityCloudSaveService.Instance.Status;
            Art("pink_character", new Vector2(.2f, 0), new Vector2(0, 180), new Vector2(100, 140));
            Art("white_character", new Vector2(.8f, 0), new Vector2(0, 180), new Vector2(100, 110));
        }

        private void SetAccountBusy(bool value)
        {
            accountBusy = value;
            if (page) foreach (var control in page.GetComponentsInChildren<Selectable>()) control.interactable = !value;
        }

        private IEnumerator SaveOnlineProfile(bool includeCity = true)
        {
            var backend = CityBackendClient.Instance;
            if (!backend.HasSession || backend.SelectedCity == null)
            { accountStatus.text = "Use MY CITIES to sign in and select a city first."; yield break; }
            string playerName = player.text.Trim(), cityName = includeCity && world ? world.text.Trim() : backend.SelectedCity.name;
            if (playerName.Length < 1 || playerName.Length > 32 || (includeCity && (cityName.Length < 1 || cityName.Length > 40)))
            { accountStatus.text = "Player name: 1-32 characters. City name: 1-40 characters."; yield break; }
            SetAccountBusy(true);
            accountStatus.text = "Saving...";
            while (CityCloudSaveService.Instance.IsSyncing || backend.UserOperationActive) yield return null;
            backend.UserOperationActive = true;
            try
            {
                yield return backend.SavePlayerName(playerName);
                if (backend.Error == null && includeCity)
                {
                    yield return backend.RenameSelectedCity(cityName);
                    accountStatus.text = backend.Error == null ? "Profile and city name saved." : "Player name saved; city name not saved: " + backend.Error;
                }
                else accountStatus.text = backend.Error ?? "Player name saved to your account.";
            }
            finally { backend.UserOperationActive = false; SetAccountBusy(false); }
        }

        private IEnumerator SyncCityNow()
        {
            if (accountBusy) yield break;
            SetAccountBusy(true);
            bridge.Game.SaveNow();
            accountStatus.text = "Syncing city...";
            yield return CityCloudSaveService.Instance.Flush();
            accountStatus.text = CityCloudSaveService.Instance.Status;
            if (CityCloudSaveService.Instance.Conflict) accountStatus.text += " Return to MY CITIES to choose a save.";
            SetAccountBusy(false);
        }

        private IEnumerator ReturnToCities(bool signOut)
        {
            if (accountBusy) yield break;
            SetAccountBusy(true);
            bridge.Interaction?.CancelAll();
            bridge.Game.SaveNow();
            yield return CityCloudSaveService.Instance.Suspend();
            while (CityBackendClient.Instance.UserOperationActive) yield return null;
            if (signOut)
            {
                CityBackendClient.Instance.UserOperationActive = true;
                yield return CityBackendClient.Instance.SignOut();
                CityBackendClient.Instance.UserOperationActive = false;
            }
            else
            {
                CityOnboarding.OpenCitiesOnNextLoad = true;
                CityOnboarding.ShowProfileBackOnNextLoad = true;
            }
            // Keep the old save scope until the outgoing scene has completed its final saves.
            yield return SceneManager.LoadSceneAsync("City_Onboarding");
        }

        private void BuildCommunity()
        {
            if (Resources.Load<Texture2D>(FigmaResource("community")))
            {
                // The supplied Community hero is a complete visual treatment,
                // including its own ENTER artwork.  Keep its action as a separate
                // transparent hit target so refreshing the art never changes the
                // existing community-place flow.
                var heroTexture = Resources.Load<Texture2D>("进入共建页面的第一步/Build places together · Hero");
                if (heroTexture)
                {
                    // This region is the exact 1562:1830 aspect ratio of the
                    // supplied hero.  Anchors keep it between the fixed header
                    // and the already-designed Others' Creations content on
                    // every supported phone aspect ratio.
                    var hero = Rect("Build places together hero", page,
                        new Vector2(.12f, .42f), new Vector2(.88f, .85f), Vector2.zero, Vector2.zero);
                    // BuildFigmaNavigation has already created the permanent
                    // header.  Keep this artwork beneath it so the existing
                    // back control and the three navigation icons remain intact.
                    hero.SetAsFirstSibling();
                    var heroMaskGraphic = RoundedImage(hero, Color.white);
                    heroMaskGraphic.raycastTarget = false;
                    var heroMask = hero.gameObject.AddComponent<Mask>();
                    heroMask.showMaskGraphic = false;
                    var heroArtworkRect = Rect("Build places together artwork", hero,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    var heroArtwork = heroArtworkRect.gameObject.AddComponent<RawImage>();
                    heroArtwork.texture = heroTexture;
                    heroArtwork.color = Color.white;
                    heroArtwork.raycastTarget = false;

                    // This is aligned to the button baked into the SVG (x=251,
                    // y=1428, w=1059, h=245 in a 1562 x 1830 canvas). Keeping
                    // it relative to Hero means it stays clickable after scaling.
                    var enterHitArea = Rect("Enter community place", hero,
                        new Vector2(.161f, .085f), new Vector2(.839f, .220f), Vector2.zero, Vector2.zero);
                    var enterGraphic = enterHitArea.gameObject.AddComponent<Image>();
                    enterGraphic.color = Color.clear;
                    var heroEnterButton = enterHitArea.gameObject.AddComponent<Button>();
                    heroEnterButton.targetGraphic = enterGraphic;
                    heroEnterButton.onClick.AddListener(OpenCommunityPlace);
                    heroEnterButton.interactable = CityBackendClient.Instance.HasSession && CityBackendClient.Instance.SelectedCity != null && bridge.Game.Model != null;

                    FigmaProfileMenuArrow("Others' Creations", new Vector2(395, -1455), () => Open("others-creations"));
                    return;
                }

                NewArt("world_icon", new Vector2(.5f, 1), new Vector2(0, -510), new Vector2(150, 150));
                Label("BUILD A PLACE TOGETHER", new Vector2(.5f, 1), new Vector2(0, -700), new Vector2(900, 90), 48, Ink);
                Label("Scan a place code, align your city and share a building.", new Vector2(.5f, 1), new Vector2(0, -840), new Vector2(850, 110), 30, Ink);
                var enter = RoundedButton("Places", "ENTER COMMUNITY PLACE", new Vector2(0, -1030), new Vector2(820, 120), Teal, OpenCommunityPlace);
                enter.interactable = CityBackendClient.Instance.HasSession && CityBackendClient.Instance.SelectedCity != null && bridge.Game.Model != null;
                if (!enter.interactable)
                    Label("Sign in and select a city in MY CITIES first.", new Vector2(.5f, 1), new Vector2(0, -1160), new Vector2(850, 70), 26, Ink);
                FigmaProfileMenuArrow("Others' Creations", new Vector2(395, -1455), () => Open("others-creations"));
                return;
            }
            Label("COMMUNITY", new Vector2(.5f, 1), new Vector2(0, -175), new Vector2(800, 80), 58, Color.white);
            NewArt("others_creations", new Vector2(.5f, 1), new Vector2(0, -320), new Vector2(780, 64));
            NewArt("community_creation", new Vector2(.5f, .52f), Vector2.zero, new Vector2(650, 730));
            Label("DESIGN PREVIEW", new Vector2(.5f, .52f), new Vector2(0, -405), new Vector2(800, 50), 26, CityInterfaceArt.Teal);
            NewArt("profile_icon", new Vector2(.5f, 1), new Vector2(-235, -545), new Vector2(170, 170));
            NewArt("achievement", new Vector2(.5f, 1), new Vector2(235, -545), new Vector2(150, 170));
            Button("Profile", "PROFILE", new Vector2(.5f, 1), new Vector2(-235, -680), new Vector2(330, 70), Pink,
                () => Open("profile"));
            Button("Achievements", "ACHIEVEMENTS", new Vector2(.5f, 1), new Vector2(235, -680), new Vector2(410, 70), Teal,
                () => Open("progress"));
            Button("Places", "ENTER COMMUNITY PLACE", new Vector2(.5f, 0), new Vector2(0, 190), new Vector2(800, 90), Teal,
                OpenCommunityPlace);
        }

        private void OpenCommunityPlace()
        {
            if (accountBusy || !CityBackendClient.Instance.HasSession || CityBackendClient.Instance.SelectedCity == null || bridge.Game.Model == null || !bridge.Community) return;
            Close(); bridge.Community.Open();
        }

        private void BuildAlbum()
        {
            Label("PHOTO ALBUM", new Vector2(.5f, 1), new Vector2(0, -460), new Vector2(900, 90), 54, Ink);
            Art("white_character", new Vector2(.5f, 1), new Vector2(0, -900), new Vector2(220, 300));
            Label("No photos yet", new Vector2(.5f, 1), new Vector2(0, -1200), new Vector2(850, 90), 42, Ink);
            Label("Photo capture is coming soon.", new Vector2(.5f, 1), new Vector2(0, -1320), new Vector2(850, 80), 30, Ink);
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
                FigmaProgressCard("收集进度界面/Group 454", new Vector2(0, -1510),
                    ownedDefinitions.Count + "/" + totalTypes);
                FigmaProgressCard("收集进度界面/Group 455", new Vector2(0, -1740), figmaResidents.ToString());
                FigmaProgressCard("收集进度界面/Group 456", new Vector2(0, -1970), figmaPlaced.ToString());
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
            Label("CITIZEN LOG", new Vector2(.5f, 1), new Vector2(0, -415), new Vector2(900, 80), 48, Ink);
            var cards = bridge.Game.Dialogue != null ? bridge.Game.Dialogue.Log.Cards : null;
            if (cards == null || cards.Count == 0)
            { Label("No observations yet", new Vector2(.5f, 1), new Vector2(0, -700), new Vector2(800, 80), 36, Ink); return; }
            float y = -600;
            int shown = 0;
            foreach (var card in cards)
            {
                if (shown++ >= 12) break;
                string title = card.category == "tile-move" ? "Player moved " + card.tileName : "Town life";
                Label(title + (string.IsNullOrEmpty(card.worldChange) ? "" : " · " + card.worldChange), new Vector2(.5f, 1), new Vector2(0, y), new Vector2(900, 48), 28, Ink);
                y -= 42;
                for (int i = 0; i < card.bubbles.Count && i < 6; i++)
                {
                    var bubble = card.bubbles[i];
                    Label(bubble.displayName + " · \"" + bubble.text + "\"", new Vector2(.5f, 1), new Vector2(0, y), new Vector2(930, 42), 23, Ink);
                    y -= 38;
                }
                y -= 18;
                if (y < -1700) break;
            }
        }

        private void BuildSettings()
        {
            if (Resources.Load<Texture2D>(FigmaResource("settings"))) return;
            Label("SETTINGS", new Vector2(.5f, 1), new Vector2(0, -175), new Vector2(900, 80), 52, Color.white);
        }

        private void BuildSettingsLogoutButton()
        {
            // The button is baked into the Figma export; this transparent target
            // supplies its live behavior and clears the cloud account session.
            var logout = Rect("Log out", page, new Vector2(.13f, .07f), new Vector2(.87f, .15f), Vector2.zero, Vector2.zero);
            var image = logout.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            var button = logout.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => { if (!accountBusy) StartCoroutine(ReturnToCities(true)); });
        }

        private void BuildInventoryCloseButton()
        {
            var parent = inventoryContent ? inventoryContent : page;
            var close = Rect("Close backpack", parent, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-110, -100), new Vector2(175, 175));
            var image = close.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            var button = close.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(Close);
        }

        private void BuildDetailBackButton(UnityEngine.Events.UnityAction action)
        {
            var back = Rect("Detail back", page, new Vector2(0, 1), new Vector2(0, 1), new Vector2(105, -185), new Vector2(140, 130));
            var image = back.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            var button = back.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
        }

        private InputField Field(Vector2 position, string value)
        {
            var rect = Rect("Input", page, new Vector2(.5f, 1), new Vector2(.5f, 1), position, new Vector2(690, 70));
            var bg = RoundedImage(rect, Color.white);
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
            input.text = CityBackendClient.Instance.Profile?.display_name ?? PlayerPrefs.GetString(CityOnboarding.PlayerNameKey, "");
            return input;
        }
        private void FigmaProfileMenuArrow(string rowName, Vector2 position, UnityEngine.Events.UnityAction action)
        {
            var row = Rect(rowName + " navigation", page, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, position.y), new Vector2(900, 130));
            var hitArea = row.gameObject.AddComponent<Image>(); hitArea.color = Color.clear;
            var button = row.gameObject.AddComponent<Button>(); button.targetGraphic = hitArea;
            button.onClick.AddListener(() => { if (!accountBusy) action(); });
        }

        private void FigmaProfileHitArea(string name, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var rect = Rect(name, page, new Vector2(.5f, 1), new Vector2(.5f, 1), position, size);
            var hitArea = rect.gameObject.AddComponent<Image>(); hitArea.color = Color.clear;
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = hitArea;
            button.onClick.AddListener(action);
        }

        private Button RoundedButton(string name, string caption, Vector2 position, Vector2 size, Color color, UnityEngine.Events.UnityAction action)
        {
            var rect = Rect(name, page, new Vector2(.5f, 1), new Vector2(.5f, 1), position, size);
            var image = RoundedImage(rect, color);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(action);
            var text = Label(caption, new Vector2(.5f, .5f), Vector2.zero, size - new Vector2(48, 16), 32, Ink, rect); text.fontStyle = FontStyle.Bold;
            return button;
        }

        private static Image RoundedImage(RectTransform rect, Color color)
        {
            if (!RoundedSprites.TryGetValue(color, out var sprite) || !sprite)
            {
                var texture = RoundedRectTexture(color);
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100, 0,
                    SpriteMeshType.FullRect, new Vector4(32, 32, 32, 32));
                sprite.hideFlags = HideFlags.DontSave; RoundedSprites[color] = sprite;
            }
            var image = rect.gameObject.AddComponent<Image>(); image.sprite = sprite; image.type = Image.Type.Sliced;
            return image;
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

        private void FigmaProgressCard(string artworkResource, Vector2 position, string value)
        {
            var card = Rect("Progress metric", page, new Vector2(.5f, 1), new Vector2(.5f, 1), position, new Vector2(820, 178));
            var artwork = card.gameObject.AddComponent<RawImage>();
            artwork.texture = Resources.Load<Texture2D>(artworkResource);
            artwork.color = Color.white;
            artwork.raycastTarget = false;
            var valueLabel = Label(value, new Vector2(.5f, .5f), new Vector2(208, 0), new Vector2(230, 96), 38, Ink, card);
            valueLabel.alignment = TextAnchor.MiddleLeft;
            valueLabel.fontStyle = FontStyle.Bold;
        }

        private static Texture2D RoundedRectTexture(Color color)
        {
            if (RoundedTextures.TryGetValue(color, out var cached) && cached) return cached;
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
            texture.SetPixels(pixels); texture.Apply(false, true); RoundedTextures[color] = texture; return texture;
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
