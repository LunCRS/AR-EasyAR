using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    [DefaultExecutionOrder(50)]
    public sealed class CityTutorialController : MonoBehaviour
    {
        // Only used by the editor reset tool to clear records from older versions.
        public const string ProgressKey = "CityBuilder.Tutorial.ConfirmedPages.v1";
        public CityGameController Game;
        public HandInteractionController Interaction;
        public Transform PanelRoot { get; private set; }
        public Transform BackpackSign { get; private set; }
        public CityTutorialProgress Progress { get; private set; }
        private RectTransform face;
        private Text title, body, footer;
        private LineRenderer cityFrame, backpackFrame;
        private Material frameMaterial;
        private long processed = -1;
        private bool closing;
        private float closingAt;
        private bool completionSaved;
        private const float CloseSeconds = .22f;
        private static readonly Color Ink = new Color(.06f, .19f, .32f, 1);
        private static readonly Color Blue = new Color(.05f, .40f, 1f, 1);
        private static readonly string[] Pages = {
            "你好！我是教学面板！\n这个AR游戏依赖于手部识别进行操作！\n所以你需要确保你的右手<b>始终</b>完整的存在于屏幕中噢\n否则可能识别不到操作\n明白了就对我竖起大拇指，前往下一步吧！",
            "在我的正下方的，就是你的建筑小镇！\n使用你的大拇指和食指，就可以把里面的建筑捏住抓起来\n然后可以拼装到任何一个已有的建筑旁边哦！\n（竖起大拇指前往下一步教学）",
            "在你的建筑区周围，有一些旋转的建筑\n他们是附近的野生建筑！可以收集起来拼进你的小镇\n如果捏住建筑时，在小镇之外的地方松开，就会进入你的背包区！\n背包就是位于小镇旁边的这几个格子！\n（竖起大拇指前往下一步教学）",
            "使用食指指向某个建筑，可以改变它的颜色！\n看到圆圈进度条就表示即将改变它的颜色啦！\n竖起大拇指确认本教学\n这就是最后的教学了，玩得开心！"
        };
        // Keep the original Chinese lessons above for a future language option.
        private static readonly string[] EnglishPages = {
            "Welcome! This world uses hand tracking. Keep your entire right hand in view. Give a thumbs up to continue.",
            "Your town is below. Pinch a building with your thumb and index finger, then move it next to another building.",
            "Collect the rotating buildings around your town. Release one away from the town to store it in your backpack.",
            "Point at a building and hold to change its color. Give a thumbs up to finish. Enjoy building!"
        };

        private void Awake() => InitializeFromSavedState();

        private void InitializeFromSavedState()
        {
            bool completed = Application.isPlaying && CitySaveStorage.Load().TutorialCompleted;
            Progress = new CityTutorialProgress(completed ? CityTutorialProgress.PageCount : 0);
            completionSaved = completed;
            if (PanelRoot) Hide();
        }

        public void RestartTutorial()
        {
            // This explicit action is used by the editor reset menu and starts at lesson one.
            Progress = new CityTutorialProgress(0);
            completionSaved = false;
            if (PanelRoot) Hide();
        }

        private void EnsureCreated()
        {
            if (PanelRoot || !Game || !Game.WorldRoot || !Game.ContentRoot || !Game.Settings) return;
            PanelRoot = new GameObject("City tutorial panel").transform;
            PanelRoot.SetParent(Game.WorldRoot, false);
            face = CreateFace("Tutorial face", PanelRoot, new Vector2(1000, 670), new Color(.68f, .85f, 1f, 1f));
            face.localScale = Vector3.one * (Game.Settings.CellSize * 7.8f / 1000);
            title = AddText("Lesson title", face, 50, TextAnchor.MiddleLeft, new Vector2(48, -20), new Vector2(904, 78));
            body = AddText("Lesson content", face, 44, TextAnchor.MiddleLeft, new Vector2(48, -100), new Vector2(904, 480));
            body.lineSpacing = 1.07f;
            footer = AddText("Thumbs up confirmation", face, 32, TextAnchor.MiddleCenter, new Vector2(40, -590), new Vector2(920, 60));
            PanelRoot.gameObject.SetActive(false);

            // A fixed sign in the city's world frame. It never billboards with the player.
            BackpackSign = new GameObject("Backpack area sign").transform;
            BackpackSign.SetParent(Game.ContentRoot, false);
            BackpackSign.localPosition = Game.InventoryCenter + new Vector3(0, .42f, -1.35f) * Game.Settings.CellSize;
            BackpackSign.localRotation = Quaternion.Euler(55, 0, 0);
            var bagFace = CreateFace("Backpack label face", BackpackSign, new Vector2(420, 140), new Color(1f, .88f, .18f, 1f));
            bagFace.localScale = Vector3.one * (Game.Settings.CellSize * 2.7f / 360);
            AddText("Backpack area caption", bagFace, 62, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(360, 120)).text = "BACKPACK";

            frameMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Tutorial blue frame" };
            cityFrame = CreateFrame("Tutorial building area frame");
            backpackFrame = CreateFrame("Tutorial backpack area frame");
        }

        private RectTransform CreateFace(string label, Transform parent, Vector2 size, Color color)
        {
            var obj = new GameObject(label, typeof(RectTransform), typeof(Canvas), typeof(Image));
            var rect = obj.GetComponent<RectTransform>(); rect.SetParent(parent, false); rect.sizeDelta = size;
            obj.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var image = obj.GetComponent<Image>(); image.color = color; image.raycastTarget = false;
            return rect;
        }

        private Text AddText(string label, RectTransform parent, int size, TextAnchor alignment, Vector2 position, Vector2 dimensions)
        {
            var obj = new GameObject(label, typeof(RectTransform), typeof(Text));
            var text = obj.GetComponent<Text>(); var rect = text.rectTransform; rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = position; rect.sizeDelta = dimensions;
            text.font = Game.HintFont; text.fontSize = size; text.color = Ink;
            text.alignment = alignment; text.supportRichText = true; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private LineRenderer CreateFrame(string label)
        {
            var obj = new GameObject(label); obj.transform.SetParent(Game.ContentRoot, false);
            var line = obj.AddComponent<LineRenderer>(); line.useWorldSpace = false;
            line.loop = true; line.positionCount = 4; line.sharedMaterial = frameMaterial;
            line.startColor = line.endColor = Blue; line.widthMultiplier = Game.Settings.CellSize * .09f;
            line.numCornerVertices = 4; line.numCapVertices = 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; line.receiveShadows = false;
            obj.SetActive(false); return line;
        }

        private void LateUpdate()
        {
            EnsureCreated();
            if (!PanelRoot) return;
            bool visible = Game.HasRevealed && Game.InteractionEnabled && Game.ContentRoot &&
                Game.ContentRoot.gameObject.activeInHierarchy && Game.WorldRoot.gameObject.activeInHierarchy;
            if (!visible) { Hide(); return; }
            if (Progress.Complete && !closing) { Hide(); return; }
            float now = Time.unscaledTime;
            if (!Progress.Presented && !closing) ShowPage(now);
            ApplyLayout(now);
            if (closing)
            {
                float t = Mathf.Clamp01((now - closingAt) / CloseSeconds);
                PanelRoot.localScale = Vector3.one * (1f - Mathf.SmoothStep(0, 1, t));
                if (t >= 1)
                {
                    closing = false; PanelRoot.gameObject.SetActive(false);
                    if (!Progress.Complete) ShowPage(now);
                }
                return;
            }
            PanelRoot.localScale = Vector3.one * CityPopAnimation.Evaluate((now - Progress.ShownAt) / CityPopAnimation.Duration);
            float remaining = Progress.Remaining(now);
            footer.text = remaining > 0 ? $"Continue in {Mathf.CeilToInt(remaining)}s" : "Thumbs up to continue";
            var hands = Interaction ? Interaction.Hands : null;
            if (!hands || !hands.Valid) { Progress.LoseHand(); return; }
            if (hands.Sequence == processed) return;
            processed = hands.Sequence;
            if (!Progress.Feed(HandGestureState.IsThumbsUp(hands.Landmarks, hands.ScreenPoints), now)) return;
            closing = true; closingAt = now;
            cityFrame.gameObject.SetActive(false); backpackFrame.gameObject.SetActive(false);
            if (Progress.Complete && !completionSaved)
            {
                completionSaved = true;
                Game?.MarkTutorialCompleted();
            }
        }

        private void ShowPage(float now)
        {
            Progress.Present(now); processed = -1;
            title.text = $"LESSON  {Progress.Page + 1} / {CityTutorialProgress.PageCount}";
            body.text = EnglishPages[Progress.Page];
            // Keep the original wording and font size; grow the panel when lines wrap.
            float contentHeight = Mathf.Max(480, body.preferredHeight + 12);
            body.rectTransform.sizeDelta = new Vector2(904, contentHeight);
            footer.rectTransform.anchoredPosition = new Vector2(40, -(contentHeight + 110));
            face.sizeDelta = new Vector2(1000, contentHeight + 190);
            PanelRoot.localScale = Vector3.zero; PanelRoot.gameObject.SetActive(true);
        }

        private void ApplyLayout(float now)
        {
            float cell = Game.Settings.CellSize;
            var cityBounds = new Bounds(Vector3.zero, Vector3.one * cell);
            foreach (var grid in Game.Model.Occupied.Keys)
                cityBounds.Encapsulate(new Bounds((Vector3)grid * cell, Vector3.one * cell));
            float panelHalfHeight = face.rect.height * face.localScale.y * .5f;
            Vector3 cityOffset = new Vector3(cityBounds.center.x, cityBounds.max.y + 1.5f * cell, cityBounds.center.z) * Game.AreaScale;
            PanelRoot.localPosition = Game.ContentRoot.localPosition + cityOffset + Vector3.up * panelHalfHeight;
            if (Game.InteractionCamera)
            {
                Vector3 direction = PanelRoot.position - Game.InteractionCamera.transform.position;
                if (direction.sqrMagnitude > .000001f) PanelRoot.rotation = Quaternion.LookRotation(direction, Game.WorldRoot.up);
            }
            bool city = !closing && Progress.Presented && Progress.Page == 1;
            bool bag = !closing && Progress.Presented && Progress.Page == 2;
            cityFrame.gameObject.SetActive(city); backpackFrame.gameObject.SetActive(bag);
            float height = cell * (.35f + Mathf.Sin(now * Mathf.PI * .8f) * .18f);
            if (city)
            {
                float side = Mathf.Max(cityBounds.size.x, cityBounds.size.z) + 1.1f * cell;
                SetFrame(cityFrame, new Vector3(cityBounds.center.x, height, cityBounds.center.z), new Vector2(side, side));
            }
            if (bag) SetFrame(backpackFrame, Game.InventoryCenter + Vector3.up * height, new Vector2(5.65f, 1.55f) * cell);
        }

        private static void SetFrame(LineRenderer line, Vector3 center, Vector2 size)
        {
            line.transform.localPosition = center;
            line.SetPosition(0, new Vector3(-size.x, 0, -size.y) * .5f);
            line.SetPosition(1, new Vector3(-size.x, 0, size.y) * .5f);
            line.SetPosition(2, new Vector3(size.x, 0, size.y) * .5f);
            line.SetPosition(3, new Vector3(size.x, 0, -size.y) * .5f);
        }

        private void Hide()
        {
            Progress.Suspend(); closing = false; processed = -1;
            PanelRoot.gameObject.SetActive(false);
            cityFrame.gameObject.SetActive(false); backpackFrame.gameObject.SetActive(false);
        }

        private void OnDisable() { if (PanelRoot) Hide(); }
        private void OnApplicationPause(bool paused) { if (paused && PanelRoot) Hide(); }
        private void OnDestroy()
        {
            Dispose(PanelRoot ? PanelRoot.gameObject : null); Dispose(BackpackSign ? BackpackSign.gameObject : null);
            Dispose(cityFrame ? cityFrame.gameObject : null); Dispose(backpackFrame ? backpackFrame.gameObject : null); Dispose(frameMaterial);
        }
        private static void Dispose(Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
        }
    }
}
