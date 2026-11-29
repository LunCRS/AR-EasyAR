using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ARPlacement;
using UnityEngine;

namespace CityBuilder
{
    public sealed class CityDebugParameter
    {
        public string Label, Unit;
        public float Minimum, Maximum, Step, Initial;
        public Func<float> Get;
        public Action<float> Set;
        public void Adjust(int direction) => Set(Mathf.Clamp(Get() + Step * direction, Minimum, Maximum));
        public string Display => Get().ToString(Step >= 1 ? "0" : "0.000") + " " + Unit;
    }

    public sealed class CityDebugSession : MonoBehaviour
    {
        public CityBuilderDiagnostics Owner { get; private set; }
        public HorizontalPlacementController Placement { get; private set; }
        public CityDebugLog Log { get; } = new CityDebugLog();
        public List<CityDebugParameter> Parameters { get; } = new List<CityDebugParameter>();
        public string[] Pages { get; private set; } = { "", "", "", "" };
        public string Notice { get; private set; } = "参数仅本次运行有效；退出应用后恢复。";
        public bool Recording { get; private set; }
        public float RecordingRemaining => Mathf.Max(0, recordingUntil - Time.unscaledTime);
        public string RecordingState => Recording ? $"记录中，还剩 {RecordingRemaining:0} 秒" : samples.Count > 0 ? $"记录完成：{samples.Count} 条采样，可复制报告" : "尚未开始测试记录";
        private CityBuilderSettings originalSettings, runtimeSettings;
        private readonly List<string> samples = new List<string>(64);
        private float recordingUntil, nextSample, nextRefresh;
        private float fpsSeconds;
        private int fpsFrames;
        private float fps;
        private int handResults;
        private float handRateAt, handRate;
        private string previousPlane, previousInteraction;
        private bool bound;

