using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    public sealed partial class CityPagesUI
    {
        private string inventoryRevision;
        private int discardId;
        private GameObject discardDialog;
        private readonly List<Texture2D> inventoryPreviews = new List<Texture2D>();

        private void NewArt(string asset, Vector2 anchor, Vector2 position, Vector2 size)
        { CityInterfaceArt.Art(asset, page, anchor, position, size); }

        private void BuildInventory()
        {
            ReleaseInventoryPreviews();
            discardId = 0;
            bool figmaBackpack = Resources.Load<Texture2D>(FigmaResource("inventory"));
            Transform inventoryParent = figmaBackpack && inventoryContent ? inventoryContent : page;
            if (!figmaBackpack)
            {
                var background = CityInterfaceArt.Art("backpack_background", page, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
                background.preserveAspect = false;
                background.rectTransform.anchorMin = Vector2.zero; background.rectTransform.anchorMax = Vector2.one;
                background.rectTransform.offsetMin = background.rectTransform.offsetMax = Vector2.zero;
                background.transform.SetAsFirstSibling();
                NewArt("backpack_title", new Vector2(.5f, 1), new Vector2(0, -190), new Vector2(610, 96));
                CityInterfaceArt.Button("close", page, new Vector2(1, 1), new Vector2(-85, -85), new Vector2(88, 88), Close);
            }
            var model = bridge.Game.Model;
            if (model == null) return;
            inventoryRevision = InventorySignature(model);
            if (!figmaBackpack)
                Label("五个物品槽 · 等待队列 " + model.OverflowCount, new Vector2(.5f, 1), new Vector2(0, -295), new Vector2(850, 64), 30, CityInterfaceArt.Ink);
            var viewport = Rect("Inventory viewport", inventoryParent, new Vector2(.05f, .18f), new Vector2(.95f, .78f), Vector2.zero, Vector2.zero);
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            viewport.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, .015f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Inventory items", viewport, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(.5f, 1);
            var layout = content.gameObject.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(410, 290); layout.spacing = new Vector2(24, 24);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount; layout.constraintCount = 2;
            layout.childAlignment = TextAnchor.UpperCenter;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.content = content; scroll.viewport = viewport;
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped;
            for (int slot = 0; slot < model.Slots.Count; slot++)
            {
                int id = model.Slots[slot];
                BuildingRecord record = null;
                if (id != 0) model.Records.TryGetValue(id, out record);
                InventoryCard(content, record, "SLOT " + (slot + 1));
            }
            foreach (var record in model.Records.Values)
                if (record.Location == BuildingLocation.Overflow) InventoryCard(content, record, "等待空槽");
            Label("关闭背包后，在场景的背包区捏合建筑进行摆放。", new Vector2(.5f, 0), new Vector2(0, 210), new Vector2(930, 85), 28, CityInterfaceArt.Ink, inventoryParent);
            Label("删除需要确认；空位会按原有队列顺序补入。", new Vector2(.5f, 0), new Vector2(0, 125), new Vector2(930, 70), 25, CityInterfaceArt.Ink, inventoryParent);
        }

        private void InventoryCard(Transform parent, BuildingRecord record, string slot)
        {
            var card = CityInterfaceArt.Art("inventory_card", parent, new Vector2(.5f, .5f), Vector2.zero, new Vector2(410, 290));
            card.preserveAspect = false;
            var title = CityInterfaceArt.Rect("Item title", card.transform, new Vector2(.5f, 1), new Vector2(0, -35), new Vector2(390, 56));
            CityInterfaceArt.Text("Slot", title, bridge.Game.HintFont, 25, CityInterfaceArt.Ink).text = slot;
            if (record == null)
            {
                CityInterfaceArt.Art("inventory_glyph", card.transform, new Vector2(.5f, .5f), Vector2.zero, new Vector2(80, 92)).color = new Color(1, 1, 1, .3f);
                return;
            }
            string name = "建筑 " + (record.Definition + 1);
            GameObject prefab = null;
            var settings = bridge.Game.Settings;
            if (settings.BuildingCatalog && record.Definition >= 0 && record.Definition < settings.BuildingCatalog.Entries.Length)
            {
                var entry = settings.BuildingCatalog.Entries[record.Definition];
                if (entry != null) { name = string.IsNullOrEmpty(entry.DisplayName) ? entry.BuildingId : entry.DisplayName; prefab = entry.Prefab; }
            }
            if (!prefab && record.Definition >= 0 && record.Definition < settings.BuildingPrefabs.Length) prefab = settings.BuildingPrefabs[record.Definition];
            var preview = RenderInventoryPreview(prefab, record.Color);
            if (preview)
            {
                var image = CityInterfaceArt.Rect("Building preview", card.transform, new Vector2(.5f, .5f), new Vector2(-20, 0), new Vector2(230, 154)).gameObject.AddComponent<RawImage>();
                image.texture = preview; image.raycastTarget = false; inventoryPreviews.Add(preview);
            }
            var labelRect = CityInterfaceArt.Rect("Building name", card.transform, new Vector2(.5f, 0), new Vector2(-20, 36), new Vector2(310, 66));
            CityInterfaceArt.Text("Name", labelRect, bridge.Game.HintFont, 26, CityInterfaceArt.Ink).text = name;
            int id = record.Id;
            if (inventorySelection != null)
            {
                var select = CityInterfaceArt.Rect("Choose building", card.transform, new Vector2(.5f, .5f), Vector2.zero, new Vector2(410, 290));
                var selectGraphic = select.gameObject.AddComponent<Image>();
                selectGraphic.color = Color.clear;
                var selectButton = select.gameObject.AddComponent<Button>();
                selectButton.targetGraphic = selectGraphic;
                selectButton.onClick.AddListener(() => SelectInventoryForCommunity(record));
            }
            var delete = CityInterfaceArt.Button("discard", card.transform, new Vector2(1, .5f), new Vector2(-42, -15), new Vector2(52, 64), () => ConfirmDiscard(id));
            delete.interactable = record.Location == BuildingLocation.Inventory || record.Location == BuildingLocation.Overflow;
        }

        private void ConfirmDiscard(int id)
        {
            if (discardDialog) return;
            discardId = id;
            var rect = Rect("Confirm discard", page, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            discardDialog = rect.gameObject; discardDialog.AddComponent<Image>().color = new Color(0, 0, 0, .94f);
            Label("确定删除这座背包中的建筑？\n删除后无法恢复。", new Vector2(.5f, .55f), Vector2.zero, new Vector2(850, 150), 36, Color.white, rect);
            var cancel = CityInterfaceArt.Rect("Cancel", rect, new Vector2(.5f, .4f), new Vector2(-190, 0), new Vector2(320, 90));
            cancel.gameObject.AddComponent<Image>().color = Teal;
            cancel.gameObject.AddComponent<UnityEngine.UI.Button>().onClick.AddListener(() => { Destroy(discardDialog); discardDialog = null; discardId = 0; });
            CityInterfaceArt.Text("Cancel label", cancel, bridge.Game.HintFont, 32, Color.white).text = "取消";
            var confirm = CityInterfaceArt.Rect("Discard", rect, new Vector2(.5f, .4f), new Vector2(190, 0), new Vector2(320, 90));
            confirm.gameObject.AddComponent<Image>().color = Pink;
            confirm.gameObject.AddComponent<UnityEngine.UI.Button>().onClick.AddListener(() => {
                if (bridge.Game.Model != null) bridge.Game.Model.DiscardStored(discardId);
                discardDialog = null; Open("inventory");
            });
            CityInterfaceArt.Text("Discard label", confirm, bridge.Game.HintFont, 32, Color.white).text = "确认删除";
        }

        private static string InventorySignature(CityModel model)
        {
            var value = new StringBuilder();
            foreach (int id in model.Slots) value.Append(id).Append(',');
            foreach (var item in model.Records.Values)
                if (item.Location == BuildingLocation.Inventory || item.Location == BuildingLocation.Overflow || item.Location == BuildingLocation.Dragging)
                    value.Append(item.Id).Append(':').Append(item.Location).Append(':').Append(item.Color).Append(';');
            return value.ToString();
        }
        private void Update()
        {
            if (!page || pageKind != "inventory" || !bridge || !bridge.Game || bridge.Game.Model == null) return;
            if (inventoryRevision != InventorySignature(bridge.Game.Model)) Open("inventory");
        }
        private Texture2D RenderInventoryPreview(GameObject prefab, Color tint)
        {
            if (!prefab || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            GameObject instance = null, cameraObject = null;
            RenderTexture target = null; Texture2D pixels = null;
            var previous = RenderTexture.active;
            try
            {
                instance = Instantiate(prefab); instance.SetActive(true);
                instance.transform.SetPositionAndRotation(new Vector3(10000, 10000, 10000), Quaternion.identity);
                instance.transform.localScale = Vector3.one;
                instance.GetComponent<NormalizedBuilding>()?.Tint(tint, bridge.Game.Settings.MonumentPalette);
                foreach (var component in instance.GetComponentsInChildren<MonoBehaviour>(true)) component.enabled = false;
                foreach (var collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var body in instance.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
                foreach (var node in instance.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 31;
                var renderers = instance.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) return null;
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                cameraObject = new GameObject("Inventory preview camera", typeof(Camera), typeof(Light));
                var camera = cameraObject.GetComponent<Camera>(); camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << 31; camera.orthographic = true;
                float radius = Mathf.Max(.01f, bounds.extents.magnitude);
                camera.orthographicSize = radius * 1.12f; camera.nearClipPlane = .001f; camera.farClipPlane = radius * 12 + 1;
                camera.transform.position = bounds.center + new Vector3(1, .8f, -1).normalized * radius * 4;
                camera.transform.LookAt(bounds.center);
                var light = cameraObject.GetComponent<Light>(); light.type = LightType.Directional; light.cullingMask = 1 << 31;
                target = RenderTexture.GetTemporary(256, 192, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                pixels = new Texture2D(256, 192, TextureFormat.RGBA32, false);
                pixels.ReadPixels(new Rect(0, 0, 256, 192), 0, 0); pixels.Apply();
                return pixels;
            }
            finally
            {
                RenderTexture.active = previous;
                if (cameraObject) { cameraObject.GetComponent<Camera>().targetTexture = null; DestroyImmediate(cameraObject); }
                if (target) RenderTexture.ReleaseTemporary(target);
                if (instance) DestroyImmediate(instance);
            }
        }
        private void ReleaseInventoryPreviews()
        {
            foreach (var texture in inventoryPreviews) if (texture) BuildingFeedbackGeometry.Dispose(texture);
            inventoryPreviews.Clear();
        }
        private void OnDestroy() { ReleaseInventoryPreviews(); }
    }
}
