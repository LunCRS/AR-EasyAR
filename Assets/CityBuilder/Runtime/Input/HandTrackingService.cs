using System;
using System.Collections;
using System.IO;
using Mediapipe.Tasks.Core;
using Mediapipe.Tasks.Vision.Core;
using Mediapipe.Tasks.Vision.HandLandmarker;
using UnityEngine;
using UnityEngine.Networking;

namespace CityBuilder
{
    public sealed class HandTrackingService : MonoBehaviour
    {
        public EasyARHandFrameSource InputSource;
        public bool Valid { get; private set; }
        public bool ModelReady => task != null && !paused;
        public int SuccessfulResults { get; private set; }
        public Vector3[] Landmarks { get; } = new Vector3[21];
        public Vector3[] WorldLandmarks { get; } = new Vector3[21];
        public bool HasWorldLandmarks { get; private set; }
        public Vector3[] GesturePoints => HasWorldLandmarks ? WorldLandmarks : Landmarks;
        public Vector2[] ScreenPoints { get; } = new Vector2[21];
        public float LastResultTime { get; private set; } = -100f;
        public long Sequence { get; private set; }
        public float InferenceMilliseconds { get; private set; }
        public string Status { get; private set; } = "Loading hand model";
        public event Action ResultUpdated;
        public HandInputFrame LastFrame { get; private set; }
        private HandLandmarker task;
        private HandLandmarkerResult result;
        private byte[] model;
        private Coroutine initialization;
        private static bool nativeReady;
        private bool paused;

        private void OnEnable()
        {
            if (InputSource)
            {
                InputSource.FrameReady += Detect;
                InputSource.Unavailable += Clear;
            }
            BeginInitialization();
        }
        private void BeginInitialization()
        {
            if (!paused && initialization == null && task == null) initialization = StartCoroutine(Initialize());
        }
        private IEnumerator Initialize()
        {
            // Yield once so a synchronous failure cannot leave a stale coroutine handle.
            yield return null;
            Status = "Loading hand_landmarker.bytes";
            if (model == null)
            {
                string path = Path.Combine(Application.streamingAssetsPath, "hand_landmarker.bytes");
                if (!path.Contains("://")) path = new Uri(path).AbsoluteUri;
                using (var request = UnityWebRequest.Get(path))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Fail("Hand model: " + request.error); initialization = null; yield break;
                    }
                    model = request.downloadHandler.data;
                }
            }
            try
            {
                InitializeNative();
                task = HandLandmarker.CreateFromOptions(new HandLandmarkerOptions(
                    new BaseOptions(BaseOptions.Delegate.CPU, modelAssetBuffer: model), runningMode: RunningMode.VIDEO,
                    numHands: 1, minHandDetectionConfidence: .5f, minHandPresenceConfidence: .5f, minTrackingConfidence: .5f));
                result = HandLandmarkerResult.Alloc(1);
                Status = "CPU VIDEO ready / waiting for camera";
                if (InputSource) InputSource.ConsumerReady = true;
            }
            catch (Exception ex) { Fail("MediaPipe initialization: " + ex.Message); }
            initialization = null;
        }
        private static void InitializeNative()
        {
            if (nativeReady) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var info = activity.Call<AndroidJavaObject>("getApplicationInfo"))
            using (var system = new AndroidJavaClass("java.lang.System"))
            {
                string folder = info.Get<string>("nativeLibraryDir");
                foreach (string library in new[] { "libc++_shared.so", "libopencv_java4.so", "libmediapipe_jni.so" })
                    system.CallStatic("load", Path.Combine(folder, library));
            }
