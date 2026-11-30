using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using ZXing;
using ZXing.Common;

namespace CityBuilder
{
    /// <summary>Uses the existing EasyAR CPU image; never opens a second device camera.</summary>
    public sealed class CommunityQrScanner : MonoBehaviour
    {
        private EasyARHandFrameSource source;
        private Task<string> pending;
        private int generation, taskGeneration;
        private double capturedAt;
        private float nextFrame;
        public bool Scanning { get; private set; }
        public event Action<string> Decoded;
        public string Status { get; private set; } = "QR scanner stopped.";

        public void Bind(EasyARHandFrameSource frameSource)
        {
            if (source) { source.FrameReady -= Receive; source.Unavailable -= Invalidate; source.QrConsumerReady = false; }
            source = frameSource;
            if (source) { source.FrameReady += Receive; source.Unavailable += Invalidate; source.QrConsumerReady = Scanning; }
        }

        public void SetScanning(bool value)
        {
            Scanning = value; generation++;
            if (source) source.QrConsumerReady = value;
            Status = value ? "Point the camera at the WILDO QR code." : "QR scanner stopped.";
        }

        private void Receive(HandInputFrame frame)
        {
            if (!Scanning || pending != null || Time.unscaledTime < nextFrame || frame.Rgba == null) return;
            nextFrame = Time.unscaledTime + .4f;
            Status = "Scanning — keep the printed QR code in view.";
            var owned = (byte[])frame.Rgba.Clone(); // EasyAR's buffer is borrowed and reused after this callback.
            int width = frame.Width, height = frame.Height;
            capturedAt = frame.CapturedAt; taskGeneration = generation;
            pending = Task.Run(() => Decode(owned, width, height));
        }

        public static string Decode(byte[] rgba, int width, int height)
        {
            var reader = new BarcodeReaderGeneric {
                AutoRotate = true,
                Options = new DecodingOptions { TryHarder = true, PossibleFormats = new List<BarcodeFormat> { BarcodeFormat.QR_CODE } }
            };
            return reader.Decode(new RGBLuminanceSource(rgba, width, height, RGBLuminanceSource.BitmapFormat.RGBA32))?.Text;
        }

        private void Update()
        {
            if (!Scanning) return;
            if (!source || !source.Available) Status = "Waiting for the AR camera. You can also enter a place code.";
            if (pending == null || !pending.IsCompleted) return;
            var completed = pending; pending = null;
            if (completed.IsFaulted) { Status = "QR decode failed. Try again or enter the place code."; return; }
            if (completed.IsCanceled || taskGeneration != generation || !source || !source.Available ||
                Time.realtimeSinceStartupAsDouble - capturedAt > 2) return;
            // generation is invalidated by Unavailable whenever the source stream changes.
            if (!string.IsNullOrEmpty(completed.Result)) Decoded?.Invoke(completed.Result);
        }

        private void Invalidate() { generation++; }
        private void OnApplicationPause(bool paused) { if (paused) Invalidate(); }
        private void OnDestroy() { SetScanning(false); Bind(null); }
    }
}
