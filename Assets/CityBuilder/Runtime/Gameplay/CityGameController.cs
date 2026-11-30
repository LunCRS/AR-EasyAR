using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    public sealed class CityGameController : MonoBehaviour
    {
        public CityBuilderSettings Settings;
        public Transform WorldRoot;
        public Transform ContentRoot { get; private set; }
        public Font HintFont;
        public Camera InteractionCamera { get; set; }
        public CityModel Model { get; private set; }
        public CityResidentController Residents { get; private set; }
        public NpcDialogueService Dialogue { get; private set; }
        public bool Ready { get; set; }
        public bool CanInteractWithCity => Ready && HasRevealed && !expanding && !RevealWaiting &&
            ContentRoot && ContentRoot.gameObject.activeInHierarchy;
        public bool UIOverlayOpen { get; set; }
        public bool InteractionEnabled => CanInteractWithCity && !SpecialGestureActive && !QuickCollectionActive && !UIOverlayOpen;
        public bool HasRevealed { get; private set; }
        public bool RevealWaiting { get; private set; }
        public bool SpecialGestureActive { get; private set; }
        public float AreaScale { get; private set; } = 1f;
        public float TargetAreaScale { get; private set; } = 1f;
        public bool HasCustomAreaScale => Mathf.Abs(TargetAreaScale - 1f) > .001f || Mathf.Abs(AreaScale - 1f) > .001f;
        public string Diagnostic { get; private set; }
        public string GenerationStatus { get; private set; }
        private readonly Dictionary<int, BuildingView> views = new Dictionary<int, BuildingView>();
        private sealed class CandidateMarker { public Transform Root; public Renderer[] Edges; public MaterialPropertyBlock Block; }
        private readonly List<CandidateMarker> hints = new List<CandidateMarker>();
        private GameObject overflowMarker;
        private GameObject preview;
        private GameObject inventoryPreview;
        private int previewBuildingId;
        private int inventoryPreviewBuildingId;
        private TextMesh storageLabel, backpackLabel;
        private BuildingView dragging;
        private Plane dragPlane;
        private Vector3 grabOffset;
        private Vector2 lastScreenPoint;
        private bool hasDragScreenPoint;
        private bool expanding;
        private float revealFinishedAt;
        private float residentsRevealAt;
        private bool residentsRevealPending;
        private Vector3Int candidateSideDirection;
        private Vector3Int observedCandidate;
        private Vector3Int observedCandidateSideDirection;
        private float observedCandidateSince = -1f;
        private bool hasObservedCandidate;
        private Vector3Int lockedCandidate;
        private Vector3Int lockedCandidateSideDirection;
        private float lockedCandidateAt = -1f;
        private bool hasLockedCandidate;
        private CitySaveData activeSave;
        private string activeSavePath;
        private GameObject runtimeScenery;
        private bool scaleSavePending;
        private int nextMoveId;
        private NpcObservationCard activeMoveLog;
        private float scaleVelocity;
        public Vector3Int? Candidate { get; private set; }
        // Keep the backpack visibly separated from the normal city footprint.
        public Vector3 InventoryCenter => new Vector3(7.2f, 0, -2.2f) * Settings.CellSize;
        public Vector3 SlotPosition(int slot) => InventoryCenter + Vector3.right * ((slot - 2) * 1.1f * Settings.CellSize);

        private EnvironmentBuildingPool buildingPool;
        private int collectionSequence, lastDrawSeed;
        private readonly System.Random collectionRandom = new System.Random();
        public bool QuickCollectionActive { get; set; }
        public List<BuildingDraw> DrawBuildings(int count)
        {
            lastDrawSeed = CitySnapshotCodec.Seed(Settings.RandomSeed, collectionSequence);
            collectionSequence = collectionSequence == int.MaxValue ? 0 : collectionSequence + 1;
            if (buildingPool == null) buildingPool = new EnvironmentBuildingPool(Settings.BuildingCatalog, lastDrawSeed);
            else buildingPool.BeginBatch(lastDrawSeed);
            var recognition = GetComponent<CityRecognitionController>();
            var result = buildingPool.Draw(recognition ? recognition.CaptureEnvironment() : null, count);
            GenerationStatus = buildingPool.Status;
            return result;
        }
        public List<BuildingDraw> DrawQuickBuildings(int count)
        {
            var result = DrawBuildings(count);
            FillFallbackDraws(result, count, "快速收集");
            NormalizeQuickDraws(result, count);
            if (result.Count > count) result.RemoveRange(count, result.Count - count);
            return result;
        }

        // A quick-capture button must never receive an unusable catalog entry. Recognition
        // remains the first source of draws; this pass only repairs stale/missing prefab
        // references so the UI can still commit the requested number of buildings.
        private void NormalizeQuickDraws(List<BuildingDraw> result, int count)
        {
            if (result == null || count <= 0) return;
            var candidates = QuickPrefabCandidates();
            if (candidates.Count == 0) return;
            var random = new System.Random(CitySnapshotCodec.Seed(lastDrawSeed, count ^ result.Count));
            for (int i = 0; i < result.Count; i++)
            {
                if (IsValidBuildingDefinition(result[i].Definition)) continue;
                int definition = candidates[random.Next(candidates.Count)];
                var entry = Settings.BuildingCatalog && Settings.BuildingCatalog.Entries != null &&
                    definition < Settings.BuildingCatalog.Entries.Length
                    ? Settings.BuildingCatalog.Entries[definition] : null;
                result[i] = new BuildingDraw
                {
                    Definition = definition,
                    StableId = entry != null ? entry.StableId : "fallback.prefab-" + definition,
                    Pool = entry != null ? (entry.PoolIds != null && entry.PoolIds.Length > 0 ? entry.PoolIds[0] : entry.PoolId) : "fallback",
                    Color = Settings.ColorFromSeed(random.Next()), HasGenerationSeed = true, GenerationSeed = random.Next()
                };
            }
        }

        private bool IsValidBuildingDefinition(int definition)
        {
            return Settings && Settings.BuildingPrefabs != null && definition >= 0 &&
                definition < Settings.BuildingPrefabs.Length && Settings.BuildingPrefabs[definition];
        }

        private List<int> QuickPrefabCandidates()
        {
            var candidates = new List<int>();
            if (Settings && Settings.BuildingCatalog && Settings.BuildingCatalog.Entries != null)
            {
                for (int i = 0; i < Settings.BuildingCatalog.Entries.Length; i++)
                    if (Settings.BuildingCatalog.Entries[i].Prefab && IsValidBuildingDefinition(i)) candidates.Add(i);
            }
            if (candidates.Count == 0 && Settings && Settings.BuildingPrefabs != null)
            {
                for (int i = 0; i < Settings.BuildingPrefabs.Length; i++)
                    if (Settings.BuildingPrefabs[i]) candidates.Add(i);
            }
            return candidates;
        }

        private void FillFallbackDraws(List<BuildingDraw> result, int count, string reason)
        {
            if (result == null || result.Count >= count) return;
            var normalized = new List<int>();
            var any = QuickPrefabCandidates();
            if (Settings.BuildingCatalog && Settings.BuildingCatalog.Entries != null)
            {
                for (int i = 0; i < Settings.BuildingCatalog.Entries.Length; i++)
                {
                    var entry = Settings.BuildingCatalog.Entries[i];
                    if (!entry.Prefab || !IsValidBuildingDefinition(i)) continue;
                    if (i >= 3) normalized.Add(i);
                }
            }
            if (any.Count == 0 && Settings.BuildingPrefabs != null)
            {
                for (int i = 0; i < Settings.BuildingPrefabs.Length; i++)
                    if (Settings.BuildingPrefabs[i])
                    {
                        any.Add(i);
                        if (i >= 3) normalized.Add(i);
                    }
            }
            var candidates = normalized.Count > 0 ? normalized : any;
            if (candidates.Count == 0)
            {
                GenerationStatus = (GenerationStatus ?? "") + "\n" + reason + "：没有已安装建筑模型";
                return;
            }
            var random = new System.Random(CitySnapshotCodec.Seed(lastDrawSeed, result.Count ^ count ^ 173));
            while (result.Count < count)
            {
                int index = candidates[random.Next(candidates.Count)];
                CityBuildingEntry entry = Settings.BuildingCatalog &&
                    Settings.BuildingCatalog.Entries != null &&
                    index >= 0 && index < Settings.BuildingCatalog.Entries.Length
                    ? Settings.BuildingCatalog.Entries[index]
                    : null;
                result.Add(new BuildingDraw
                {
                    Definition = index,
                    StableId = entry != null ? entry.StableId : "fallback.prefab-" + index,
                    Pool = entry != null
                        ? (entry.PoolIds != null && entry.PoolIds.Length > 0 ? entry.PoolIds[0] : entry.PoolId)
                        : "fallback",
                    Color = Settings.ColorFromSeed(random.Next()), HasGenerationSeed = true, GenerationSeed = random.Next()
                });
            }
            GenerationStatus = (GenerationStatus ?? "") + "\n" + reason + "：识别池不足时使用已安装建筑补足";
        }
        public void CollectQuick(BuildingDraw draw)
        {
            if (Model == null) return;
            Model.CollectToInventory(draw.Definition, draw.StableId, draw.Color, draw.HasGenerationSeed ? (int?)draw.GenerationSeed : null);
        }
        private void Start() => Initialize();
        public void Initialize()
        {
            if (Model != null) return;
            if (Settings)
            {
                Settings = Instantiate(Settings); // Runtime catalog installation never writes the settings asset.
                if (!Settings.BuildingCatalog) Settings.BuildingCatalog = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
                if (Settings.BuildingCatalog)
                {
                    var entries = Settings.BuildingCatalog.Entries;
                    Settings.BuildingPrefabs = new GameObject[entries.Length];
                    for (int i=0;i<entries.Length;i++) Settings.BuildingPrefabs[i]=entries[i].Prefab;
                }
            }
            if (!Settings || !WorldRoot || !Settings.BaseFountainPrefab || Settings.BuildingPrefabs == null || Settings.BuildingPrefabs.Length == 0)
            { Debug.LogError("[CityBuilder] Gameplay settings or prefab references missing."); enabled = false; return; }
            Model = new CityModel(5);
            ContentRoot = new GameObject("City Content Root").transform;
            ContentRoot.SetParent(WorldRoot, false);
            ContentRoot.localScale = Vector3.one;
            activeSavePath = CitySaveStorage.FilePath;
            activeSave = Application.isPlaying ? CitySaveStorage.Load() : null;
            if (Application.isPlaying && CitySaveStorage.LastLoadError != null)
            { Diagnostic = CitySaveStorage.LastLoadError; Debug.LogError("[CityBuilder] " + Diagnostic); enabled = false; return; }
            if (activeSave != null && activeSave.HasCitySeed) Settings.RandomSeed = activeSave.CitySeed;
            else if (activeSave == null || !activeSave.HasCity) Settings.RandomSeed = BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0);
            collectionSequence = activeSave?.CollectionSequence ?? 0;
            bool restored = false;
            if (activeSave != null && activeSave.HasCity)
            {
                try
                {
                    ValidateSaveCompatibility(activeSave);
                    if (activeSave.CellSize > 0) Settings.CellSize = activeSave.CellSize;
                    Model.RestoreFromSave(activeSave, Settings.ResidentPrefabs == null ? 5 : Settings.ResidentPrefabs.Length,
                        Settings.RandomSeed + 3571);
                    Model.ClearCollectibles();
                    restored = true;
                    GenerationStatus = $"Loaded save: {Model.Count} buildings";
                }
                catch (Exception exception)
                {
                    Diagnostic = "Save could not be restored; retained without overwriting: " + exception.Message;
                    Debug.LogError("[CityBuilder] " + Diagnostic);
                    Model = null; enabled = false; return;
                }
            }
            if (!restored)
            {
                Model = new CityModel(5);
                CreateDefaultCity();
            }
            SetAreaScale(restored && activeSave != null ? activeSave.BuildingAreaScale : 1f, true);
            if (activeSave == null) activeSave = new CitySaveData();
            activeSave.HasCity = true;
            if (Model.Population == null)
                Model.InitializePopulation(Settings.ResidentPrefabs == null ? 5 : Settings.ResidentPrefabs.Length,
                    Settings.RandomSeed + 3571);
            Residents = new CityResidentController(Model, Settings, ContentRoot);
            Dialogue = new NpcDialogueService(Model.Population, activeSave,
                bubble => Residents?.ShowSpeechBubble(bubble), Settings.RandomSeed + 811, SaveCurrent);
            Residents.Dialogue = Dialogue;
            CreateRuntimeScenery();
            Model.Changed += OnModelChanged;
            Sync(true);
            ContentRoot.gameObject.SetActive(!Application.isPlaying);
            SaveCurrent();
        }

        private void CreateRuntimeScenery()
        {
            runtimeScenery = new GameObject("Inventory scenery");
            runtimeScenery.transform.SetParent(ContentRoot, false);
            for (int slot = 0; slot < 5; slot++)
                Primitive("Inventory slot " + (slot + 1), SlotPosition(slot) - Vector3.up * Settings.CellSize * .08f,
                    new Vector3(.96f, .16f, .96f) * Settings.CellSize, Settings.FoundationMaterial);
            overflowMarker = Primitive("FIFO waiting marker", InventoryCenter + Vector3.right * 3.25f * Settings.CellSize,
                Vector3.one * Settings.CellSize * .3f, Settings.AccentMaterial);
            var labelObject = new GameObject("Storage intent label");
            labelObject.transform.SetParent(runtimeScenery.transform, false);
            storageLabel = labelObject.AddComponent<TextMesh>();
            storageLabel.font = HintFont;
            if (HintFont) storageLabel.GetComponent<Renderer>().sharedMaterial = HintFont.material;
            storageLabel.fontSize = 48;
            storageLabel.characterSize = .008f;
            storageLabel.text = "\u677e\u5f00\u6536\u7eb3";
            storageLabel.anchor = TextAnchor.MiddleCenter;
            storageLabel.alignment = TextAlignment.Center;
            storageLabel.color = Settings.PaletteOrnament;
            storageLabel.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            labelObject.SetActive(false);

            var backpackObject = new GameObject("Backpack area label");
            backpackObject.transform.SetParent(runtimeScenery.transform, false);
            backpackObject.transform.localPosition = InventoryCenter + Vector3.up * Settings.CellSize * 1.35f;
            backpackLabel = backpackObject.AddComponent<TextMesh>();
            backpackLabel.font = HintFont;
            if (HintFont) backpackLabel.GetComponent<Renderer>().sharedMaterial = HintFont.material;
            backpackLabel.fontSize = 72;
            backpackLabel.characterSize = .014f;
            backpackLabel.text = "BACKPACK\n背包区";
            backpackLabel.anchor = TextAnchor.MiddleCenter;
            backpackLabel.alignment = TextAlignment.Center;
            backpackLabel.color = new Color(1f, .88f, .18f, 1f);
            backpackLabel.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public bool ResetCityToDefaults()
        {
            if (!Application.isPlaying || !ContentRoot || Ready) return false;
            CancelDrag();
            if (Model != null) Model.Changed -= OnModelChanged;
            foreach (var view in views.Values) if (view) Destroy(view.gameObject);
            foreach (var hint in hints) if (hint.Root) Destroy(hint.Root.gameObject);
            if (Residents != null && Residents.Root) Destroy(Residents.Root.gameObject);
            if (preview) Destroy(preview);
            if (inventoryPreview) Destroy(inventoryPreview);
            if (runtimeScenery) Destroy(runtimeScenery);
            views.Clear(); hints.Clear(); preview = null; inventoryPreview = null;
            overflowMarker = null; storageLabel = null; backpackLabel = null; Residents = null;
            Model = new CityModel(5);
            collectionSequence = 0; buildingPool = null;
            CreateDefaultCity();
            Model.InitializePopulation(Settings.ResidentPrefabs == null ? 5 : Settings.ResidentPrefabs.Length,
                Settings.RandomSeed + 3571);
            activeSave = new CitySaveData { HasCity = true };
            Residents = new CityResidentController(Model, Settings, ContentRoot);
            Dialogue = new NpcDialogueService(Model.Population, activeSave, bubble => Residents?.ShowSpeechBubble(bubble), Settings.RandomSeed + 811, SaveCurrent);
            Residents.Dialogue = Dialogue;
            CreateRuntimeScenery();
            SetAreaScale(1f, true);
            HasRevealed = false; expanding = false; RevealWaiting = false; SpecialGestureActive = false;
            residentsRevealPending = false;
            Model.Changed += OnModelChanged;
            Sync(true);
            ContentRoot.gameObject.SetActive(false);
            SaveCurrent();
            var tutorial = GetComponent<CityTutorialController>();
            if (tutorial) tutorial.RestartTutorial();
            return true;
        }

        public void SetAreaScale(float scale, bool instant = false)
        {
            float minimum = Settings ? Mathf.Max(.1f, Settings.MinimumBuildingAreaScale) : .1f;
            if (float.IsNaN(scale) || float.IsInfinity(scale)) return;
            TargetAreaScale = Mathf.Max(minimum, scale);
            if (instant)
            {
                AreaScale = TargetAreaScale;
                scaleVelocity = 0; scaleSavePending = false;
                if (ContentRoot) ContentRoot.localScale = Vector3.one * AreaScale;
            }
            else scaleSavePending = true;
        }

        public void AdjustAreaScale(float delta)
        {
            if (Mathf.Abs(delta) < .00001f || float.IsNaN(delta) || float.IsInfinity(delta)) return;
            SetAreaScale(Mathf.Max(Settings.MinimumBuildingAreaScale, TargetAreaScale + delta));
        }

        public void ResetAreaScale()
        {
            if (!HasCustomAreaScale) return;
            var interaction = GetComponent<HandInteractionController>();
            if (interaction) interaction.CancelAll();
            SetAreaScale(1f);
        }

        public void SetRevealWaiting(bool waiting)
        {
            RevealWaiting = waiting;
            if (ContentRoot && RevealWaiting) ContentRoot.gameObject.SetActive(false);
        }

        public void HideCityContent()
        {
            if (ContentRoot) ContentRoot.gameObject.SetActive(false);
            FoldResidents();
        }

        public void SetSpecialGestureActive(bool active) => SpecialGestureActive = active;

        private void ValidateSaveCompatibility(CitySaveData data)
        {
            CitySnapshotCodec.Validate(data);
            if (data.Buildings == null) throw new ArgumentException("City save has no building list.");
            foreach (var building in data.Buildings)
            {
                if (building == null) throw new ArgumentException("City save contains a null building.");
                if (!building.IsBase && !string.IsNullOrEmpty(building.StableDefinition) && Settings.BuildingCatalog)
                {
                    int resolved = Settings.BuildingCatalog.Find(building.StableDefinition);
                    if (resolved < 0) throw new ArgumentException("Missing stable building: " + building.StableDefinition);
                    building.Definition = resolved;
                }
                if (!building.IsBase && (building.Definition < 0 || building.Definition >= Settings.BuildingPrefabs.Length))
                    throw new ArgumentException("City save references a building definition that is not installed.");
            }
            foreach (var resident in data.Residents)
                if (!string.IsNullOrEmpty(resident.Kind))
                {
                    int type = Array.FindIndex(Settings.ResidentPrefabs ?? Array.Empty<GameObject>(), p => p && p.name == resident.Kind);
                    if (type < 0) throw new ArgumentException("Missing NPC kind: " + resident.Kind);
                    resident.Expression = type;
                }
        }

        private void CreateDefaultCity()
        {
            var random = new System.Random(Settings.RandomSeed + 173);
            var grids = new[] { Vector3Int.zero, Vector3Int.right, Vector3Int.left, Vector3Int.forward, Vector3Int.back, Vector3Int.right * 2 };
            Model.AddCity(0, Settings.BaseColor, Vector3Int.zero, true);
            var initial = new List<int>();            if (Settings.BuildingCatalog)
            {
                for (int i=0;i<Settings.BuildingCatalog.Entries.Length;i++)
                {
                    var entry = Settings.BuildingCatalog.Entries[i];
                    if ((entry.PoolIds != null && entry.PoolIds.Length > 0 || !string.IsNullOrEmpty(entry.PoolId)) && entry.Prefab)
                        initial.Add(i);
                }
            }
            for (int i = 1; i < grids.Length; i++)
            {
                int definition = initial.Count > 0 ? initial[random.Next(initial.Count)] : random.Next(Settings.BuildingPrefabs.Length);
                var item = Model.AddCity(definition, initial.Count > 0 ? Color.white : Settings.ColorFromSeed(random.Next()), grids[i]);
                item.HasGenerationSeed = true; item.GenerationSeed = CitySnapshotCodec.Seed(Settings.RandomSeed, i); item.GeneratorVersion = 1;
            }
        }

        private void OnModelChanged()
        {
            Sync(false);
            SaveCurrent();
        }

        public void MarkTutorialCompleted()
        {
            if (activeSave == null) activeSave = CitySaveStorage.Load();
            activeSave.TutorialCompleted = true;
            SaveCurrent();
        }

        public void SaveNow() => SaveCurrent();

        private void SaveCurrent()
        {
            if (!Application.isPlaying || Model == null || activeSavePath != CitySaveStorage.FilePath) return;
            if (activeSave == null) activeSave = CitySaveStorage.Load();
            if (Settings.BuildingCatalog)
                foreach (var record in Model.Records.Values)
                    if (!record.IsBase && record.Definition >= 0 && record.Definition < Settings.BuildingCatalog.Entries.Length)
                        record.StableDefinition = Settings.BuildingCatalog.Entries[record.Definition].StableId;
            var exported = Model.ExportSaveData();
            exported.TutorialCompleted = activeSave.TutorialCompleted;
            exported.Extensions = activeSave.Extensions;
            exported.BuildingAreaScale = TargetAreaScale;
            exported.HasCitySeed = true; exported.CitySeed = Settings.RandomSeed;
            exported.CollectionSequence = collectionSequence; exported.CellSize = Settings.CellSize;
            foreach (var resident in exported.Residents)
                if (Settings.ResidentPrefabs != null && resident.Expression >= 0 && resident.Expression < Settings.ResidentPrefabs.Length && Settings.ResidentPrefabs[resident.Expression])
                    resident.Kind = Settings.ResidentPrefabs[resident.Expression].name;
            Dialogue?.SaveTo(exported);
            activeSave = exported;
            CitySaveStorage.Save(activeSave);
        }
        private void GenerateCollection()
        {
            CancelDrag();
            Model.ClearCollectibles();
            int desired = collectionRandom.Next(2,4);
            var draws = DrawBuildings(desired);
            var positions = new List<Vector3>();
            float cell = Settings.CellSize;
            // Collection objects must remain close enough to stay discoverable.
            // The cap is measured in world metres, so it also holds when the
            // player has enlarged the city with the scale control.
            float worldMax = 1.5f;
            float localMax = worldMax / Mathf.Max(.01f, AreaScale);
            float max = Mathf.Min(Mathf.Max(Settings.CollectionMaxRadius * cell, .5f * cell), localMax);
            float min = Mathf.Min(Mathf.Max(Settings.CollectionMinRadius, 2.25f) * cell, max);
            for (int attempts=0;attempts<1000 && positions.Count<draws.Count;attempts++)
            {
                float angle=(float)collectionRandom.NextDouble()*Mathf.PI*2;
                float radius=Mathf.Lerp(min,max,(float)collectionRandom.NextDouble());
                if (attempts > 700) radius = Mathf.Min(max, radius + (attempts-700)*cell*.02f);
                var position=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius;
                if (!IsCollectionPositionClear(position,positions,cell)) continue;
                var draw=draws[positions.Count]; positions.Add(position);
                var record=Model.AddCollectible(draw.Definition,draw.Color,position);
                record.StableDefinition=draw.StableId;
                record.HasGenerationSeed=draw.HasGenerationSeed; record.GenerationSeed=draw.GenerationSeed; record.GeneratorVersion=1;
            }
            // A crowded scene must not silently reduce the requested batch. Keep
            // searching around the capped ring, then use a deterministic slot
            // inside the same radius so every expansion owns 2 or 3 records.
            for (int i = positions.Count; i < draws.Count; i++)
            {
                Vector3 position = FindCollectionFallbackPosition(i, positions, cell, min, max);
                var draw = draws[i];
                positions.Add(position);
                var record = Model.AddCollectible(draw.Definition, draw.Color, position);
                record.StableDefinition = draw.StableId;
                record.HasGenerationSeed=draw.HasGenerationSeed; record.GenerationSeed=draw.GenerationSeed; record.GeneratorVersion=1;
            }
            GenerationStatus += $"\n本次生成 {positions.Count}/{desired}（仅展开时生成）";
        }

        private Vector3 FindCollectionFallbackPosition(int index, List<Vector3> previous, float cell, float min, float max)
        {
            for (int attempt = 0; attempt < 256; attempt++)
            {
                float radius = max;
                float angle = (index * 2.399963f + attempt * .618034f) % (Mathf.PI * 2f);
                var candidate = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                if (IsCollectionPositionClear(candidate, previous, cell)) return candidate;
            }
            float finalRadius = max;
            float finalAngle = index * 2.399963f;
            return new Vector3(Mathf.Cos(finalAngle), 0, Mathf.Sin(finalAngle)) * finalRadius;
        }

        private bool IsCollectionPositionClear(Vector3 position, List<Vector3> previous, float cell)
        {
            if (Mathf.Abs(position.x - InventoryCenter.x) < 3.25f * cell &&
                Mathf.Abs(position.z - InventoryCenter.z) < cell) return false;
            foreach (var occupied in Model.Occupied.Keys)
                if (Vector3.Distance(position, (Vector3)occupied * cell) < 1.05f * cell) return false;
            foreach (var item in previous)
                if (Vector3.Distance(position, item) < .95f * cell) return false;
            return true;
        }

        private GameObject Primitive(string label, Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.name = label;
            obj.transform.SetParent(runtimeScenery.transform, false); obj.transform.localPosition = position; obj.transform.localScale = scale;
            obj.GetComponent<Collider>().enabled = false;
            if (material)
            {
                var renderer = obj.GetComponent<Renderer>(); renderer.sharedMaterial = material;
                if (material.HasProperty("_Color"))
                {
                    var color = new MaterialPropertyBlock();
                    color.SetColor("_Color", CityBuilderSettings.LimitBuildingSaturation(material.GetColor("_Color")));
                    renderer.SetPropertyBlock(color);
                }
            }
            return obj;
        }
        private void Sync() => Sync(false);
        private void Sync(bool instant)
        {
            var removed = new List<int>();
            foreach (var pair in views)
                if (!Model.Records.ContainsKey(pair.Key))
                { if (pair.Value) { pair.Value.gameObject.SetActive(false); Destroy(pair.Value.gameObject); } removed.Add(pair.Key); }
            foreach (int id in removed) views.Remove(id);
            int city = 0, inventory = 0, collectibles = 0;
            foreach (var record in Model.Records.Values)
            {
                if (!views.TryGetValue(record.Id, out var view) || !view)
                {
                    var prefab = record.IsBase ? Settings.BaseFountainPrefab : Settings.BuildingPrefabs[record.Definition];
                    var obj = Instantiate(prefab, ContentRoot);
                    obj.name = (record.IsBase ? "Locked base " : "Building ") + record.Id;
                    view = obj.AddComponent<BuildingView>(); view.Initialize(record.Id); views.Add(record.Id, view);
                }
                Vector3 position = record.Location == BuildingLocation.City ? (Vector3)record.Grid * Settings.CellSize :
                    record.Location == BuildingLocation.Inventory ? SlotPosition(record.Slot) :
                    record.Location == BuildingLocation.Overflow ? InventoryCenter + Vector3.right * 3.25f * Settings.CellSize : record.CollectionPosition;
                float scale = Settings.CellSize * (record.Location == BuildingLocation.Inventory || record.Location == BuildingLocation.Overflow ? Settings.InventoryScale : 1);
                view.Sync(record, position, scale, Settings, instant, Model.CanBeginDrag(record.Id),
                    record.Location == BuildingLocation.City && record.Grid.y > 0 && Model.HasBelowSupport(record.Grid));
                view.SetStackSupports(record.Location == BuildingLocation.City &&
                    Model.Occupied.ContainsKey(record.Grid + Vector3Int.up),
                    record.IsBase ? Settings.BaseColor : record.Color, Settings.MonumentPalette);
                if (record.Location == BuildingLocation.City) city++;
                if (record.Location == BuildingLocation.Inventory) inventory++;
                if (record.Location == BuildingLocation.Collectible) collectibles++;
            }
            overflowMarker.SetActive(Model.OverflowCount > 0);
            Model.Validate();
            Residents?.SynchronizeCity();
            Diagnostic = $"City {city} | slots {inventory}/5 | FIFO {Model.OverflowCount} | collect {collectibles} | drag {Model.DraggingId} | total {Model.Count}";
        }
        public bool BeginDrag(BuildingView view, Ray ray, Camera camera)
        {
            if (!InteractionEnabled || !view || !view.CanInteract || Model == null || Model.DraggingId != 0) return false;
            var plane = new Plane(camera.transform.forward, view.transform.position);
            if (!plane.Raycast(ray, out float distance)) return false;
            var offset = view.transform.position - ray.GetPoint(distance);
            if (!Model.TryBeginDrag(view.Id)) return false;
            if (Dialogue != null)
            {
                var record = Model.Records[view.Id];
                string tileName = GetTileDisplayName(record);
                activeMoveLog = Dialogue.BeginTileMove("move-" + (++nextMoveId), record.Id, tileName,
                    Model.Population != null ? new List<ResidentRecord>(Model.Population.Records) : null);
            }
            dragging = view; dragPlane = plane; grabOffset = offset; Candidate = null;
            ResetCandidateLock();
            hasDragScreenPoint = false;
            DisplayCandidates();
            view.SetDraggingScale(Settings.CellSize);
            return true;
        }
        public void Drag(Ray ray, Vector2 screenPoint)
        {
            if (!Ready || !dragging || Model.DraggingId == 0) return;
            if (dragPlane.Raycast(ray, out float distance))
                dragging.transform.position = ray.GetPoint(distance) + grabOffset;
            lastScreenPoint = screenPoint;
            hasDragScreenPoint = true;
            Vector3Int? rawCandidate = InteractionCamera && InteractionCamera.pixelRect.Contains(screenPoint) ? FindCandidate(ray) : null;
            Candidate = UpdateCandidateLock(rawCandidate);
            DisplayCandidates();
        }
        private Vector3Int? FindCandidate(Ray ray)
        {
            candidateSideDirection = Vector3Int.zero;
            Physics.SyncTransforms();
            var hits = Physics.RaycastAll(ray, Settings.RayDistance, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            BuildingRecord blocker = null;
            Vector3 blockerNormal = Vector3.zero;
            float blockerDistance = float.PositiveInfinity;
            foreach (var hit in hits)
            {
                var view = hit.collider.GetComponentInParent<BuildingView>();
                if (view && view.Id != Model.DraggingId && Model.Records.TryGetValue(view.Id, out var hitRecord))
                {
                    blockerDistance = hit.distance;
                    blockerNormal = hit.normal;
                    if (hitRecord.Location == BuildingLocation.City) blocker = hitRecord;
                    break;
                }
            }
            if (blocker != null && !blocker.IsBase)
            {
                Vector3 localNormal = ContentRoot.InverseTransformDirection(blockerNormal).normalized;
                Vector3Int surfaceDirection = FaceDirection(localNormal);
                var hitTarget = blocker.Grid + surfaceDirection;
                if (surfaceDirection != Vector3Int.zero && Model.Candidates().Contains(hitTarget))
                {
                    candidateSideDirection = surfaceDirection.y == 0 ? surfaceDirection : Vector3Int.zero;
                    return hitTarget;
                }
            }
            float nearestDistance = float.PositiveInfinity;
            Vector3Int? selected = null;
            foreach (var grid in Model.Candidates())
            {
                EvaluateCandidateSurface(ray, grid, Vector3Int.zero, blocker, blockerNormal, blockerDistance,
                    ref nearestDistance, ref selected, ref candidateSideDirection);
                if (grid.y <= 0) continue;
                foreach (var direction in SideDirections)
                {
                    if (!Model.Occupied.TryGetValue(grid - direction, out int supportId) ||
                        Model.Records[supportId].IsBase) continue;
                    EvaluateCandidateSurface(ray, grid, direction, blocker, blockerNormal, blockerDistance,
                        ref nearestDistance, ref selected, ref candidateSideDirection);
                }
            }
            return selected;
        }
        private static Vector3Int FaceDirection(Vector3 normal)
        {
            if (normal.y > .65f) return Vector3Int.up;
            if (Mathf.Abs(normal.x) > .65f && Mathf.Abs(normal.x) >= Mathf.Abs(normal.z))
                return normal.x > 0 ? Vector3Int.right : Vector3Int.left;
            if (Mathf.Abs(normal.z) > .65f)
                return normal.z > 0 ? Vector3Int.forward : Vector3Int.back;
            return Vector3Int.zero;
        }
        private static readonly Vector3Int[] SideDirections =
            { Vector3Int.right, Vector3Int.left, Vector3Int.forward, Vector3Int.back };

        private void ResetCandidateLock()
        {
            hasObservedCandidate = false;
            observedCandidateSince = -1f;
            hasLockedCandidate = false;
            lockedCandidateAt = -1f;
            Candidate = null;
            candidateSideDirection = Vector3Int.zero;
        }

        private Vector3Int? UpdateCandidateLock(Vector3Int? rawCandidate)
        {
            float now = Time.unscaledTime;
            if (hasLockedCandidate && now - lockedCandidateAt > .5f)
                hasLockedCandidate = false;

            if (!rawCandidate.HasValue)
            {
                if (hasLockedCandidate)
                {
                    candidateSideDirection = lockedCandidateSideDirection;
                    return lockedCandidate;
                }
                candidateSideDirection = Vector3Int.zero;
                return null;
            }

            Vector3Int raw = rawCandidate.Value;
            bool changed = !hasObservedCandidate || observedCandidate != raw ||
                observedCandidateSideDirection != candidateSideDirection;
            if (changed)
            {
                observedCandidate = raw;
                observedCandidateSideDirection = candidateSideDirection;
                observedCandidateSince = now;
                hasObservedCandidate = true;
            }

            if (hasLockedCandidate && raw != lockedCandidate)
            {
                if (now - observedCandidateSince >= .3f)
                {
                    lockedCandidate = raw;
                    lockedCandidateSideDirection = observedCandidateSideDirection;
                    lockedCandidateAt = now;
                    candidateSideDirection = lockedCandidateSideDirection;
                    return lockedCandidate;
                }
                candidateSideDirection = lockedCandidateSideDirection;
                return lockedCandidate;
            }

            if (!hasLockedCandidate && now - observedCandidateSince >= .5f)
            {
                lockedCandidate = raw;
                lockedCandidateSideDirection = observedCandidateSideDirection;
                lockedCandidateAt = now;
                hasLockedCandidate = true;
            }
            return raw;
        }

        private void EvaluateCandidateSurface(Ray ray, Vector3Int grid, Vector3Int sideDirection,
            BuildingRecord blocker, Vector3 blockerNormal, float blockerDistance, ref float nearestDistance,
            ref Vector3Int? selected, ref Vector3Int selectedSideDirection)
        {
            Vector3 planePoint;
            Vector3 planeNormal;
            if (sideDirection != Vector3Int.zero)
            {
                var support = (Vector3)(grid - sideDirection) * Settings.CellSize;
                planePoint = ContentRoot.TransformPoint(support + (Vector3)sideDirection * (Settings.CellSize * .5f) +
                    Vector3.up * (Settings.CellSize * .5f));
                planeNormal = ContentRoot.TransformDirection((Vector3)sideDirection).normalized;
            }
            else
            {
                planePoint = ContentRoot.TransformPoint(Vector3.up * (grid.y * Settings.CellSize));
                planeNormal = ContentRoot.up;
            }

            var plane = new Plane(planeNormal, planePoint);
            if (!plane.Raycast(ray, out float distance) || distance >= nearestDistance) return;
            Vector3 local = ContentRoot.InverseTransformPoint(ray.GetPoint(distance));
            float halfCell = Settings.CellSize * .53f;
            if (sideDirection != Vector3Int.zero)
            {
                bool xSide = sideDirection.x != 0;
                float lateral = xSide ? local.z - grid.z * Settings.CellSize : local.x - grid.x * Settings.CellSize;
                float bottom = grid.y * Settings.CellSize;
                if (Mathf.Abs(lateral) > halfCell || local.y < bottom || local.y > bottom + Settings.CellSize) return;
            }
            else if (Mathf.Abs(local.x - grid.x * Settings.CellSize) > halfCell ||
                Mathf.Abs(local.z - grid.z * Settings.CellSize) > halfCell) return;

            bool visibleSupportFace = false;
            if (blocker != null)
            {
                Vector3 localNormal = ContentRoot.InverseTransformDirection(blockerNormal).normalized;
                if (sideDirection == Vector3Int.zero)
                    visibleSupportFace = grid == blocker.Grid + Vector3Int.up &&
                        Vector3.Dot(localNormal, Vector3.up) > .65f;
                else
                    visibleSupportFace = grid == blocker.Grid + sideDirection && blocker.Grid.y == grid.y &&
                        Vector3.Dot(localNormal, (Vector3)sideDirection) > .65f;
            }
            bool blocked = !float.IsPositiveInfinity(blockerDistance) &&
                blockerDistance < distance - Settings.CellSize * AreaScale * .015f;
            if (blocked && !visibleSupportFace) return;
            nearestDistance = distance;
            selected = grid;
            selectedSideDirection = sideDirection;
        }
        private void DisplayCandidates()
        {
            var candidates = Model.Candidates();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (i == hints.Count) hints.Add(CreateCandidateMarker());
                var marker = hints[i]; marker.Root.gameObject.SetActive(true);
                var grid = candidates[i];
                Vector3Int sideDirection = Vector3Int.zero;
                bool side = grid.y > 0 && Candidate == grid && candidateSideDirection != Vector3Int.zero;
                if (side) sideDirection = candidateSideDirection;
                else side = grid.y > 0 && !Model.HasBelowSupport(grid) && Model.TryGetSideDirection(grid, out sideDirection);
                if (side)
                {
                    // The support grid already contains the layer height. Add only half a
                    // cell vertically so the outline sits on the support's side face.
                    marker.Root.localPosition = (Vector3)(grid - sideDirection) * Settings.CellSize +
                        (Vector3)sideDirection * (Settings.CellSize * .5f) + Vector3.up * (Settings.CellSize * .5f);
                    marker.Root.localRotation = sideDirection.x != 0 ? Quaternion.Euler(0, 0, 90) : Quaternion.Euler(90, 0, 0);
                }
                else
                {
                    marker.Root.localPosition = (Vector3)grid * Settings.CellSize + Vector3.up * Settings.CellSize * .008f;
                    marker.Root.localRotation = Quaternion.identity;
                }
                Color color = Candidate == candidates[i] ? Settings.PaletteOrnament : Settings.PaletteWater;
                marker.Block.SetColor("_Color", color);
                foreach (var renderer in marker.Edges)
                    renderer.SetPropertyBlock(marker.Block);
            }
            for (int i = candidates.Count; i < hints.Count; i++) hints[i].Root.gameObject.SetActive(false);
            ShowPlacementPreview(Candidate);
            RefreshStorageHint();
        }

        private CandidateMarker CreateCandidateMarker()
        {
            float cell = Settings.CellSize, half = cell * .46f, thickness = cell * .055f, depth = cell * .016f;
            var root = new GameObject("Placement outline").transform; root.SetParent(ContentRoot, false);
            Vector3[] scales = {
                new Vector3(half * 2 + thickness, depth, thickness), new Vector3(half * 2 + thickness, depth, thickness),
                new Vector3(thickness, depth, half * 2 + thickness), new Vector3(thickness, depth, half * 2 + thickness)
            };
            Vector3[] offsets = { new Vector3(0,0,half), new Vector3(0,0,-half), new Vector3(half,0,0), new Vector3(-half,0,0) };
            var edges = new Renderer[4];
            for (int i = 0; i < edges.Length; i++)
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.name = "Outline edge"; obj.transform.SetParent(root, false);
                obj.transform.localPosition = offsets[i]; obj.transform.localScale = scales[i];
                var collider = obj.GetComponent<Collider>(); if (collider) collider.enabled = false;
                var renderer = obj.GetComponent<Renderer>(); renderer.sharedMaterial = Settings.AccentMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; edges[i] = renderer;
            }
            return new CandidateMarker { Root = root, Edges = edges, Block = new MaterialPropertyBlock() };
        }
        private void ShowPlacementPreview(Vector3Int? grid)
        {
            if (!grid.HasValue) { if (preview) preview.SetActive(false); return; }
            var record = Model.Records[Model.DraggingId];
            var prefab = record.IsBase ? Settings.BaseFountainPrefab : Settings.BuildingPrefabs[record.Definition];
            if (preview && previewBuildingId != record.Id)
            {
                Destroy(preview); preview = null;
            }
            if (!preview)
            {
                preview = new GameObject("Wireframe placement preview");
                preview.transform.SetParent(ContentRoot, false);
                preview.AddComponent<PlacementStructurePreview>().Initialize(prefab);
                previewBuildingId = record.Id;
            }
            preview.SetActive(true); preview.transform.localPosition = (Vector3)grid.Value * Settings.CellSize;
            preview.transform.localRotation = Quaternion.identity; preview.transform.localScale = Vector3.one * Settings.CellSize;
            preview.GetComponent<PlacementStructurePreview>().SetRaised(grid.Value.y > 0);
        }

        private void RefreshStorageHint()
        {
            if (!storageLabel) return;
            if (!dragging || Model.DraggingId == 0 || Candidate.HasValue || !InteractionCamera || !hasDragScreenPoint ||
                !InteractionCamera.pixelRect.Contains(lastScreenPoint))
            {
                storageLabel.gameObject.SetActive(false);
                if (inventoryPreview) inventoryPreview.SetActive(false);
                return;
            }

            var record = Model.Records[Model.DraggingId];
            bool willStore = ShouldStoreOnMiss(record, lastScreenPoint, InteractionCamera);
            if (!willStore)
            {
                storageLabel.gameObject.SetActive(false);
                if (inventoryPreview) inventoryPreview.SetActive(false);
                return;
            }

            storageLabel.gameObject.SetActive(true);
            storageLabel.transform.position = dragging.transform.position + ContentRoot.up * ((Settings.CellSize * 1.35f + .035f) * AreaScale);
            if (InteractionCamera)
                storageLabel.transform.rotation = Quaternion.LookRotation(InteractionCamera.transform.forward, InteractionCamera.transform.up);

            int slot = Model.FirstFreeSlot;
            if (slot < 0) { if (inventoryPreview) inventoryPreview.SetActive(false); return; }
            var prefab = Settings.BuildingPrefabs[record.Definition];
            if (inventoryPreview && inventoryPreviewBuildingId != record.Id)
            {
                Destroy(inventoryPreview); inventoryPreview = null;
            }
            if (!inventoryPreview)
            {
                inventoryPreview = new GameObject("Wireframe inventory slot preview");
                inventoryPreview.transform.SetParent(ContentRoot, false);
                inventoryPreview.AddComponent<PlacementStructurePreview>().Initialize(prefab);
                inventoryPreviewBuildingId = record.Id;
            }
            inventoryPreview.SetActive(true);
            inventoryPreview.transform.localPosition = SlotPosition(slot);
            inventoryPreview.transform.localRotation = Quaternion.identity;
            inventoryPreview.transform.localScale = Vector3.one * (Settings.CellSize * Settings.InventoryScale);
        }

        public void ReleaseDrag(Vector2 screenPoint)
        {
            if (Model == null || Model.DraggingId == 0) return;
            var camera = InteractionCamera;
            var onScreen = camera && camera.pixelRect.Contains(screenPoint);
            Vector3Int? rawTarget = dragging && onScreen ? FindCandidate(camera.ScreenPointToRay(screenPoint)) : null;
            var target = UpdateCandidateLock(rawTarget);
            var record = Model.Records[Model.DraggingId];
            bool storeOnMiss = !target.HasValue && camera && ShouldStoreOnMiss(record, screenPoint, camera);
            int id = Model.DraggingId;
            dragging = null; Candidate = null; hasDragScreenPoint = false;
            ResetCandidateLock();
            var moving = Model.Records[id];
            var origin = moving.DragSource == BuildingLocation.City ? moving.DragSourceGrid : Vector3Int.zero;
            Model.Release(id, target, storeOnMiss);
            if (activeMoveLog != null && Dialogue != null)
            {
                string condition = !target.HasValue ? "returned" :
                    target.Value == origin ? "returned" : (Vector3Int.Distance(target.Value, origin) <= 1.5f ? "small_shift" : "space_cleared");
                string endpointChange = target.HasValue
                    ? (target.Value == origin ? "原位置 (" + origin.x + "," + origin.y + "," + origin.z + ")" :
                        "从 (" + origin.x + "," + origin.y + "," + origin.z + ") 移到 (" + target.Value.x + "," + target.Value.y + "," + target.Value.z + ")")
                    : "操作取消";
                Dialogue.CompleteTileMove(activeMoveLog, condition, activeMoveLog.moveId, id, activeMoveLog.tileName,
                    Model.Population != null ? new List<ResidentRecord>(Model.Population.Records) : null,
                    endpointChange);
                activeMoveLog = null; SaveCurrent();
            }
            HideHints();
        }

        private bool ShouldStoreOnMiss(BuildingRecord record, Vector2 screenPoint, Camera camera)
        {
            if (record.DragSource == BuildingLocation.Inventory) return false;
            Vector3 source = record.DragSource == BuildingLocation.City ? (Vector3)record.DragSourceGrid * Settings.CellSize : record.CollectionPosition;
            Vector3 draggedPosition = ContentRoot.InverseTransformPoint(dragging.transform.position);
            if (Vector3.Distance(draggedPosition, source) >= 2.5f * Settings.CellSize) return true;
            return IsCloserToBackpack(record, screenPoint, camera);
        }

        private bool IsCloserToBackpack(BuildingRecord record, Vector2 screenPoint, Camera camera)
        {
            Vector3 source = record.DragSource == BuildingLocation.City ? (Vector3)record.DragSourceGrid * Settings.CellSize :
                record.DragSource == BuildingLocation.Inventory ? SlotPosition(record.DragSourceSlot) : record.CollectionPosition;
            Vector3 backpack = InventoryCenter + Vector3.right * 3.25f * Settings.CellSize;
            for (int i = 0; i < Model.Slots.Count; i++)
                if (Model.Slots[i] == 0) { backpack = SlotPosition(i); break; }
            Vector3 sourceScreen = camera.WorldToScreenPoint(ContentRoot.TransformPoint(source));
            Vector3 bagScreen = camera.WorldToScreenPoint(ContentRoot.TransformPoint(backpack));
            if (sourceScreen.z <= 0 || bagScreen.z <= 0) return false;
            return Vector2.Distance(screenPoint, bagScreen) + 1 < Vector2.Distance(screenPoint, sourceScreen);
        }
        public void CancelDrag()
        {
            dragging = null; Candidate = null; hasDragScreenPoint = false;
            ResetCandidateLock();
            Model?.CancelDrag();
            if (activeMoveLog != null) { Dialogue?.RecordLiftOnly(activeMoveLog); activeMoveLog = null; SaveCurrent(); }
            HideHints();
        }

        private string GetTileDisplayName(BuildingRecord record)
        {
            if (record == null) return "the tile";
            if (Settings && Settings.BuildingCatalog && Settings.BuildingCatalog.Entries != null &&
                record.Definition >= 0 && record.Definition < Settings.BuildingCatalog.Entries.Length)
            {
                var entry = Settings.BuildingCatalog.Entries[record.Definition];
                if (entry != null)
                {
                    if (!string.IsNullOrEmpty(entry.DisplayName) && IsEnglishDisplayName(entry.DisplayName)) return AddTileArticle(entry.DisplayName);
                    if (!string.IsNullOrEmpty(entry.BuildingId)) return AddTileArticle(entry.BuildingId.Replace('.', ' '));
                }
            }
            return "the tile " + record.Id;
        }

        private static string AddTileArticle(string value)
        {
            value = value.Trim();
            if (value.StartsWith("the ", StringComparison.OrdinalIgnoreCase) || value.StartsWith("a ", StringComparison.OrdinalIgnoreCase) || value.StartsWith("an ", StringComparison.OrdinalIgnoreCase)) return value;
            return "the " + value;
        }

        private static bool IsEnglishDisplayName(string value)
        {
            for (int i = 0; i < value.Length; i++)
                if (value[i] > 127) return false;
            return true;
        }
        private void HideHints()
        {
            foreach (var hint in hints) if (hint.Root) hint.Root.gameObject.SetActive(false);
            if (preview) preview.SetActive(false);
            if (inventoryPreview) inventoryPreview.SetActive(false);
            if (storageLabel) storageLabel.gameObject.SetActive(false);
        }
        public void ApplyColor(int id, Color color) => Model?.SetColor(id, color);
        public BuildingView View(int id) => views.TryGetValue(id, out var view) ? view : null;
        public void BeginReveal()
        {
            if (HasRevealed || Model == null) return;
            if (ContentRoot) ContentRoot.gameObject.SetActive(true);
            RevealWaiting = false;
            HasRevealed = true; expanding = true;
            PlayReveal();
        }

        public void ReplayReveal()
        {
            if (!HasRevealed || Model == null) return;
            if (ContentRoot) ContentRoot.gameObject.SetActive(true);
            RevealWaiting = false;
            expanding = true;
            PlayReveal();
        }

        private void PlayReveal()
        {
            GenerateCollection();
            Residents?.Hide();
            residentsRevealPending = true;
            residentsRevealAt = Time.unscaledTime + 2.18f;
            float maximum = 0;
            foreach (var record in Model.Records.Values)
                if (record.Location == BuildingLocation.City && !record.IsBase)
                    maximum = Mathf.Max(maximum, Mathf.Abs(record.Grid.x) + Mathf.Abs(record.Grid.z) + record.Grid.y * .75f);
            foreach (var record in Model.Records.Values)
                if (record.Location == BuildingLocation.City)
                {
                    float distance = Mathf.Abs(record.Grid.x) + Mathf.Abs(record.Grid.z) + record.Grid.y * .75f;
                    float delay = record.IsBase || maximum <= 0 ? 0 : distance / maximum * 1.68f;
                    views[record.Id].PlayEntrance(delay, .48f, false);
                }
            var collectibles = new List<BuildingRecord>();
            foreach (var record in Model.Records.Values) if (record.Location == BuildingLocation.Collectible) collectibles.Add(record);
            for (int i = 0; i < collectibles.Count; i++) views[collectibles[i].Id].PlayEntrance(2.18f + i * .018f, .43f, true);
            revealFinishedAt = Time.unscaledTime + 2.18f + Mathf.Max(0, collectibles.Count - 1) * .018f + .43f;
        }
        public void FoldResidents()
        {
            residentsRevealPending = false;
            Residents?.Hide();
        }
        private void Update()
        {
            if (backpackLabel && InteractionCamera)
                backpackLabel.transform.rotation = Quaternion.LookRotation(
                    backpackLabel.transform.position - InteractionCamera.transform.position,
                    ContentRoot ? ContentRoot.up : Vector3.up);
            if (ContentRoot && scaleSavePending)
            {
                AreaScale = Mathf.SmoothDamp(AreaScale, TargetAreaScale, ref scaleVelocity,
                    Mathf.Max(.01f, Settings.AreaScaleSmoothing), Mathf.Infinity, Time.unscaledDeltaTime);
                if (Mathf.Abs(AreaScale - TargetAreaScale) <= .0001f * Mathf.Max(1f, TargetAreaScale))
                { AreaScale = TargetAreaScale; scaleVelocity = 0; }
                ContentRoot.localScale = Vector3.one * AreaScale;
                if (AreaScale == TargetAreaScale && scaleSavePending)
                { scaleSavePending = false; SaveCurrent(); }
            }
            if (expanding && Time.unscaledTime >= revealFinishedAt) expanding = false;
            if (!Ready || !WorldRoot || !WorldRoot.gameObject.activeInHierarchy) return;
            if (residentsRevealPending && Time.unscaledTime >= residentsRevealAt)
            {
                bool cityFinished = true;
                foreach (var record in Model.Records.Values)
                    if (record.Location == BuildingLocation.City && views[record.Id].IsEntrancePlaying)
                    { cityFinished = false; break; }
                if (cityFinished) { residentsRevealPending = false; Residents?.Show(); }
            }
            Residents?.Tick(Time.unscaledDeltaTime);
        }
        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveCurrent();
        }

        private void OnApplicationQuit() => SaveCurrent();

        private void OnDisable()
        {
            SaveCurrent();
            Ready = false; expanding = false; FoldResidents(); CancelDrag();
        }
        private void OnDestroy()
        {
            SaveCurrent();
            if (Model != null) Model.Changed -= OnModelChanged;
            if (preview) Destroy(preview);
            if (inventoryPreview) Destroy(inventoryPreview);
            if (storageLabel) Destroy(storageLabel.gameObject);
            if (backpackLabel) Destroy(backpackLabel.gameObject);
            if (Settings && Settings.name.EndsWith("(Clone)"))
            { if (Application.isPlaying) Destroy(Settings); else DestroyImmediate(Settings); }
        }
    }
}