#endif
            Mediapipe.Protobuf.SetLogHandler(Mediapipe.Protobuf.DefaultLogHandler);
            Mediapipe.Glog.Initialize("CityBuilder");
            nativeReady = true;
        }
        private void Detect(HandInputFrame frame)
        {
            if (paused || task == null) return;
            try
            {
                float start = Time.realtimeSinceStartup;
                using (var image = new Mediapipe.Image(frame.Texture))
                {
                    bool success = task.TryDetectForVideo(image, frame.TimestampMs, null, ref result);
                    InferenceMilliseconds = (Time.realtimeSinceStartup - start) * 1000;
                    if (!success || result.handLandmarks == null || result.handLandmarks.Count == 0 ||
                        result.handLandmarks[0].landmarks.Count != 21)
                    {
                        Status = "CPU VIDEO running / no hand"; Clear(); return;
                    }
                    var points = result.handLandmarks[0].landmarks;
                    HasWorldLandmarks = result.handWorldLandmarks != null && result.handWorldLandmarks.Count > 0 &&
                        result.handWorldLandmarks[0].landmarks.Count == 21;
                    for (int i = 0; i < 21; i++)
                    {
                        var p = points[i];
                        if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) ||
                            float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z))
                        { Clear(); return; }
                        Landmarks[i] = new Vector3(p.x, p.y, p.z);
                        ScreenPoints[i] = frame.ToScreen(new Vector2(p.x, p.y));
                        if (HasWorldLandmarks)
                        {
                            var world = result.handWorldLandmarks[0].landmarks[i];
                            if (float.IsNaN(world.x) || float.IsNaN(world.y) || float.IsNaN(world.z) ||
                                float.IsInfinity(world.x) || float.IsInfinity(world.y) || float.IsInfinity(world.z))
                            { Clear(); return; }
                            WorldLandmarks[i] = new Vector3(world.x, world.y, world.z);
                        }
                    }
                    // Retain mapping metadata only, never the borrowed packet or image storage.
                    LastFrame = new HandInputFrame { RawWidth = frame.RawWidth, RawHeight = frame.RawHeight,
                        ClockwiseRotation = frame.ClockwiseRotation, DisplayMirrored = frame.DisplayMirrored,
                        SourceFormat = frame.SourceFormat, FrameId = frame.FrameId, TimestampMs = frame.TimestampMs,
                        SourceTimestamp = frame.SourceTimestamp, Viewport = frame.Viewport, ScreenOrigin = frame.ScreenOrigin,
                        ScreenX = frame.ScreenX, ScreenY = frame.ScreenY };
                    LastResultTime = Time.unscaledTime;
                    Valid = true; Sequence++; SuccessfulResults++; Status = "CPU VIDEO / hand tracked"; ResultUpdated?.Invoke();
                }
            }
            catch (Exception ex) { Fail("MediaPipe inference: " + ex.Message); Shutdown(); }
        }
        private void Update()
        {
            float lifetime = InputSource && InputSource.Settings ? InputSource.Settings.LostHandGrace : .2f;
            if (Valid && Time.unscaledTime - LastResultTime > lifetime) Clear();
        }
        public bool IsPalmUpFist(Camera camera, Vector3 worldUp, float minimumAlignment)
        {
            if (!Valid || !HasWorldLandmarks || !camera || LastFrame == null ||
                !HandGestureState.TryGetFistPalmNormal(WorldLandmarks, out Vector3 normal)) return false;
            Vector2 origin = LastFrame.ToScreen(Vector2.zero);
            Vector2 imageX = (LastFrame.ToScreen(Vector2.right) - origin).normalized;
            Vector2 imageY = (LastFrame.ToScreen(Vector2.up) - origin).normalized;
            Vector3 cameraNormal = new Vector3(imageX.x * normal.x + imageY.x * normal.y,
                imageX.y * normal.x + imageY.y * normal.y, normal.z);
            Vector3 worldNormal = camera.transform.TransformDirection(cameraNormal).normalized;
            return Vector3.Dot(worldNormal, worldUp.normalized) >= minimumAlignment;
        }
        private void Fail(string message) { Status = message; Debug.LogError("[CityBuilder] " + message); Clear(); }
        private void Clear()
        {
            Valid = false; HasWorldLandmarks = false; LastFrame = null;
            Array.Clear(WorldLandmarks, 0, WorldLandmarks.Length);
            Array.Clear(Landmarks, 0, Landmarks.Length); Array.Clear(ScreenPoints, 0, ScreenPoints.Length);
            Sequence++; ResultUpdated?.Invoke();
        }
        private void Shutdown()
        {
            if (InputSource) InputSource.ConsumerReady = false;
            if (initialization != null) { StopCoroutine(initialization); initialization = null; }
            if (task != null) { task.Close(); task = null; }
            Clear();
        }
        private void OnApplicationPause(bool value)
        {
            paused = value;
            if (value) { Shutdown(); Status = "Hand tracking paused"; }
            else BeginInitialization();
        }
        private void OnDisable()
        {
            if (InputSource) { InputSource.FrameReady -= Detect; InputSource.Unavailable -= Clear; }
            Shutdown();
        }
    }
}