        public void Bind(CityBuilderDiagnostics owner, HorizontalPlacementController placement)
        {
            if (bound) return;
            bound = true; Owner = owner; Placement = placement;
            originalSettings = owner.Settings;
            if (originalSettings)
            {
                runtimeSettings = Instantiate(originalSettings); runtimeSettings.name = originalSettings.name + " (runtime debug copy)";
                runtimeSettings.hideFlags = HideFlags.DontSave;
                AssignSettings(runtimeSettings);
            }
            ConfigureParameters();
            handRateAt = Time.unscaledTime;
            if (Owner.Hands) handResults = Owner.Hands.SuccessfulResults;
            Log.Add("[启动] Android 运行时调试已接入；不会额外打开相机。");
            Refresh();
        }
        private void OnEnable() => Application.logMessageReceivedThreaded += Log.Capture;
        private void OnDisable()
        {
            Application.logMessageReceivedThreaded -= Log.Capture;
            if (Owner && Owner.Interaction) Owner.Interaction.DebugInputBlocked = false;
        }
        private void OnApplicationPause(bool paused) => Log.Add(paused ? "[生命周期] 应用暂停，后台不保证采样" : "[生命周期] 应用恢复");
        private void AssignSettings(CityBuilderSettings settings)
        {
            Owner.Settings = settings;
            if (Owner.Game) Owner.Game.Settings = settings;
            if (Owner.InputSource) Owner.InputSource.Settings = settings;
            if (Owner.Interaction)
            {
                Owner.Interaction.Settings = settings;
                if (Owner.Interaction.ColorWheel) Owner.Interaction.ColorWheel.Settings = settings;
            }
        }
        private void OnDestroy()
        {
            if (Owner && runtimeSettings && Owner.Settings == runtimeSettings) AssignSettings(originalSettings);
            if (runtimeSettings) BuildingFeedbackGeometry.Dispose(runtimeSettings);
        }
        private void Update()
        {
            if (!bound) return;
            fpsFrames++; fpsSeconds += Time.unscaledDeltaTime;
            if (fpsSeconds >= 1)
            { fps = fpsFrames / fpsSeconds; fpsFrames = 0; fpsSeconds = 0; }
            if (Owner.Hands && Time.unscaledTime - handRateAt >= 1)
            {
                handRate = (Owner.Hands.SuccessfulResults - handResults) / (Time.unscaledTime - handRateAt);
                handResults = Owner.Hands.SuccessfulResults; handRateAt = Time.unscaledTime;
            }
            if (Recording && Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + .5f;
                if (samples.Count < 64) samples.Add(SampleLine());
            }
            if (Recording && Time.unscaledTime >= recordingUntil)
            { Recording = false; Log.Add("[测试] 30 秒记录结束，共 " + samples.Count + " 条采样。"); }
            if (Time.unscaledTime >= nextRefresh)
            { nextRefresh = Time.unscaledTime + .25f; Refresh(); }
        }
        private void Refresh()
        {
            if (!Owner) return;
            string plane = Placement ? Placement.DebugState.ReasonText : "没有找到放置控制器";
            string interaction = Owner.Interaction ? Owner.Interaction.Status : "交互未接入";
            if (plane != previousPlane) { Log.Add("[平面] " + plane); previousPlane = plane; }
            if (interaction != previousInteraction) { Log.Add("[手势] " + interaction); previousInteraction = interaction; }
            Pages[0] = BuildOverview(); Pages[1] = BuildPlane(); Pages[2] = BuildHand();
            Pages[3] = "最近 100 条告警、异常和状态变化（后台也记录）\n\n" + Log.Read();
        }
        public void BeginRecording()
        {
            samples.Clear(); recordingUntil = Time.unscaledTime + 30; nextSample = 0; Recording = true;
            Log.Add("[测试] 开始 30 秒记录。可关闭页面，复现选面或抓取问题后回来复制报告。");
            Notice = "记录已开始；关闭面板后继续测试，30 秒后自动结束。";
        }
        public void ClearStatistics()
        {
            Placement?.DebugState.ResetCounters(); samples.Clear(); Recording = false; Log.Clear();
            Notice = "诊断统计和日志已清空，城市与识别会话保留。"; Refresh();
        }
        public void CancelInteraction()
        {
            if (Owner.Interaction) Owner.Interaction.CancelAll();
            Log.Add("[工具] 取消当前交互并归还抓取物；需要张开手重新激活。");
            Notice = "交互已取消。关闭页面后先张开手，再重新捏合。";
        }
        public void UnlockPlacement()
        {
            if (!Placement || !Placement.IsPlaced) { Notice = "尚未固定位置，无需解除。"; return; }
            CancelInteraction(); Placement.TogglePlacement();
            Notice = "已解除放置；关闭页面后重新扫描并固定。城市数据保留。";
            Log.Add("[工具] 解除放置锁定，重新扫描。");
        }
        public void RestoreDefaults()
        {
            // Restore release first so the start/release invariant cannot clamp the startup value.
            if (runtimeSettings && originalSettings) runtimeSettings.PinchRelease = originalSettings.PinchRelease;
            foreach (var parameter in Parameters) parameter.Set(parameter.Initial);
            CancelInteraction(); Notice = "已恢复本次启动时的参数，未写入项目配置。";
            Log.Add("[参数] 恢复启动值。");
        }
        public void CopyReport(string snapshot = null)
        {
            try { GUIUtility.systemCopyBuffer = snapshot ?? BuildReport(); Notice = "报告已复制，可粘贴到聊天或备忘录。"; }
            catch (Exception ex) { Notice = "复制失败：" + ex.Message + "；请使用保存报告。"; Log.Add("[报告] " + Notice); }
        }
        public void SaveReport(string snapshot = null)
        {
            try
            {
                string directory = Path.Combine(Application.persistentDataPath, "Diagnostics");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "city-debug-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".txt");
                File.WriteAllText(path, snapshot ?? BuildReport(), new UTF8Encoding(false));
                Notice = "已保存：" + Path.GetFileName(path) + "（完整目录见概览）"; Log.Add("[报告] 已保存 " + path);
            }
            catch (Exception ex) { Notice = "保存失败：" + ex.Message; Log.Add("[报告] " + Notice); }
        }
        public void SetSkeleton(bool enabled)
        {
            Owner.ShowSkeleton = enabled;
            Notice = enabled ? "骨架已开启，关闭调试页面后可查看。" : "手部骨架已关闭。";
        }
        public string BuildReport()
        {
            Refresh();
            var text = new StringBuilder("CityBuilder 手机诊断报告\n");
            text.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            text.AppendLine(BuildOverview()).AppendLine("\n--- 平面 ---").AppendLine(BuildPlane());
            text.AppendLine("\n--- 手势 ---").AppendLine(BuildHand()).AppendLine("\n--- 当前临时参数 ---");
            foreach (var parameter in Parameters) text.AppendLine(parameter.Label + ": " + parameter.Display + " (启动 " + parameter.Initial.ToString("0.000") + ")");
            text.AppendLine("\n--- 30 秒测试采样 ---").AppendLine(RecordingState);
            foreach (var sample in samples) text.AppendLine(sample);
            text.AppendLine("\n--- 日志 ---").AppendLine(Log.Read());
            return text.ToString();
        }
        private string BuildOverview()
        {
            var session = Placement ? Placement.Session : null;
            var camera = session && session.Assembly != null ? session.Assembly.Camera : null;
            var classifier = Owner.Recognition ? Owner.Recognition.Classifier : null;
            var text = new StringBuilder();
            text.AppendLine("当前选面：" + (Placement ? Placement.DebugState.ReasonText : "放置控制器缺失"));
            text.AppendLine($"渲染 {fps:0.0} FPS  |  有效手部结果 {handRate:0.0}/秒");
            text.AppendLine("EasyAR 会话：" + (session ? session.State.ToString() : "未接入") + "  |  跟踪：" + TrackingText());
            text.AppendLine($"城市就绪：{(Owner.Game && Owner.Game.Ready ? "是" : "否")}  |  玩法可交互：{(Owner.Game && Owner.Game.InteractionEnabled ? "是" : "否")}");
            text.AppendLine(Owner.Game ? Owner.Game.Diagnostic : "城市控制器缺失");
            text.AppendLine("相机输入：" + (Owner.InputSource ? Owner.InputSource.Status : "未接入"));
            text.AppendLine("MediaPipe：" + (Owner.Hands ? Owner.Hands.Status : "未接入"));
            text.AppendLine("分类：" + (classifier ? classifier.Status : "未接入"));
            if (classifier) text.AppendLine($"分类耗时 {classifier.InferenceMilliseconds:0.0} ms  |  已处理 {classifier.ProcessedCount} 帧");
            if (camera)
            {
                Vector3 up = session.Origin ? session.Origin.transform.up : Vector3.up;
                float down = Mathf.Asin(Mathf.Clamp(-Vector3.Dot(camera.transform.forward, up), -1, 1)) * Mathf.Rad2Deg;
                text.AppendLine($"相机俯视角 {down:0.0}°（正值向下） |  近平面 {camera.nearClipPlane:0.000} m");
                text.AppendLine("相机世界位置：" + camera.transform.position.ToString("F3"));
            }
            text.AppendLine($"内存：托管 {GC.GetTotalMemory(false) / 1048576f:0.0} MB / 系统内存 {SystemInfo.systemMemorySize} MB");
            text.AppendLine($"设备：{SystemInfo.deviceModel}\n系统：{SystemInfo.operatingSystem}\nGPU：{SystemInfo.graphicsDeviceName} / {SystemInfo.graphicsDeviceType}");
            text.AppendLine($"Unity {Application.unityVersion} | 应用 {Application.version} | {Application.identifier}");
            text.AppendLine($"屏幕 {Screen.width}×{Screen.height} / {Screen.orientation} | {Screen.safeArea}");
            text.AppendLine("报告目录：" + Path.Combine(Application.persistentDataPath, "Diagnostics"));
            return text.ToString();
        }
        private string BuildPlane()
        {
            if (!Placement) return "没有找到放置控制器。";
            var d = Placement.DebugState;
            var text = new StringBuilder();
            text.AppendLine("当前原因：" + d.Reason + "\n" + d.ReasonText);
            text.AppendLine($"已固定 {Placement.IsPlaced} | 可固定 {Placement.CanPlace} | 设备质量 {Placement.DebugDeviceQuality}");
            text.AppendLine("相机帧距今：" + Age(Placement.DebugFrameAge) + " | 最后平面查询距今：" + Age(d.LastQueryAt < 0 ? -1 : Time.unscaledTime - d.LastQueryAt));
            text.AppendLine($"查询成功 {d.SuccessfulQueries}/{d.Queries}（{d.SuccessRate:P0}）");
            text.AppendLine($"最近一次查询：SDK 原始 {d.RawHits} 点，应用接受 {d.AcceptedHits} 点");
            text.AppendLine($"全屏 5×5 采样：本次 {d.Rays} 条射线 / {d.QueryMilliseconds:0.00} ms，查询间隔 {Placement.PlaneQueryInterval:0.000} s");
            text.AppendLine($"本次排除：无效 {d.Invalid} / 身后 {d.Behind} / 太近 {d.TooNear} / 太远 {d.TooFar} / 屏幕外 {d.OffScreen}");
            text.AppendLine($"累计排除：无效 {d.TotalInvalid} / 身后 {d.TotalBehind} / 太近 {d.TotalNear} / 太远 {d.TotalFar} / 屏幕外 {d.TotalOffScreen}");
            text.AppendLine("最近原始点距离：" + (float.IsInfinity(d.NearestRawDistance) ? "--" : d.NearestRawDistance.ToString("0.000") + " m"));
            text.AppendLine(d.LastAcceptedAt < 0 ? "尚无有效命中" : $"最后有效命中：{d.SelectedDistance:0.000} m，距今 {Time.unscaledTime - d.LastAcceptedAt:0.00} s\n局部坐标：{d.SelectedPoint:F3}");
            text.AppendLine($"稳定计时 {Placement.DebugStableSeconds:0.000}/{Placement.StableDuration:0.000} s | 重新计时 {d.StableResets} 次（含首次命中）");
            text.AppendLine($"已确认平面保留：剩余 {Placement.DebugRetentionRemaining:0.000} s / 保留时长 {Mathf.Max(.7f, Placement.StablePlaneRetention):0.000} s");
            if (d.AcceptedHits > 0) text.AppendLine($"本次优先候选的屏幕坐标（0～1）：{d.SelectedViewport:F3}，越靠近 (0.5, 0.5) 优先级越高");
            text.AppendLine("最近重新计时：" + d.LastReset);
            text.AppendLine($"最近位置跳变 {d.PositionJump:0.000} m / 高度跳变 {d.HeightJump:0.000} m");
            text.AppendLine($"距离范围 {Placement.MinimumDistance:0.00}～{Placement.MaximumDistance:0.00} m | 稳定命中最大间隔 {Placement.MaximumHitAge:0.000} s | 高度阈值 {Placement.LayerChangeThreshold:0.000} m");
            text.AppendLine("最近放置操作：" + d.LastAttempt + "\n设备打开：" + d.DeviceOpenResult);
            text.AppendLine("\n读数说明：0 个原始点表示本轮全屏采样无命中；同一平面可能被多条射线命中，点数不等于平面数。有原始点但接受为 0，查看排除原因。保留期内显示最后已确认的位置，新候选稳定后才切换。已固定时不再查询。");
            text.AppendLine("建议：有纹理的静止表面、充足光线，缓慢平移手机；空白纸、反光和重复纹理不一定能快速建图。这里无法直接读取 SDK 内部建图失败原因。");
            return text.ToString();
        }
        private string BuildHand()
        {
            var hands = Owner.Hands; var input = Owner.Interaction; var game = Owner.Game;
            var text = new StringBuilder();
            text.AppendLine("交互状态：" + (input ? input.Status : "未接入"));
            text.AppendLine($"手模型就绪 {(hands && hands.ModelReady)} | 有效手 {(hands && hands.Valid)} | 结果距今 {Age(!hands || hands.LastResultTime < 0 ? -1 : Time.unscaledTime - hands.LastResultTime)}");
            if (hands)
            {
                text.AppendLine($"推理 {hands.InferenceMilliseconds:0.0} ms | 成功结果 {hands.SuccessfulResults} | 有效结果频率 {handRate:0.0}/s");
                if (hands.Valid && Owner.Settings)
                {
                    float ratio = RawPinchRatio();
                    text.AppendLine($"当前原始捏合比 {ratio:0.000} | 抓取 < {Owner.Settings.PinchStart:0.000} | 松开 > {Owner.Settings.PinchRelease:0.000}");
                    text.AppendLine($"两指中点 {((hands.ScreenPoints[4] + hands.ScreenPoints[8]) * .5f):F1} | 食指尖 {hands.ScreenPoints[8]:F1}");
                }
            }
            if (input)
            {
                text.AppendLine($"已确认捏合 {input.Gesture.Pinching} | 指向 {input.Gesture.Pointing} | 等待张手 {input.AwaitingOpenHand}");
                text.AppendLine($"候选建筑 ID {input.HoverId} | 抓取确认 {input.DebugConfirmFrames}/{(Owner.Settings ? Owner.Settings.ConfirmFrames : 0)}");
                text.AppendLine($"最近选取检测 {input.DebugPickMode} | 距离 {(input.DebugPickDistance < 0 ? "--" : input.DebugPickDistance.ToString("0.000") + " m")}");
                text.AppendLine("调试面板保护：" + (input.DebugInputBlocked ? "开启，识别继续、建筑交互暂停" : "关闭，允许手势实测"));
            }
            if (game && game.Model != null)
                text.AppendLine($"抓取中 ID {game.Model.DraggingId} | 拼接候选 {(game.Candidate.HasValue ? game.Candidate.Value.ToString() : "无")}\n" + game.Diagnostic);
            text.AppendLine("\n判读：未检测到手先看输入与模型状态；比值未越过抓取阈值则不会捏合；比值满足但候选 ID=0，说明射线/球形检测没有选中可移动建筑。");
            text.AppendLine("喷泉、承托上层或唯一侧向支撑的建筑不可抓取。打开页面默认取消抓取并保护交互，可开启手势实测观察；也可关闭页面后完成 30 秒记录。");
            return text.ToString();
        }
        private string TrackingText()
        {
            var session = Placement ? Placement.Session : null;
            return session && session.TrackingStatus.OnSome ? session.TrackingStatus.Value.ToString() : "--";
        }
        private float RawPinchRatio()
        {
            if (!Owner.Hands || !Owner.Hands.Valid) return 0;
            var points = Owner.Hands.Landmarks;
            float palm = Vector2.Distance(points[0], points[9]);
            return palm > .0001f ? Vector2.Distance(points[4], points[8]) / palm : 0;
        }
        private string SampleLine() => $"t={Time.unscaledTime:0.00}s | tracking={TrackingText()} | plane={(Placement ? Placement.DebugState.Reason.ToString() : "--")} | raw={(Placement ? Placement.DebugState.RawHits : 0)} | accepted={(Placement ? Placement.DebugState.AcceptedHits : 0)} | hold={(Placement ? Placement.DebugRetentionRemaining : 0):0.000}s | queryMs={(Placement ? Placement.DebugState.QueryMilliseconds : 0):0.00} | fps={fps:0.0} | hand={(Owner.Hands && Owner.Hands.Valid)} | ratio={RawPinchRatio():0.000} | hover={(Owner.Interaction ? Owner.Interaction.HoverId : 0)} | drag={(Owner.Game && Owner.Game.Model != null ? Owner.Game.Model.DraggingId : 0)} | blocked={(Owner.Interaction && Owner.Interaction.DebugInputBlocked)}";
        private static string Age(float age) => age < 0 ? "--" : age.ToString("0.000") + " s";
        private void ConfigureParameters()
        {
            if (Placement)
            {
                Add("平面最小距离", "m", .1f, 1, .05f, () => Placement.MinimumDistance, v => Placement.MinimumDistance = v);
                Add("平面稳定等待", "s", .05f, 1, .05f, () => Placement.StableDuration, v => Placement.StableDuration = v);
                Add("稳定命中最大间隔", "s", .05f, .6f, .05f, () => Placement.MaximumHitAge, v => Placement.MaximumHitAge = v);
                Add("稳定平面保留", "s", .7f, 2, .1f, () => Placement.StablePlaneRetention, v => Placement.StablePlaneRetention = Mathf.Max(.7f, v));
            }
            if (runtimeSettings)
            {
                Add("捏合开始阈值", "比例", .1f, .7f, .025f, () => runtimeSettings.PinchStart, v => runtimeSettings.PinchStart = Mathf.Min(v, runtimeSettings.PinchRelease - .02f));
                Add("松开阈值", "比例", .2f, 1.2f, .025f, () => runtimeSettings.PinchRelease, v => runtimeSettings.PinchRelease = Mathf.Max(v, runtimeSettings.PinchStart + .02f));
                Add("抓取球形容差", "m", .005f, .06f, .005f, () => runtimeSettings.GrabRadius, v => runtimeSettings.GrabRadius = v);
                Add("连续确认帧数", "帧", 1, 5, 1, () => runtimeSettings.ConfirmFrames, v => runtimeSettings.ConfirmFrames = Mathf.RoundToInt(v));
                Add("短暂丢手宽限", "s", .05f, .6f, .05f, () => runtimeSettings.LostHandGrace, v => runtimeSettings.LostHandGrace = v);
            }
        }
        private void Add(string label, string unit, float min, float max, float step, Func<float> get, Action<float> set)
        {
            var parameter = new CityDebugParameter { Label = label, Unit = unit, Minimum = min, Maximum = max, Step = step, Get = get, Initial = get() };
            parameter.Set = value => { set(value); Log.Add("[参数] " + label + " = " + get().ToString("0.000") + " " + unit); };
            Parameters.Add(parameter);
        }
    }
}
