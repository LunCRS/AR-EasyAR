using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    // Small deterministic checks of production code. No camera, native inference or PlayMode required.
    public static class CityBuilderChecks
    {
        private static int assertions;
        [MenuItem("Tools/City Builder/Run Core Checks (No PlayMode)")]
        public static void Run()
        {
            assertions = 0;
            Ownership(); VerticalPlacement(); SidePlacement(); Pixels(); Mapping(); Gestures(); SeededGameplay(); ResidentPopulation(); ResidentNavigation();
            Debug.Log($"[CityBuilderChecks] PASS: {assertions} assertions (ownership, vertical and side placement, FIFO, rollback, pixels, mapping, gesture hysteresis, seeded gameplay).");
        }
        private static void Check(bool condition, string name)
        { assertions++; if (!condition) throw new InvalidOperationException("CityBuilder check failed: " + name); }

        private static void Ownership()
        {
            var model = new CityModel(5);
            var origin = model.AddCity(0, Color.white, Vector3Int.zero, true);
            Check(!model.TryBeginDrag(origin.Id), "base locked");
            var items = Enumerable.Range(0, 8).Select(i => model.AddCollectible(i % 3, Color.red, Vector3.right * i)).ToArray();
            Check(model.TryBeginDrag(items[0].Id), "collection begin");
            Check(!model.TryBeginDrag(items[1].Id), "single drag owner");
            model.CancelDrag(); model.Validate();
            Check(items[0].Location == BuildingLocation.Collectible && model.Slots.All(s => s == 0), "collection cancel preserves source");
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                Check(model.TryBeginDrag(item.Id), "collect begin");
                Check(model.Release(item.Id, null, true), "collect release near backpack");
                Check(i < 5 ? item.Location == BuildingLocation.Inventory : item.Location == BuildingLocation.Overflow,
                    i < 5 ? "collected building enters a free inventory slot" : "full inventory queues collected building");
                Check(!model.Release(item.Id, null), "duplicate release ignored"); model.Validate();
            }
            Check(model.Slots.All(id => id != 0) && model.OverflowCount == 3 && model.Count == 9, "five slots and three FIFO items");
            var first = items[0]; model.SetColor(first.Id, Color.cyan);
            model.TryBeginDrag(first.Id);
            Check(model.Slots[0] == first.Id && model.OverflowCount == 3, "drag reserves slot and queue");
            model.Release(first.Id, new Vector3Int(50, 0, 50)); model.Validate();
            Check(first.Location == BuildingLocation.Inventory && first.Slot == 0 && model.OverflowCount == 3, "invalid inventory placement restores slot");
            model.TryBeginDrag(first.Id); model.CancelDrag(); model.Validate();
            Check(model.Slots[0] == first.Id && model.OverflowCount == 3, "cancel does not promote FIFO");
            model.TryBeginDrag(first.Id);
            Check(!model.Candidates().Contains(new Vector3Int(1, 0, 1)) && !model.Candidates().Contains(Vector3Int.up), "XZ cardinal candidates only");
            model.Release(first.Id, Vector3Int.right); model.Validate();
            Check(first.Location == BuildingLocation.City && first.Color == Color.cyan, "place preserves color");
            Check(model.Slots[0] == items[5].Id && model.OverflowCount == 2, "oldest waiting item promoted once");
            model.TryBeginDrag(first.Id); model.CancelDrag(); model.Validate();
            Check(model.Occupied[Vector3Int.right] == first.Id, "city cancellation restores occupied cell");
            model.TryBeginDrag(first.Id); model.Release(first.Id, null, true); model.Validate();
            Check(first.Location == BuildingLocation.Overflow && model.OverflowCount == 3,
                "city invalid release stores without loss");
            Check(origin.Grid == Vector3Int.zero && model.Count == 9, "count and base preserved");
        }

        private static void ResidentPopulation()
        {
            var population = new CityResidentPopulation(10, 6, 7);
            Check(population.Count == 5, "resident population starts at five");
            population.ObserveBuildingCount(13); Check(population.Count == 6, "three extra buildings add one resident");
            population.ObserveBuildingCount(8); Check(population.Count == 6, "demolishing never removes a resident");
            population.ObserveBuildingCount(12); Check(population.Count == 6, "rebuilding below peak does not add a resident");
            population.ObserveBuildingCount(16); Check(population.Count == 7, "only a new peak adds a resident");
            Check(population.Records[0].Expression >= 0 && population.Records[0].Expression < 6,
                "resident expression is within the prefab set");
            Check(population.Records.Take(5).Select(record => record.Expression).Distinct().Count() == 5,
                "starting residents use distinct expressions");
        }

        private static void ResidentNavigation()
        {
            var model = new CityModel();
            model.AddCity(0, Color.white, Vector3Int.zero, true);
            model.AddCity(0, Color.white, Vector3Int.right);
            var navigation = new CityResidentNavigation(); navigation.Rebuild(model, 1);
            Check(!navigation.IsWalkable(new Vector2(0, 0)), "resident cannot occupy a building cell");
            Check(navigation.IsWalkable(new Vector2(0, 1)), "resident can use the adjacent clear cell");
            Check(!navigation.CanTravel(new Vector2(0, 1), new Vector2(0, 2)), "resident cannot leave the building area");
            Check(navigation.CanTravel(new Vector2(0, 1), new Vector2(1, 1)), "resident can travel in a straight clear line");
        }

        private static void VerticalPlacement()
        {
            var model = new CityModel();
            var baseBuilding = model.AddCity(0, Color.gray, Vector3Int.zero, true);
            var support = model.AddCity(0, Color.white, Vector3Int.right);
            var lower = model.AddCity(0, Color.white, Vector3Int.right * 2);
            Check(!model.Candidates().Contains(Vector3Int.up), "locked fountain cannot support an upper building");
            Check(model.Candidates().Contains(Vector3Int.right + Vector3Int.up), "a normal building supports one level above");
            Check(model.TryBeginDrag(lower.Id), "detached building can move above its neighbor");
            Check(model.Release(lower.Id, Vector3Int.right + Vector3Int.up), "supported upper cell commits");
            var upper = model.Records[model.Occupied[Vector3Int.right + Vector3Int.up]];
            model.Validate();
            Check(!model.CanBeginDrag(support.Id) && !model.TryBeginDrag(support.Id), "a loaded support cannot be pulled from beneath a building");
            Check(model.TryBeginDrag(upper.Id), "top floor remains movable");
            Check(model.Candidates().Contains(new Vector3Int(1, 0, 1)), "an upper building can move to a supported ground cell");
            Check(!model.Candidates().Contains(new Vector3Int(1, -1, 0)), "city placement never goes below ground");
            Check(model.Release(upper.Id, new Vector3Int(1, 0, 1)), "cross-level target commits");
            model.Validate();
            Check(upper.Location == BuildingLocation.City && upper.Grid.y == 0 && model.Occupied[upper.Grid] == upper.Id &&
                model.Occupied.TryGetValue(Vector3Int.right, out int supportId) && supportId == support.Id,
                "cross-level movement updates city ownership");
            Check(model.Records[baseBuilding.Id].IsBase && !model.CanBeginDrag(baseBuilding.Id), "base remains fixed");

            var collectedModel = new CityModel();
            collectedModel.AddCity(0, Color.gray, Vector3Int.zero, true);
            var collectible = collectedModel.AddCollectible(1, Color.green, Vector3.right * 3);
            collectedModel.TryBeginDrag(collectible.Id);
            Check(collectedModel.Release(collectible.Id, Vector3Int.right), "a collected building can be placed directly in the city");
            var returnItem = collectedModel.AddCollectible(1, Color.cyan, Vector3.right * 4);
            collectedModel.TryBeginDrag(returnItem.Id);
            collectedModel.Release(returnItem.Id, null);
            Check(returnItem.Location == BuildingLocation.Collectible, "a miss farther from the backpack returns to the collection position");
            collectedModel.TryBeginDrag(returnItem.Id);
            collectedModel.Release(returnItem.Id, null, true);
            Check(returnItem.Location == BuildingLocation.Inventory && returnItem.Slot == 0,
                "a miss closer to the backpack enters the first free slot");
            collectedModel.Validate();
        }

        private static void SidePlacement()
        {
            var model = new CityModel();
            model.AddCity(0, Color.gray, Vector3Int.zero, true);
            model.AddCity(0, Color.white, Vector3Int.right);
            var upperSupport = model.AddCity(0, Color.green, Vector3Int.right + Vector3Int.up);
            var sideBuilding = model.AddCity(0, Color.cyan, Vector3Int.right + Vector3Int.up + Vector3Int.forward);
            model.AddCity(0, Color.blue, Vector3Int.right * 2);
            Check(!model.HasBelowSupport(sideBuilding.Grid) &&
                model.TryGetSideDirection(sideBuilding.Grid, out Vector3Int direction) && direction == Vector3Int.forward,
                "an upper side cell is supported by its same-floor neighbour");
            Check(!model.CanBeginDrag(upperSupport.Id), "a unique side support cannot be removed under its dependent building");
            Check(model.TryBeginDrag(sideBuilding.Id), "upper side building can be picked up");
            var target = Vector3Int.right + Vector3Int.up + Vector3Int.back;
            Check(model.Candidates().Contains(target), "upper building can move to another side-connected upper cell");
            Check(model.Candidates().Contains(new Vector3Int(1, 2, 0)), "upper building can move onto another supported layer");
            var doubleSupported = new Vector3Int(2, 1, 0);
            Check(model.HasBelowSupport(doubleSupported) && model.TryGetSideDirection(doubleSupported, out _) &&
                model.Candidates().Contains(doubleSupported), "a side target remains valid when it also has support below");
            Check(!model.Candidates().Contains(new Vector3Int(1, 0, 2)), "unconnected ground cell is not a candidate");
            Check(model.Release(sideBuilding.Id, target), "upper side placement commits");
            model.Validate();
            Check(model.Occupied[target] == sideBuilding.Id, "side placement ownership is valid");
        }
        private static void Pixels()
        {
            byte[] rgba = new byte[16];
            var colors = new[] { new byte[] {255,0,0}, new byte[] {0,255,0}, new byte[] {0,0,255}, new byte[] {255,255,255} };
            foreach (var format in new[] { FramePixelLayout.RGB, FramePixelLayout.BGR, FramePixelLayout.RGBA, FramePixelLayout.BGRA })
            {
                int channels = format == FramePixelLayout.RGB || format == FramePixelLayout.BGR ? 3 : 4;
                var src = new byte[4 * 4 * channels]; // visible 2x2 inside padded 4x4 allocation
                bool bgr = format == FramePixelLayout.BGR || format == FramePixelLayout.BGRA;
                for (int i = 0; i < 4; i++)
                {
                    int p = ((i / 2) * 4 + i % 2) * channels;
                    src[p] = colors[i][bgr ? 2 : 0]; src[p + 1] = colors[i][1]; src[p + 2] = colors[i][bgr ? 0 : 2];
                }
                foreach (int rotation in new[] { 0, 90, 180, 270 })
                {
                    FramePixels.Convert(src, 2, 2, 4, 4, format, rotation, 2, 2, rgba);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 raw = FramePixels.UprightToRaw(new Vector2((i % 2 + .5f) / 2, (i / 2 + .5f) / 2), rotation);
                        int expected = (int)(raw.y * 2) * 2 + (int)(raw.x * 2);
                        Check(rgba[i * 4] == colors[expected][0] && rgba[i * 4 + 1] == colors[expected][1] &&
                            rgba[i * 4 + 2] == colors[expected][2] && rgba[i * 4 + 3] == 255, format + " padded rotation " + rotation);
                    }
                    if (rotation == 90) Check(rgba[2] == 255 && rgba[4] == 255, "90 CW known blue/red top row");
                }
            }
            foreach (var format in new[] { FramePixelLayout.NV12, FramePixelLayout.NV21, FramePixelLayout.I420, FramePixelLayout.YV12 })
            {
                var src = Enumerable.Repeat((byte)128, 24).ToArray();
                for (int i = 0; i < 16; i++) src[i] = 81;
                if (format == FramePixelLayout.NV12 || format == FramePixelLayout.NV21)
                { src[16] = format == FramePixelLayout.NV12 ? (byte)90 : (byte)240; src[17] = format == FramePixelLayout.NV12 ? (byte)240 : (byte)90; }
                else { src[16] = format == FramePixelLayout.I420 ? (byte)90 : (byte)240; src[20] = format == FramePixelLayout.I420 ? (byte)240 : (byte)90; }
                FramePixels.Convert(src, 2, 2, 4, 4, format, 0, 2, 2, rgba);
                Check(rgba[0] >= 252 && rgba[1] <= 2 && rgba[2] <= 2, format + " padded YUV chroma plane offsets");
            }
            var gray = new byte[16]; gray[0] = 55; gray[1] = 99; gray[4] = 120; gray[5] = 240;
            FramePixels.Convert(gray, 2, 2, 4, 4, FramePixelLayout.Gray, 0, 2, 2, rgba);
            Check(rgba[0] == 55 && rgba[1] == 55 && rgba[12] == 240, "padded grayscale");
            bool rejected = false;
            try { FramePixels.Convert(new byte[1], 2, 2, 4, 4, FramePixelLayout.NV21, 0, 2, 2, rgba); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "incomplete buffer rejected");
        }
        private static void Mapping()
        {
            foreach (int rotation in new[] { 0, 90, 180, 270 })
            foreach (bool mirror in new[] { false, true })
            {
                var frame = new HandInputFrame { ClockwiseRotation = rotation, Viewport = new Rect(10, 20, 300, 600),
                    ScreenOrigin = new Vector2(mirror ? 1.5f : -.5f, 0), ScreenX = new Vector2(mirror ? -2 : 2, 0), ScreenY = Vector2.up };
                var raw = new Vector2(.2f, .7f);
                var upright = FramePixels.RawToUpright(raw, rotation);
                Check(Vector2.Distance(FramePixels.UprightToRaw(upright, rotation), raw) < .00001f, "rotation inverse");
                var expected = new Vector2(10 + (mirror ? 1.5f - .4f : -.5f + .4f) * 300, 20 + .3f * 600);
                Check(Vector2.Distance(frame.ToScreen(upright), expected) < .001f, "rotation + mirror + fill crop + viewport offset");
            }
        }
        private static void Gestures()
        {
            var settings = ScriptableObject.CreateInstance<CityBuilderSettings>();
            try
            {
                var state = new HandGestureState(); var points = new Vector3[21]; var screen = new Vector2[21];
                points[9] = Vector3.up; points[8] = Vector3.right * .3f;
                state.Feed(points, screen, 0, settings); Check(!state.Pinching, "pinch needs two frames");
                state.Feed(points, screen, .05f, settings); Check(state.Pinching, "pinch starts");
                points[8] = Vector3.right * .4f;
                state.Feed(points, screen, .1f, settings); Check(state.Pinching, "hysteresis retains pinch");
                points[8] = Vector3.right * .6f;
                state.Feed(points, screen, .15f, settings); Check(state.Pinching, "release needs two frames");
                state.Feed(points, screen, .2f, settings); Check(!state.Pinching, "release confirmed");
                state.Reset(); Check(!state.Pinching && !state.Pointing, "cancel clears gesture");
            }
            finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        private static void SeededGameplay()
        {
            var host = new GameObject("Temporary core check");
            CityBuilderSettings temporarySettings = null;
            try
            {
                var game = host.AddComponent<CityGameController>();
                game.Settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>("Assets/CityBuilder/CityBuilderSettings.asset");
                if (!game.Settings)
                {
                    temporarySettings = ScriptableObject.CreateInstance<CityBuilderSettings>();
                    temporarySettings.BuildingPrefabs = new[] {
                        AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CityBuilder/Buildings/Prefabs/BuildingPrototype_House_A.prefab"),
                        AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CityBuilder/Buildings/Prefabs/BuildingPrototype_House_B.prefab"),
                        AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CityBuilder/Buildings/Prefabs/BuildingPrototype_House_C.prefab")
                    };
                    temporarySettings.BaseFountainPrefab =
                        AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CityBuilder/Buildings/Prefabs/CityFountain_Base.prefab");
                    game.Settings = temporarySettings;
                }
                game.WorldRoot = new GameObject("Check world").transform; game.WorldRoot.SetParent(host.transform, false);
                game.Initialize();
                Check(game.Model.Count == 6 && game.Model.Occupied.Count == 6, "seeded city; collectibles wait for environment and reveal");
                Check(game.WorldRoot.GetComponentsInChildren<BuildingView>(true).Length == game.Model.Count, "one view per record");
                var city = game.Model.Records.Values.First(b => b.Location == BuildingLocation.City && !b.IsBase);
                var camera = new GameObject("Check interaction camera").AddComponent<Camera>(); camera.transform.SetParent(host.transform);
                camera.transform.position = new Vector3(0, .5f, -.5f);
                var view = game.View(city.Id); camera.transform.LookAt(view.transform.position);
                game.Ready = true;
                game.BeginReveal();
                typeof(CityGameController).GetField("expanding", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .SetValue(game, false);
                Check(game.BeginDrag(view, camera.ScreenPointToRay(camera.WorldToScreenPoint(view.transform.position)), camera), "production drag begins");
                game.CancelDrag(); game.Model.Validate();
                Check(city.Location == BuildingLocation.City && game.Model.Occupied[city.Grid] == city.Id, "production cancel rolls back");
                game.Ready = false;
                Check(!game.BeginDrag(view, new Ray(), camera), "tracking gate blocks input");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
            if (temporarySettings) UnityEngine.Object.DestroyImmediate(temporarySettings);
        }
    }
}
