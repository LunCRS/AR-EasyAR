using System;
using System.Collections.Generic;
using UnityEngine;

namespace IndependentFeatures.Recognition
{
    public enum ClassifierInputRange { ZeroToOne, ZeroTo255 }

    public struct ClassifierFrame
    {
        public Color32[] Pixels;
        // Borrowed, top-left RGBA bytes; valid only during synchronous inference.
        public byte[] Rgba;
        public long StreamGeneration;
        public string Diagnostics;
        public int Width, Height;
        public bool RowsBottomToTop, VerticallyMirrored;
        public int ClockwiseRotation;
        public long Id;
        public double Timestamp;
    }

    public static class ClassifierPreprocess
    {
        public static string[] Labels(string source)
        {
            var result = new List<string>();
            foreach (string raw in source.TrimStart('\uFEFF').Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                int space = line.IndexOfAny(new[] { ' ', '\t' });
                if (space >= 0 && int.TryParse(line.Substring(0, space), out int index))
                {
                    if (index != result.Count) throw new ArgumentException("Labels must be numbered in model output order.");
                    line = line.Substring(space).Trim();
                }
                if (line.Length == 0) throw new ArgumentException("Empty classifier label.");
                result.Add(line);
            }
            if (result.Count == 0) throw new ArgumentException("Classifier labels are empty.");
            return result.ToArray();
        }

        // NHWC RGB float32. The model profile owns the input range; preview colors stay unchanged.
        // Rotation/vertical correction make camera input upright before the old full-image resize.
        public static void Fill(ClassifierFrame frame, int outputWidth, int outputHeight, float[] input, Color32[] preview = null,
            int gridSize = 1, int tileX = 0, int tileY = 0, ClassifierInputRange inputRange = ClassifierInputRange.ZeroToOne)
        {
            if (frame.Width <= 0 || frame.Height <= 0 ||
                (frame.Rgba != null ? frame.Rgba.Length < frame.Width * frame.Height * 4 :
                    frame.Pixels == null || frame.Pixels.Length < frame.Width * frame.Height) ||
                input.Length != outputWidth * outputHeight * 3 || (preview != null && preview.Length != outputWidth * outputHeight))
                throw new ArgumentException("Invalid classifier frame or tensor buffer.");
            if (frame.ClockwiseRotation != 0 && frame.ClockwiseRotation != 90 && frame.ClockwiseRotation != 180 && frame.ClockwiseRotation != 270)
                throw new ArgumentException("Camera rotation must be a multiple of 90 degrees.");
            if (inputRange != ClassifierInputRange.ZeroToOne && inputRange != ClassifierInputRange.ZeroTo255)
                throw new ArgumentException("Unsupported classifier input range.");
            float scale = inputRange == ClassifierInputRange.ZeroTo255 ? 1f : 1f / 255f;
            for (int y = 0; y < outputHeight; y++)
            for (int x = 0; x < outputWidth; x++)
            {
                float u = (tileX + (x + .5f) / outputWidth) / gridSize;
                float v = (tileY + (y + .5f) / outputHeight) / gridSize;
                float rx = u, ry = v;
                switch (frame.ClockwiseRotation)
                {
                    case 90: rx = v; ry = 1 - u; break;
                    case 180: rx = 1 - u; ry = 1 - v; break;
                    case 270: rx = 1 - v; ry = u; break;
                }
                if (frame.VerticallyMirrored) ry = 1 - ry;
                int sx = Mathf.Clamp((int)(rx * frame.Width), 0, frame.Width - 1);
                int sy = Mathf.Clamp((int)(ry * frame.Height), 0, frame.Height - 1);
                if (frame.RowsBottomToTop) sy = frame.Height - 1 - sy;
                int sourcePixel = sy * frame.Width + sx;
                Color32 color = frame.Rgba == null ? frame.Pixels[sourcePixel] :
                    new Color32(frame.Rgba[sourcePixel * 4], frame.Rgba[sourcePixel * 4 + 1], frame.Rgba[sourcePixel * 4 + 2], 255);
                int pixel = y * outputWidth + x, offset = pixel * 3;
                input[offset] = color.r * scale; input[offset + 1] = color.g * scale; input[offset + 2] = color.b * scale;
                if (preview != null) preview[pixel] = color;
            }
        }
    }
}
