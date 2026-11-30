using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using easyar;
using UnityEngine;

namespace CityBuilder
{
    public sealed class HandInputFrame
    {
        // Borrowed managed texture; valid only for the synchronous FrameReady callback.
        public Texture2D Texture;
        public byte[] Rgba;
        public int Width, Height;
        public long StreamGeneration;
        public double CapturedAt;
        public int RawWidth, RawHeight, ClockwiseRotation;
        public bool DisplayMirrored;
        public bool InferenceMirrored => false;
        public PixelFormat SourceFormat;
        public long FrameId, TimestampMs;
        public double SourceTimestamp;
        public Rect Viewport;
        public Vector2 ScreenOrigin, ScreenX, ScreenY;
        public Vector2 ToScreen(Vector2 upright)
        {
            var raw = FramePixels.UprightToRaw(upright, ClockwiseRotation);
            var p = ScreenOrigin + ScreenX * raw.x + ScreenY * raw.y;
            return new Vector2(Viewport.x + p.x * Viewport.width, Viewport.y + (1f - p.y) * Viewport.height);
        }
    }

    [DefaultExecutionOrder(-100)]
    public sealed class EasyARHandFrameSource : MonoBehaviour
    {
        public ARSession Session;
        public CityBuilderSettings Settings;
        public bool ConsumerReady { get; set; }
        public bool ClassifierConsumerReady { get; set; }
        public bool QrConsumerReady { get; set; }
        public bool AnyConsumerReady => ConsumerReady || ClassifierConsumerReady || QrConsumerReady;
        public bool Available => !paused && Time.unscaledTime - LastFrameTime < .5f && texture;
        public float LastFrameTime { get; private set; } = -100f;
        public string Status { get; private set; } = "Waiting for EasyAR frames";
        public event Action<HandInputFrame> FrameReady;
        public event Action Unavailable;
        private readonly HandInputFrame packet = new HandInputFrame();
        private readonly Stopwatch clock = new Stopwatch();
        private Texture2D texture;
        private byte[] rawBytes, rgba;
        private long lastTimestamp, lastIndex = -1;
        private float nextFrame;
        private bool paused, reportedMissing;
        private long streamGeneration;
        private double lastInputAt = -100;
        private ARAssembly currentAssembly;
        private MotionTrackerFrameSource tracker;

