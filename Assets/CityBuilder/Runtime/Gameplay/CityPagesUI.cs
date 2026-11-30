using System.Collections.Generic;
using UnityEngine;
using System.Collections;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CityBuilder
{
    // Account settings and city snapshots are online; local saves also support interrupted connectivity.
    public sealed partial class CityPagesUI : MonoBehaviour
    {
        private EasyARCityBridge bridge;
        private RectTransform safe, page;
        private InputField player, world;
        private Text accountStatus;
        private bool accountBusy;
        public bool AccountBusy => accountBusy;
        public bool IsOpen => page;
        private string pageKind;
        private static readonly Color Ink = new Color(.08f, .12f, .19f);
        private static readonly Color Pink = new Color(.99f, .22f, .37f);
        private static readonly Color Teal = new Color(.28f, .78f, .73f);

        public void Bind(EasyARCityBridge owner, RectTransform parent) { bridge = owner; safe = parent; }

        public void Open(string kind)
        {
            if (accountBusy) return;
            if (!bridge || !bridge.Game || !safe) return;
            ReleaseInventoryPreviews();
            discardDialog = null;
            if (page) { page.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(page.gameObject); }
            pageKind = kind;
            bridge.Interaction?.CancelAll();
            bridge.Game.UIOverlayOpen = true;
            page = Rect("Page " + kind, safe, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            page.offsetMin = page.offsetMax = Vector2.zero;
            page.SetAsLastSibling();
            page.gameObject.AddComponent<Image>().color = new Color(.09f, .12f, .18f, 1f);
            Button("Back", "<  BACK", new Vector2(0, 1), new Vector2(130, -80), new Vector2(200, 64), Teal, Close);
            if (kind == "profile") BuildProfile();
            else if (kind == "inventory") BuildInventory();
            else if (kind == "community") BuildCommunity();
            else if (kind == "npc-log") BuildNpcLog();
            else BuildProgress();
        }

        private void Close()
        {
            if (accountBusy) return;
            if (page) { page.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(page.gameObject); }
            page = null;
            ReleaseInventoryPreviews();
            inventoryRevision = null;
            if (bridge && bridge.Game) bridge.Game.UIOverlayOpen = false;
        }

        private void BuildProfile()
        {
            Label("Profile", new Vector2(.5f, 1), new Vector2(0, -175), new Vector2(800, 80), 58, Color.white);
            NewArt("profile_icon", new Vector2(.5f, 1), new Vector2(0, -365), new Vector2(240, 240));
            NewArt("world_icon", new Vector2(.5f, 1), new Vector2(-390, -775), new Vector2(68, 68));
            Label("PLAYER NAME", new Vector2(.5f, 1), new Vector2(0, -545), new Vector2(750, 48), 27, Color.white);
            player = Field(new Vector2(0, -610), PlayerPrefs.GetString(CityOnboarding.PlayerNameKey, ""));
            Label("WORLD NAME", new Vector2(.5f, 1), new Vector2(0, -710), new Vector2(750, 48), 27, Color.white);
            world = Field(new Vector2(0, -775), PlayerPrefs.GetString(CityOnboarding.WorldNameKey, ""));
            world.characterLimit = 40;
            Button("Save", "SAVE PROFILE", new Vector2(.5f, 1), new Vector2(0, -875), new Vector2(370, 72), Pink,
                () => { if (!accountBusy) StartCoroutine(SaveOnlineProfile()); });
            Button("Cities", "MY CITIES / SWITCH CITY", new Vector2(.5f, 1), new Vector2(0, -985), new Vector2(650, 72), Teal,
                () => { if (!accountBusy) StartCoroutine(ReturnToCities(false)); });
            Button("Sign out", "SIGN OUT", new Vector2(.5f, 1), new Vector2(0, -1085), new Vector2(370, 72), Pink,
                () => { if (!accountBusy) StartCoroutine(ReturnToCities(true)); });
            accountStatus = Label("", new Vector2(.5f, 1), new Vector2(0, -1200), new Vector2(900, 130), 28, Color.white);
            Button("Sync", "SYNC CITY NOW", new Vector2(.5f, 1), new Vector2(0, -1315), new Vector2(460, 65), Teal,
                () => { if (!accountBusy) StartCoroutine(SyncCityNow()); });
            accountStatus.text = CityCloudSaveService.Instance.Status;
            Art("album", new Vector2(.5f, 1), new Vector2(0, -1405), new Vector2(220, 54));
            Label("No photos yet", new Vector2(.5f, 1), new Vector2(0, -1510), new Vector2(750, 80), 36, Color.white);
            Label("Photo album coming soon", new Vector2(.5f, 1), new Vector2(0, -1580), new Vector2(750, 60), 27, new Color(.75f, .82f, .84f));
            Art("pink_character", new Vector2(.2f, 0), new Vector2(0, 180), new Vector2(100, 140));
            Art("white_character", new Vector2(.8f, 0), new Vector2(0, 180), new Vector2(100, 110));
        }

        private void SetAccountBusy(bool value)
        {
            accountBusy = value;
            if (page) foreach (var control in page.GetComponentsInChildren<Selectable>()) control.interactable = !value;
        }

        private IEnumerator SaveOnlineProfile()
        {
            var backend = CityBackendClient.Instance;
            if (!backend.HasSession || backend.SelectedCity == null)
            { accountStatus.text = "Use MY CITIES to sign in and select a city first."; yield break; }
            string playerName = player.text.Trim(), cityName = world.text.Trim();
            if (playerName.Length < 1 || playerName.Length > 32 || cityName.Length < 1 || cityName.Length > 40)
            { accountStatus.text = "Player name: 1-32 characters. City name: 1-40 characters."; yield break; }
            SetAccountBusy(true);
            accountStatus.text = "Saving...";
            while (CityCloudSaveService.Instance.IsSyncing) yield return null;
            backend.UserOperationActive = true;
            yield return backend.SavePlayerName(playerName);
            if (backend.Error == null)
            {
                yield return backend.RenameSelectedCity(cityName);
                accountStatus.text = backend.Error == null ? "Profile and city name saved." : "Player name saved; city name not saved: " + backend.Error;
            }
            else accountStatus.text = backend.Error;
            backend.UserOperationActive = false;
            SetAccountBusy(false);
        }

        private IEnumerator SyncCityNow()
        {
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
            SetAccountBusy(true);
            bridge.Interaction?.CancelAll();
            bridge.Game.SaveNow();
            yield return CityCloudSaveService.Instance.Suspend();
            if (signOut)
            {
                CityBackendClient.Instance.UserOperationActive = true;
                yield return CityBackendClient.Instance.SignOut();
                CityBackendClient.Instance.UserOperationActive = false;
            }
            // Keep the old save scope until the outgoing scene has completed its final saves.
            yield return SceneManager.LoadSceneAsync("City_Onboarding");
        }

        private void BuildCommunity()
        {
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
                () => { Close(); bridge.Community.Open(); });
        }

        private void BuildProgress()
        {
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
        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 pos, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform; rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max; rect.anchoredPosition = pos; rect.sizeDelta = size; return rect;
        }
        private void OnDisable() { if (bridge && bridge.Game && page) bridge.Game.UIOverlayOpen = false; }
    }
}
