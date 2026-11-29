using System.Collections;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace IndependentFeatures.Recognition
{
    // Used only in the standalone scene, which has no EasyAR session or hand service.
    public sealed class StandaloneCameraInput : MonoBehaviour
    {
        public ElementClassifierService Classifier;
        public RawImage Preview;
        public RectTransform PreviewArea;
        public string Status { get; private set; } = "Waiting for camera";
        public bool Available => cameraTexture && cameraTexture.isPlaying && cameraTexture.width > 16 && !paused;
        private WebCamTexture cameraTexture;
        private Color32[] pixels;
        private Coroutine starting;
        private bool paused;
        private long frame;
        private int selectedDevice = -1;
        private void OnEnable() => Restart();
        public void Restart()
        {
            StopInput();
            if (isActiveAndEnabled && !paused) starting = StartCoroutine(StartCamera());
        }
        private IEnumerator StartCamera()
        {
            yield return null;
            Status = "Waiting for camera permission";
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                bool answered = false;
                var callback = new PermissionCallbacks();
                callback.PermissionGranted += _ => answered = true;
                callback.PermissionDenied += _ => answered = true;
                callback.PermissionDeniedAndDontAskAgain += _ => answered = true;
                Permission.RequestUserPermission(Permission.Camera, callback);
                while (!answered) yield return null;
            }
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            { Fail("Camera permission denied. Allow it in Android Settings, then restart camera."); starting = null; yield break; }
#else
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam)) yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            { Fail("Camera permission denied"); starting = null; yield break; }
#endif
            var devices = WebCamTexture.devices;
            if (devices.Length == 0) { Fail("No camera found"); starting = null; yield break; }
            if (selectedDevice < 0 || selectedDevice >= devices.Length)
            {
                selectedDevice = 0;
                for (int i = 0; i < devices.Length; i++) if (!devices[i].isFrontFacing) { selectedDevice = i; break; }
            }
            cameraTexture = new WebCamTexture(devices[selectedDevice].name, 640, 480, 30);
            Status = "Starting camera: " + devices[selectedDevice].name;
            cameraTexture.Play();
            float deadline = Time.realtimeSinceStartup + 15;
            while (cameraTexture && cameraTexture.width <= 16 && Time.realtimeSinceStartup < deadline) yield return null;
            if (!Available) { Fail("Camera did not produce an image. Close other camera apps and retry."); ReleaseCamera(); starting = null; yield break; }
            if (Preview) { Preview.texture = cameraTexture; Preview.enabled = true; }
            Status = "Camera ready: " + devices[selectedDevice].name;
            starting = null;
        }
        private void Update()
        {
            if (!Available) return;
            int rotation = (cameraTexture.videoRotationAngle % 360 + 360) % 360;
            bool flip = cameraTexture.videoVerticallyMirrored;
            if (Preview && PreviewArea)
            {
                int w = cameraTexture.width, h = cameraTexture.height;
                float rotatedW = rotation % 180 == 0 ? w : h, rotatedH = rotation % 180 == 0 ? h : w;
                float fit = Mathf.Min(PreviewArea.rect.width / rotatedW, PreviewArea.rect.height / rotatedH);
                Preview.rectTransform.sizeDelta = new Vector2(w * fit, h * fit);
                Preview.rectTransform.localEulerAngles = new Vector3(0, 0, -rotation);
                Preview.uvRect = new Rect(0, flip ? 1 : 0, 1, flip ? -1 : 1);
            }
            if (!cameraTexture.didUpdateThisFrame || !Classifier || !Classifier.WantsFrame) return;
            try
            {
                int count = cameraTexture.width * cameraTexture.height;
                if (pixels == null || pixels.Length != count) pixels = new Color32[count];
                cameraTexture.GetPixels32(pixels);
                Classifier.TryClassify(new ClassifierFrame {
                    Pixels = pixels, Width = cameraTexture.width, Height = cameraTexture.height,
                    RowsBottomToTop = true, ClockwiseRotation = rotation, VerticallyMirrored = flip,
                    Id = ++frame, Timestamp = Time.realtimeSinceStartupAsDouble
                });
                Status = $"Camera {cameraTexture.width}x{cameraTexture.height} / CW {rotation} / vertical flip {flip}";
            }
            catch (System.Exception ex) { Fail("Camera read failed: " + ex.Message); ReleaseCamera(); }
        }
        public void CycleCamera()
        {
            var devices = WebCamTexture.devices;
            if (devices.Length == 0) { Restart(); return; }
            selectedDevice = (selectedDevice + 1) % devices.Length; Restart();
        }
        private void Fail(string reason) { Status = reason; if (Classifier) Classifier.ReportInputUnavailable(reason); Debug.LogWarning("[IndependentFeatures] " + reason); }
        public void StopInput()
        {
            if (starting != null) { StopCoroutine(starting); starting = null; }
            ReleaseCamera(); pixels = null;
            if (Classifier) Classifier.ReportInputUnavailable("Camera stopped");
        }
        private void ReleaseCamera()
        {
            if (Preview) { Preview.texture = null; Preview.enabled = false; }
            if (!cameraTexture) return;
            cameraTexture.Stop(); Destroy(cameraTexture); cameraTexture = null;
        }
        private void OnApplicationPause(bool value)
        {
            paused = value;
            if (value) { StopInput(); Status = "Camera paused"; }
            else Restart();
        }
        private void OnDisable() => StopInput();
    }
}