        private void OnEnable()
        {
            clock.Start();
            if (Session) { Session.InputFrameUpdate += Receive; Session.StateChanged += OnSessionState; }
            BindTracker(Session ? Session.GetComponentInChildren<MotionTrackerFrameSource>(true) : null);
        }
        private void OnDisable()
        {
            if (Session) { Session.InputFrameUpdate -= Receive; Session.StateChanged -= OnSessionState; }
            BindTracker(null);
            Invalidate("Input stopped");
            ReleaseBuffers();
        }
        private void OnApplicationPause(bool value)
        {
            paused = value;
            Invalidate(value ? "Input paused" : "Waiting for camera resume");
            if (value) ReleaseBuffers();
            lastIndex = -1; nextFrame = 0;
        }
        private void Update()
        {
            if (!reportedMissing && Time.unscaledTime - LastFrameTime >= .5f)
                Invalidate(paused ? "Input paused" : "No recent camera image");
        }
        private void Invalidate(string reason)
        {
            LastFrameTime = -100f; lastInputAt = -100; Status = reason; lastIndex = -1; nextFrame = 0;
            streamGeneration++;
            if (!reportedMissing) { reportedMissing = true; Unavailable?.Invoke(); }
        }
        private void OnSessionState(ARSession.SessionState state)
        {
            if (state == ARSession.SessionState.None || state == ARSession.SessionState.Broken || state == ARSession.SessionState.Paused)
                Invalidate("EasyAR session interrupted");
        }
        private void BindTracker(MotionTrackerFrameSource next)
        {
            if (tracker == next) return;
            if (tracker) tracker.DeviceClosed -= OnDeviceClosed;
            tracker = next;
            if (tracker) tracker.DeviceClosed += OnDeviceClosed;
        }
        private void OnDeviceClosed() { currentAssembly = null; Invalidate("EasyAR camera closed"); }
        private void Receive(InputFrame frame)
        {
            if (paused || !AnyConsumerReady || !Settings || !Session || Session.Assembly == null ||
                !Session.Assembly.Camera) return;
            double capturedAt = Time.realtimeSinceStartupAsDouble;
            if (currentAssembly != Session.Assembly || capturedAt - lastInputAt >= .5 || frame.index() < lastIndex)
                Invalidate("New or resumed EasyAR image stream");
            currentAssembly = Session.Assembly;
            BindTracker(Session.Assembly.FrameSource as MotionTrackerFrameSource);
            if (Time.unscaledTime < nextFrame || frame.index() == lastIndex) return;
            lastInputAt = capturedAt;
            nextFrame = Time.unscaledTime + 1f / Mathf.Max(1, Settings.HandFramesPerSecond);
            lastIndex = frame.index();
            try
            {
                using (var image = frame.image())
                using (var buffer = image.buffer())
                using (var parameters = frame.cameraParameters())
                {
                    int width = image.width(), height = image.height();
                    int rotation = (parameters.imageOrientation(Session.Assembly.Display.Rotation) % 360 + 360) % 360;
                    float scale = Mathf.Min(1f, (float)Settings.HandImageMaxDimension / Mathf.Max(width, height));
                    int w = Mathf.Max(1, Mathf.RoundToInt(width * scale)), h = Mathf.Max(1, Mathf.RoundToInt(height * scale));
                    if (rotation == 90 || rotation == 270) { int tmp = w; w = h; h = tmp; }
                    if (rawBytes == null || rawBytes.Length != buffer.size()) rawBytes = new byte[buffer.size()];
                    Marshal.Copy(buffer.data(), rawBytes, 0, rawBytes.Length);
                    if (!texture || texture.width != w || texture.height != h)
                    {
                        ReleaseTexture();
                        texture = new Texture2D(w, h, TextureFormat.RGBA32, false, true) { name = "EasyAR hand CPU image" };
                        rgba = new byte[w * h * 4];
                    }
                    FramePixels.Convert(rawBytes, width, height, image.pixelWidth(), image.pixelHeight(),
                        Layout(image.format()), rotation, w, h, rgba);
                    // No GPU readback/upload: MediaPipe reads this CPU backing store synchronously.
                    texture.LoadRawTextureData(rgba);
                    var camera = Session.Assembly.Camera;
                    bool front = parameters.cameraDeviceType() == CameraDeviceType.Front;
                    var flip = front ? Session.HorizontalFlip.FrontCamera : Session.HorizontalFlip.BackCamera;
                    bool renderedFlip = flip != ARSession.ARHorizontalFlipMode.None;
                    bool manualFlip = front ? !renderedFlip : renderedFlip;
                    Func<float, float, Vector2> screen = (x, y) => {
                        var p = parameters.screenCoordinatesFromImageCoordinates(camera.aspect,
                            Session.Assembly.Display.Rotation, true, manualFlip, new Vec2F(x, y));
                        return new Vector2(p.data_0, p.data_1);
                    };
                    packet.ScreenOrigin = screen(0, 0);
                    packet.ScreenX = screen(1, 0) - packet.ScreenOrigin;
                    packet.ScreenY = screen(0, 1) - packet.ScreenOrigin;
                    packet.Texture = texture; packet.RawWidth = width; packet.RawHeight = height;
                    packet.Rgba = rgba; packet.Width = w; packet.Height = h;
                    packet.CapturedAt = capturedAt; packet.StreamGeneration = streamGeneration;
                    packet.ClockwiseRotation = rotation; packet.DisplayMirrored = parameters.imageHorizontalFlip(manualFlip);
                    packet.Viewport = camera.pixelRect; packet.SourceFormat = image.format();
                    packet.FrameId = frame.index(); packet.SourceTimestamp = frame.timestamp();
                    packet.TimestampMs = lastTimestamp = Math.Max(lastTimestamp + 1, clock.ElapsedMilliseconds);
                    LastFrameTime = Time.unscaledTime; reportedMissing = false;
                    Status = $"{width}x{height} {image.format()} -> {w}x{h} RGBA / CW {rotation} / mirror {packet.DisplayMirrored}";
                    FrameReady?.Invoke(packet);
                }
            }
            catch (Exception ex)
            {
                string error = "Image input: " + ex.Message;
                if (Status != error) UnityEngine.Debug.LogError("[CityBuilder] " + error);
                Invalidate(error);
            }
        }
        private static FramePixelLayout Layout(PixelFormat format)
        {
            switch (format)
            {
                case PixelFormat.Gray: return FramePixelLayout.Gray;
                case PixelFormat.RGB888: return FramePixelLayout.RGB;
                case PixelFormat.BGR888: return FramePixelLayout.BGR;
                case PixelFormat.RGBA8888: return FramePixelLayout.RGBA;
                case PixelFormat.BGRA8888: return FramePixelLayout.BGRA;
                case PixelFormat.YUV_NV12: return FramePixelLayout.NV12;
                case PixelFormat.YUV_NV21: return FramePixelLayout.NV21;
                case PixelFormat.YUV_I420: return FramePixelLayout.I420;
                case PixelFormat.YUV_YV12: return FramePixelLayout.YV12;
                default: throw new NotSupportedException("Unsupported EasyAR format: " + format);
            }
        }
        private void ReleaseTexture() { if (texture) Destroy(texture); texture = null; packet.Texture = null; }
        private void ReleaseBuffers() { ReleaseTexture(); rawBytes = null; rgba = null; packet.Rgba = null; }
    }
}
