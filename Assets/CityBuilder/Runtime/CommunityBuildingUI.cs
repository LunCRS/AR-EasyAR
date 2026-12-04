using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    public sealed partial class CommunityPlaceController
    {
        private CommunityBuildingService buildings;
        private Transform publicViewsRoot;
        private bool publicMode, publicBusy, draftPositionLocked, draftValid;
        private CommunityBuildingData draft;
        private CommunityBuilding editing;
        private GameObject draftView;
        private InputField caption;
        private Button publishButton, lockButton;
        private float nextPublicRefresh;
        private int listPage, sourcePage, selectedColor;
        private string publicScreen = "browse";
        private string renderedBuildings;
        private string UserId => CityBackendClient.Instance.HasSession ? CityBackendClient.Instance.Session.user.id : null;
        private bool CanWrite => Ready && !publicBusy && buildings.State != null && buildings.Error == null && buildings.Pending == null;

        private void ShowPublicBrowse(string message = null)
        {
            publicScreen = "browse"; guideStep = 4;
            NewPanel();
            if (BuildGuideLayout()) return;
            NewPanel();
            heading.text = Place.name + " / " + Place.code;
            var state = buildings.State;
            instructions.text = state == null ? "Load the shared space after aligning." :
                "Shared buildings: " + state.buildings.Length + " · " + (state.place.collaboration_mode == "open" ? "OPEN" : "CLOSED TO VISITOR EDITS") +
                (CommunityBuildingRules.IsOwner(state.place, UserId) ? " · You manage this place" : "");
            notice.text = message ?? buildings.Status;
            Button("REFRESH", .04f, .245f, .48f, .32f, BeginPublicRefresh);
            Button("BUILDING LIST", .52f, .245f, .96f, .32f, () => { if (!publicBusy) ShowBuildingList(); });
            var add = Button("+ ADD MY BUILDING", .04f, .16f, .96f, .23f, () => { if (CanWrite) ShowBuildingSources(); });
            add.interactable = CanWrite && CommunityBuildingRules.CanAdd(state?.place, UserId);
            if (buildings.Pending != null)
                Button("CHECK / RETRY PENDING CHANGE", .04f, .085f, .96f, .15f, () => RunPublic(RetryAndRefresh()));
            else if (state != null && string.IsNullOrEmpty(state.place.owner_id) && state.place.claimable)
                Button("CLAIM DEMO PLACE MANAGEMENT", .04f, .085f, .96f, .15f, ShowClaimConfirmation);
            else if (CommunityBuildingRules.IsOwner(state?.place, UserId))
                Button(state.place.collaboration_mode == "open" ? "CLOSE VISITOR CONTRIBUTIONS" : "OPEN VISITOR CONTRIBUTIONS", .04f, .085f, .96f, .15f,
                    () => RunPublic(SubmitAndRefresh(new CommunityMutation { place_id = Place.id, action = "mode", expected_revision = state.place.revision,
                        collaboration_mode = state.place.collaboration_mode == "open" ? "private" : "open" })));
            Button("REALIGN", .04f, .015f, .32f, .075f, Realign);
            Button("PLACES", .36f, .015f, .64f, .075f, ShowPicker);
            Button("MY CITY", .68f, .015f, .96f, .075f, Close);
            SetPublicBusyControls();
        }

        private void ShowClaimConfirmation()
        {
            if (publicBusy || buildings.Pending != null || buildings.Error != null) return;
            publicScreen = "claim"; NewPanel(); heading.text = "MANAGE DEMO PLACE?";
            instructions.text = "You will manage this shared test location. Other players can browse; you decide whether they can contribute. First confirmed claim wins.";
            notice.text = "This does not transfer ownership of your private city or anyone else's buildings.";
            Button("CONFIRM CLAIM", .08f, .20f, .92f, .29f,
                () => RunPublic(SubmitAndRefresh(new CommunityMutation { place_id = Place.id, action = "claim", expected_revision = 0 })));
            Button("CANCEL", .08f, .08f, .92f, .16f, () => ShowPublicBrowse());
        }

        private void BeginPublicRefresh()
        {
            if (!publicBusy && publicMode && Place != null) RunPublic(RefreshPublic());
        }
        private IEnumerator RefreshPublic()
        {
            yield return buildings.Load(Place);
            if (buildings.State != null && buildings.Error == null) RebuildPublicViews();
        }
        private IEnumerator RetryAndRefresh()
        {
            yield return buildings.RetryPending();
            string outcome = buildings.Error ?? buildings.Status;
            yield return RefreshPublic();
            lastOutcome = outcome + (buildings.Error == null ? "" : " Refresh: " + buildings.Error);
            if (notice) notice.text = lastOutcome;
        }
        private IEnumerator SubmitAndRefresh(CommunityMutation operation)
        {
            if (!Ready || buildings.Pending != null) yield break;
            yield return buildings.Submit(operation);
            string outcome = buildings.Error ?? buildings.Status;
            // Keep a visible pending retry entry when the network result is unknown.
            if (buildings.Pending == null) yield return RefreshPublic();
            if (buildings.Pending == null && buildings.Error != null) outcome += " Refresh failed: " + buildings.Error;
            CancelPublicDraft();
            publicScreen = "browse";
            if (notice) notice.text = outcome;
            lastOutcome = outcome;
        }
        private string lastOutcome;

        private void RunPublic(IEnumerator routine)
        {
            if (!publicBusy && Active) StartCoroutine(RunPublicRoutine(routine));
        }
        private IEnumerator RunPublicRoutine(IEnumerator routine)
        {
            publicBusy = true; lastOutcome = null;
            if (draftView) draftView.SetActive(false);
            SetPublicBusyControls(); if (notice) notice.text = "Connecting...";
            try { yield return routine; }
            finally { publicBusy = false; nextPublicRefresh = Time.unscaledTime + 10; }
            if (!Active || Place == null) yield break;
            if (publicMode && draft != null && publicScreen == "draft")
            {
                foreach (var control in panel.GetComponentsInChildren<Selectable>()) control.interactable = true;
                UpdatePublicMode();
            }
            else if (publicMode) ShowPublicBrowse(lastOutcome ?? buildings.Error ?? buildings.Status);
            else if (notice) notice.text = "Network operation finished. Realign before using the community.";
        }
        private void SetPublicBusyControls()
        {
            if (panel && publicBusy) foreach (var control in panel.GetComponentsInChildren<Selectable>()) control.interactable = false;
        }

        private void ShowBuildingList()
        {
            if (publicBusy) return;
            publicScreen = "list"; NewPanel(); heading.text = "SHARED BUILDINGS";
            var rows = buildings.State?.buildings ?? Array.Empty<CommunityBuilding>();
            instructions.text = "Choose a building to inspect its author, edit your own work or remove a contribution you manage.";
            int pages = Mathf.Max(1, (rows.Length + 4) / 5); listPage = Mathf.Clamp(listPage, 0, pages - 1);
            for (int i = listPage * 5; i < Mathf.Min(rows.Length, (listPage + 1) * 5); i++)
            {
                var row = rows[i]; float y = .69f - i % 5 * .072f;
                string label = (row.author_id == UserId ? "[MINE] " : "") + DisplayName(row.building_data.prefab_key) + " · " + row.author_name;
                Button(label, .05f, y - .06f, .95f, y, () => ShowBuildingDetails(row));
            }
            notice.text = rows.Length == 0 ? "No contributions yet. Add the first building when the owner opens this place." : "Page " + (listPage + 1) + " / " + pages;
            if (listPage > 0) Button("PREVIOUS", .05f, .23f, .46f, .30f, () => { listPage--; ShowBuildingList(); });
            if (listPage + 1 < pages) Button("NEXT", .54f, .23f, .95f, .30f, () => { listPage++; ShowBuildingList(); });
            Button("BACK TO PLACE", .08f, .07f, .92f, .16f, () => ShowPublicBrowse());
        }

        private void ShowBuildingDetails(CommunityBuilding row)
        {
            publicScreen = "detail"; NewPanel(); heading.text = DisplayName(row.building_data.prefab_key);
            instructions.text = "Author: " + row.author_name + " · cell (" + row.cell_x + ", " + row.cell_z + ") · revision " + row.revision;
            notice.text = string.IsNullOrEmpty(row.caption) ? "No caption." : row.caption;
            if (CommunityBuildingRules.CanEdit(buildings.State?.place, row, UserId) && buildings.Pending == null)
                Button("EDIT / MOVE / RECOLOR", .06f, .23f, .94f, .31f, () => BeginDraft(row.building_data.Copy(), row));
            if (CommunityBuildingRules.CanDelete(buildings.State?.place, row, UserId) && buildings.Pending == null)
                Button("DELETE...", .06f, .145f, .94f, .215f, () => ShowDeleteConfirmation(row));
            Button("BACK TO LIST", .06f, .05f, .94f, .12f, ShowBuildingList);
        }

        private void ShowDeleteConfirmation(CommunityBuilding row)
        {
            publicScreen = "delete"; NewPanel(); heading.text = "DELETE CONTRIBUTION?";
            instructions.text = DisplayName(row.building_data.prefab_key) + " · " + row.author_name;
            notice.text = "This removes the shared copy only. Private buildings and backpacks remain unchanged.";
            Button("CONFIRM DELETE", .06f, .20f, .94f, .29f, () => RunPublic(SubmitAndRefresh(new CommunityMutation {
                place_id = Place.id, action = "delete", building_id = row.id, expected_revision = row.revision })));
            Button("CANCEL", .06f, .07f, .94f, .15f, () => ShowBuildingDetails(row));
        }

        private void ShowBuildingSources()
        {
            if (!CanWrite || !CommunityBuildingRules.CanAdd(buildings.State?.place, UserId)) return;
            publicScreen = "sources"; NewPanel(); heading.text = "COPY ONE OF MY BUILDINGS";
            instructions.text = "Choose from your backpack or private city. Sharing creates a copy; it does not consume the original.";
            var owned = new List<BuildingRecord>();
            if (bridge.Game.Model != null) foreach (var item in bridge.Game.Model.Records.Values)
                if (!item.IsBase && (item.Location == BuildingLocation.City || item.Location == BuildingLocation.Inventory || item.Location == BuildingLocation.Overflow)) owned.Add(item);
            owned.Sort((a, b) => a.Id.CompareTo(b.Id));
            int pages = Mathf.Max(1, (owned.Count + 4) / 5); sourcePage = Mathf.Clamp(sourcePage, 0, pages - 1);
            for (int i = sourcePage * 5; i < Mathf.Min(owned.Count, (sourcePage + 1) * 5); i++)
            {
                var item = owned[i]; float y = .69f - i % 5 * .072f;
                string key = item.StableDefinition;
                if (string.IsNullOrEmpty(key) && bridge.Game.Settings.BuildingCatalog && item.Definition < bridge.Game.Settings.BuildingCatalog.Entries.Length)
                    key = bridge.Game.Settings.BuildingCatalog.Entries[item.Definition].StableId;
                string stableKey = key;
                Button(item.Location + " · " + DisplayName(key) + " #" + item.Id, .05f, y - .06f, .95f, y, () => BeginDraft(new CommunityBuildingData {
                    coordinate_version = Place.coordinateVersion, prefab_key = stableKey, color = item.Color, scale = buildings.State.place.building_scale,
                    has_generation_seed = item.HasGenerationSeed, generation_seed = item.GenerationSeed, generator_version = item.GeneratorVersion
                }, null));
            }
            notice.text = owned.Count == 0 ? "No eligible buildings yet. Return to your private city and collect a building first." :
                "Page " + (sourcePage + 1) + " / " + pages + " · Choose a shape, then aim at a free ground cell.";
            if (sourcePage > 0) Button("PREVIOUS", .05f, .23f, .46f, .30f, () => { sourcePage--; ShowBuildingSources(); });
            if (sourcePage + 1 < pages) Button("NEXT", .54f, .23f, .95f, .30f, () => { sourcePage++; ShowBuildingSources(); });
            Button("CANCEL", .08f, .07f, .92f, .16f, () => ShowPublicBrowse());
        }

        private void BeginDraft(CommunityBuildingData data, CommunityBuilding existing)
        {
            if (!CanWrite || (existing == null ? !CommunityBuildingRules.CanAdd(buildings.State.place, UserId) : !CommunityBuildingRules.CanEdit(buildings.State.place, existing, UserId))) return;
            CancelPublicDraft(); draft = data; editing = existing;
            draftPositionLocked = existing != null; draftValid = existing != null;
            publicScreen = "draft"; guideStep = 5; NewPanel();
            if (BuildGuideLayout())
            {
                if (!TryCreateBuildingView(data, CommunityRoot, "Building draft", out draftView)) { CancelPublicDraft(); ShowPublicBrowse("This building model is not installed in this app."); return; }
                nextPublicRefresh = Time.unscaledTime + 10;
                UpdatePublicMode();
                return;
            }
            heading.text = existing == null ? "PLACE SHARED COPY" : "EDIT MY CONTRIBUTION";
            instructions.text = "Aim at a free ground cell → LOCK POSITION → optional color/caption → PUBLISH. Positions snap to the public 10 cm grid.";
            if (!TryCreateBuildingView(data, CommunityRoot, "Building draft", out draftView))
            { CancelPublicDraft(); ShowPublicBrowse("This building model is not installed in this app."); return; }
            if (publicViewsRoot && existing != null)
            { var original = publicViewsRoot.Find(existing.id); if (original) original.gameObject.SetActive(false); }
            lockButton = Button(existing == null ? "LOCK POSITION" : "MOVE AGAIN", .04f, .245f, .49f, .32f, () => {
                if (!Ready) return;
                if (draftPositionLocked) { draftPositionLocked = false; lockButton.GetComponentInChildren<Text>().text = "LOCK POSITION"; }
                else if (DraftPositionFree()) { draftPositionLocked = true; lockButton.GetComponentInChildren<Text>().text = "MOVE AGAIN"; }
                UpdatePublicMode();
            });
            Button("CHANGE COLOR", .51f, .245f, .96f, .32f, () => {
                if (draft == null) return;
                draft.color = bridge.Game.Settings.GetSelectionColor(selectedColor++ % CityBuilderSettings.BuildingColorCount);
                ApplyDraftView();
            });
            var inputRoot = Rect("Caption", panel, new Vector2(.04f, .16f), new Vector2(.96f, .23f));
            inputRoot.gameObject.AddComponent<Image>().color = Color.white;
            caption = inputRoot.gameObject.AddComponent<InputField>(); caption.characterLimit = 160;
            caption.textComponent = LabelAt(inputRoot, "", 26, Color.black);
            caption.placeholder = LabelAt(inputRoot, "Caption (optional, up to 160 characters)", 24, Color.gray);
            caption.text = existing?.caption ?? "";
            publishButton = Button(existing == null ? "PUBLISH BUILDING" : "SAVE CHANGES", .04f, .07f, .65f, .145f, PublishDraft);
            Button("CANCEL", .68f, .07f, .96f, .145f, () => { CancelPublicDraft(); ShowPublicBrowse(); });
            // Do not expose an enabled publish button or an overlapping model for one frame.
            nextPublicRefresh = Time.unscaledTime + 10;
            UpdatePublicMode();
        }

        private bool DraftPositionFree() => draft != null && draftValid && buildings.State != null &&
            CommunityBuildingRules.InBounds(draft.position, buildings.State.place) &&
            !CommunityBuildingRules.Occupied(buildings.State.buildings, draft.position, buildings.State.place.grid_spacing, editing?.id);

        private void UpdatePublicMode()
        {
            if (publicViewsRoot) publicViewsRoot.gameObject.SetActive(Ready);
            if (publicBusy) { SetPublicBusyControls(); return; }
            if ((publicScreen == "browse" || publicScreen == "draft") && Time.unscaledTime >= nextPublicRefresh)
            { BeginPublicRefresh(); return; }
            if (draft != null)
            {
                if (!draftPositionLocked)
                {
                    draftValid = TryAimPublic(out var point);
                    if (draftValid) draft.position = point;
                }
                bool free = DraftPositionFree();
                ApplyDraftView();
                // Occupied/out-of-bounds aims keep the existing contribution visible, not a second solid model on top.
                if (draftView) draftView.SetActive(free && Ready);
                if (publishButton) publishButton.interactable = CanWrite && free && draftPositionLocked;
                if (lockButton) lockButton.interactable = Ready && (draftPositionLocked || free);
                if (notice) notice.text = buildings.Error != null ? buildings.Error : !draftValid ? "Aim the + at the marked horizontal surface." : !free ? "That cell is occupied or outside the community area." :
                    "Public position: " + draft.position.ToString("F2") + (draftPositionLocked ? " · locked, ready to publish" : " · tap LOCK POSITION");
                return;
            }
        }

        private bool TryAimPublic(out Vector3 point)
        {
            point = default;
            if (!Ready || buildings.State == null) return false;
            var camera = bridge.Placement.CollectionCamera;
            if (!camera) return false;
            var plane = new Plane(CommunityRoot.up, CommunityRoot.position);
            var ray = camera.ViewportPointToRay(CentreViewport());
            if (!plane.Raycast(ray, out float distance) || distance < .10f || distance > bridge.Placement.MaximumDistance) return false;
            point = CommunityBuildingRules.Snap(CommunityRoot.InverseTransformPoint(ray.GetPoint(distance)), buildings.State.place.grid_spacing);
            return true;
        }

        private void PublishDraft()
        {
            if (!CanWrite || !draftPositionLocked || !DraftPositionFree()) return;
            try { CommunityBuildingRules.ValidateData(draft, buildings.State.place); }
            catch (Exception e) { notice.text = e.Message; return; }
            var operation = new CommunityMutation { place_id = Place.id, action = editing == null ? "create" : "update",
                building_id = editing?.id ?? Guid.NewGuid().ToString(), expected_revision = editing?.revision ?? 0,
                data = draft.Copy(), caption = caption.text.Trim() };
            RunPublic(PublishFreshDraft(operation));
        }

        private IEnumerator PublishFreshDraft(CommunityMutation operation)
        {
            // Drafts can outlive the snapshot used to start them. Check current server state before journaling/submitting.
            // The server's place lock and unique cell constraint still decide simultaneous publications atomically.
            yield return RefreshPublic();
            if (!Ready || buildings.Error != null || !DraftPositionFree()) yield break;
            try { CommunityBuildingRules.ValidateData(operation.data, buildings.State.place); }
            catch (Exception e) { if (notice) notice.text = e.Message; yield break; }
            yield return SubmitAndRefresh(operation);
        }

        private void ApplyDraftView()
        {
            if (!draftView || draft == null) return;
            draftView.transform.localPosition = draft.position;
            TintView(draftView, draft.color);
        }
        private void CancelPublicDraft()
        {
            if (draftView) BuildingFeedbackGeometry.Dispose(draftView); draftView = null; draft = null; caption = null;
            if (publicViewsRoot && editing != null) { var original = publicViewsRoot.Find(editing.id); if (original) original.gameObject.SetActive(true); }
            editing = null; draftValid = draftPositionLocked = false;
        }
        private void Realign()
        {
            if (publicBusy) return;
            CancelPublicDraft(); Alignment.Invalidate();
            if (publicViewsRoot) publicViewsRoot.gameObject.SetActive(false);
            if (CommunityRoot) CommunityRoot.gameObject.SetActive(false);
            ShowAlignment();
        }
        private void ClearPublicVisuals()
        {
            CancelPublicDraft();
            if (publicViewsRoot) { publicViewsRoot.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(publicViewsRoot.gameObject); }
            publicViewsRoot = null;
            renderedBuildings = null;
        }
        private void RebuildPublicViews()
        {
            string signature = JsonUtility.ToJson(buildings.State);
            if (publicViewsRoot && signature == renderedBuildings)
            { publicViewsRoot.gameObject.SetActive(Ready); return; }
            if (publicViewsRoot) { publicViewsRoot.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(publicViewsRoot.gameObject); }
            renderedBuildings = signature;
            publicViewsRoot = new GameObject("Public contributions").transform;
            publicViewsRoot.SetParent(CommunityRoot, false);
            int missing = 0;
            foreach (var row in buildings.State.buildings)
                if (!TryCreateBuildingView(row.building_data, publicViewsRoot, row.id, out _)) missing++;
            // A draft refresh replaces the displayed snapshot; keep only the draft visible for the edited row.
            if (editing != null)
            { var original = publicViewsRoot.Find(editing.id); if (original) original.gameObject.SetActive(false); }
            publicViewsRoot.gameObject.SetActive(Ready);
            if (missing > 0) lastOutcome = missing + " shared building models are missing. Update the app; the records have been retained.";
        }
        private bool TryCreateBuildingView(CommunityBuildingData data, Transform parent, string title, out GameObject view)
        {
            view = null;
            var asset = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            int index = asset ? asset.Find(data.prefab_key) : -1;
            if (index < 0 || !asset.Entries[index].Prefab) return false;
            view = Instantiate(asset.Entries[index].Prefab, parent); view.name = title;
            view.transform.localPosition = data.position; view.transform.localRotation = Quaternion.identity;
            view.transform.localScale = Vector3.one * data.scale;
            foreach (var collider in view.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            TintView(view, data.color); return true;
        }
        private void TintView(GameObject view, Color color)
        {
            var normalized = view.GetComponent<NormalizedBuilding>();
            if (normalized) { normalized.Tint(color, bridge.Game.Settings.MonumentPalette); return; }
            var block = new MaterialPropertyBlock(); block.SetColor("_Color", color);
            foreach (var renderer in view.GetComponentsInChildren<Renderer>(true)) renderer.SetPropertyBlock(block);
        }
        private string DisplayName(string stableId)
        {
            var asset = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            int index = asset ? asset.Find(stableId) : -1;
            return index >= 0 ? asset.Entries[index].DisplayName : stableId ?? "Unknown model";
        }
    }
}
