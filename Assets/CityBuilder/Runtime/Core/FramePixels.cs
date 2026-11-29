using System;
using UnityEngine;

namespace CityBuilder
{
    public enum FramePixelLayout { Gray, RGB, BGR, RGBA, BGRA, NV12, NV21, I420, YV12 }

    // Image coordinates always have their origin at the top left. No Unity texture UVs here.
    public static class FramePixels
    {
        public static Vector2 UprightToRaw(Vector2 p, int clockwise)
        {
            switch (clockwise)
            {
                case 90: return new Vector2(p.y, 1f - p.x);
                case 180: return Vector2.one - p;
                case 270: return new Vector2(1f - p.y, p.x);
                default: return p;
            }
        }

        public static Vector2 RawToUpright(Vector2 p, int clockwise)
        {
            switch (clockwise)
            {
                case 90: return new Vector2(1f - p.y, p.x);
                case 180: return Vector2.one - p;
                case 270: return new Vector2(p.y, 1f - p.x);
                default: return p;
            }
        }

        public static void Convert(byte[] source, int width, int height, int stridePixels, int allocatedHeight,
            FramePixelLayout layout, int clockwise, int outputWidth, int outputHeight, byte[] rgba)
        {
            if (width <= 0 || height <= 0 || stridePixels < width || allocatedHeight < height ||
                outputWidth <= 0 || outputHeight <= 0 || rgba.Length != outputWidth * outputHeight * 4 ||
                (clockwise != 0 && clockwise != 90 && clockwise != 180 && clockwise != 270))
                throw new ArgumentException("Invalid frame dimensions or rotation.");
            int plane = checked(stridePixels * allocatedHeight);
            bool yuv = layout >= FramePixelLayout.NV12;
            int channels = layout == FramePixelLayout.Gray ? 1 :
                layout == FramePixelLayout.RGB || layout == FramePixelLayout.BGR ? 3 : 4;
            if (yuv && ((stridePixels | allocatedHeight) & 1) != 0)
                throw new ArgumentException("YUV allocation must be even.");
            if (source.Length < (yuv ? plane + plane / 2 : checked(plane * channels)))
                throw new ArgumentException("Incomplete image buffer.");
            for (int y = 0; y < outputHeight; y++)
            for (int x = 0; x < outputWidth; x++)
            {
                var raw = UprightToRaw(new Vector2((x + .5f) / outputWidth, (y + .5f) / outputHeight), clockwise);
                int sx = Mathf.Clamp((int)(raw.x * width), 0, width - 1);
                int sy = Mathf.Clamp((int)(raw.y * height), 0, height - 1);
                int dest = (y * outputWidth + x) * 4;
                if (yuv)
                {
                    int u, v;
                    if (layout == FramePixelLayout.NV12 || layout == FramePixelLayout.NV21)
                    {
                        int uv = plane + (sy / 2) * stridePixels + (sx / 2) * 2;
                        u = source[uv + (layout == FramePixelLayout.NV12 ? 0 : 1)] - 128;
                        v = source[uv + (layout == FramePixelLayout.NV12 ? 1 : 0)] - 128;
                    }
                    else
                    {
                        int uv = (sy / 2) * (stridePixels / 2) + sx / 2;
                        u = source[plane + uv + (layout == FramePixelLayout.I420 ? 0 : plane / 4)] - 128;
                        v = source[plane + uv + (layout == FramePixelLayout.I420 ? plane / 4 : 0)] - 128;
                    }
                    int luma = Math.Max(0, source[sy * stridePixels + sx] - 16) * 298;
                    rgba[dest] = Clamp((luma + 409 * v + 128) >> 8);
                    rgba[dest + 1] = Clamp((luma - 100 * u - 208 * v + 128) >> 8);
                    rgba[dest + 2] = Clamp((luma + 516 * u + 128) >> 8);
                }
                else
                {
                    int src = (sy * stridePixels + sx) * channels;
                    if (layout == FramePixelLayout.Gray)
                        rgba[dest] = rgba[dest + 1] = rgba[dest + 2] = source[src];
                    else
                    {
                        bool bgr = layout == FramePixelLayout.BGR || layout == FramePixelLayout.BGRA;
                        rgba[dest] = source[src + (bgr ? 2 : 0)];
                        rgba[dest + 1] = source[src + 1];
                        rgba[dest + 2] = source[src + (bgr ? 0 : 2)];
                    }
                }
                rgba[dest + 3] = 255;
            }
        }
        private static byte Clamp(int value) => (byte)Math.Max(0, Math.Min(255, value));
    }
}
