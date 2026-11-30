using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using ZXing;
using ZXing.Common;

namespace CityBuilder.Editor
{
    public static class CommunityPlaceChecks
    {
        [MenuItem("Tools/City Builder/Community/Generate Place Markers")]
        public static void GenerateMarkers()
        {
            var catalog = CommunityPlaceCatalog.Load();
            Directory.CreateDirectory("Docs/CommunityMarkers");
            foreach (var place in catalog.places)
            {
                var hints = new Dictionary<EncodeHintType, object> { { EncodeHintType.MARGIN, 4 }, { EncodeHintType.ERROR_CORRECTION, ZXing.QrCode.Internal.ErrorCorrectionLevel.M } };
                var matrix = new MultiFormatWriter().encode(place.QrPayload, BarcodeFormat.QR_CODE, 0, 0, hints);
                var output = new StringBuilder();
                output.AppendLine("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"210mm\" height=\"297mm\" viewBox=\"0 0 210 297\">");
                output.AppendLine("<rect width=\"210\" height=\"297\" fill=\"white\"/><g font-family=\"Arial,sans-serif\" fill=\"#152b3a\" text-anchor=\"middle\">");
                output.AppendLine("<text x=\"105\" y=\"13\" font-size=\"7\" font-weight=\"bold\">WILDO · " + Escape(place.code) + "</text>");
                output.AppendLine("<text x=\"105\" y=\"23\" font-size=\"4\">" + Escape(place.name) + " · frame v" + place.coordinateVersion + "</text>");
                float targetY = 250 - place.directionDistance * 1000;
                if (targetY < 35 || targetY > 140) throw new InvalidOperationException("Printable A4 marker requires direction distance 0.11–0.215 m.");
                string y = targetY.ToString("0.###", CultureInfo.InvariantCulture);
                output.AppendLine("<path d=\"M105 230 V" + (targetY + 18).ToString("0.###", CultureInfo.InvariantCulture) + " l-5 8 m5-8 l5 8\" stroke=\"#147f88\" stroke-width=\"2\" fill=\"none\"/>");
                Cross(output, "105", y, "FORWARD +Z", targetY + 13);
                Cross(output, "105", "250", "ORIGIN (0,0,0)", 265);
                output.AppendLine("<text x=\"52\" y=\"150\" font-size=\"4\">Origin to target</text><text x=\"52\" y=\"157\" font-size=\"5\">" + (place.directionDistance * 100).ToString("0.#", CultureInfo.InvariantCulture) + " cm</text>");
                output.AppendLine("<text x=\"159\" y=\"172\" font-size=\"3.5\">SCAN TO SELECT PLACE</text>");
                double module = 66d / matrix.Width;
                output.AppendLine("<g fill=\"black\" shape-rendering=\"crispEdges\">");
                for (int row = 0; row < matrix.Height; row++)
                for (int col = 0; col < matrix.Width; col++)
                    if (matrix[col, row]) output.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "<rect x=\"{0:0.######}\" y=\"{1:0.######}\" width=\"{2:0.######}\" height=\"{2:0.######}\"/>", 126 + col * module, 96 + row * module, module));
                output.AppendLine("</g><text x=\"105\" y=\"279\" font-size=\"3.5\">Print A4 at 100% / Actual size. Fix flat. Do not move or rotate.</text>");
                output.AppendLine("<text x=\"105\" y=\"286\" font-size=\"3\">QR selects a place. Align manually using ORIGIN and FORWARD.</text></g></svg>");
                string path = "Docs/CommunityMarkers/" + place.code;
                File.WriteAllText(path + "-A4.svg", output.ToString(), new UTF8Encoding(false));
                // Separate QR raster for sharing, screen display or reprinting. The SVG is the calibrated physical sheet.
                var pixels = new BarcodeWriterPixelData { Format = BarcodeFormat.QR_CODE,
                    Options = new EncodingOptions { Width = 768, Height = 768, Margin = 4, PureBarcode = true } }.Write(place.QrPayload);
                var texture = new Texture2D(768, 768, TextureFormat.RGBA32, false);
                try
                {
                    var rgba = pixels.Pixels;
                    // PixelData is BGRA; monochrome channels are identical. Unity texture rows are bottom-up.
                    var flipped = new byte[rgba.Length];
                    for (int row = 0; row < 768; row++) Buffer.BlockCopy(rgba, row * 768 * 4, flipped, (767 - row) * 768 * 4, 768 * 4);
                    texture.LoadRawTextureData(flipped); texture.Apply();
                    File.WriteAllBytes(path + "-QR.png", texture.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(texture); }
                File.WriteAllText(path + "-payload.txt", place.QrPayload + Environment.NewLine, new UTF8Encoding(false));
            }
            Debug.Log("[CommunityPlaceChecks] Generated place markers in Docs/CommunityMarkers.");
        }

        private static string Escape(string value) => System.Security.SecurityElement.Escape(value ?? "");
        private static void Cross(StringBuilder output, string x, string y, string caption, float labelY)
        {
            output.AppendLine("<g transform=\"translate(" + x + " " + y + ")\" stroke=\"#152b3a\" fill=\"none\"><circle r=\"7\" stroke-width=\"1\"/><path d=\"M-10 0 H10 M0-10 V10\" stroke-width=\"1\"/></g>");
            output.AppendLine("<text x=\"" + x + "\" y=\"" + labelY.ToString("0.###", CultureInfo.InvariantCulture) + "\" font-size=\"4.5\" font-weight=\"bold\">" + caption + "</text>");
        }

        [MenuItem("Tools/City Builder/Community/Run Place Alignment Checks")]
        public static void Run()
        {
            int assertions = 0;
            Action<bool, string> check = (ok, message) => { assertions++; if (!ok) throw new InvalidOperationException(message); };
            var catalog = CommunityPlaceCatalog.Load();
            check(catalog.places.Length > 0, "At least one configured place.");
            var demo = catalog.places[0];
            check(catalog.TryResolve(demo.QrPayload, out var place, out _) && place.id == demo.id, "Versioned QR resolves to the configured place.");
            check(catalog.TryResolve("demo-01", out _, out _), "Manual code fallback resolves.");
            check(!catalog.TryResolve(demo.QrPayload.Replace("?v=1", "?v=2"), out _, out _), "Old or future coordinate versions are rejected.");
            check(!catalog.TryResolve("https://example.com/" + demo.id, out _, out _), "External URLs are not followed.");
            check(!catalog.TryResolve(demo.QrPayload + "&extra=1", out _, out _), "Unexpected QR parameters are rejected.");
            check(!catalog.TryResolve("wildo://place/../" + demo.id + "?v=1", out _, out _), "Malformed IDs are rejected.");
            var a = new CommunityAlignment(); var b = new CommunityAlignment();
            check(!a.Confirm() && !a.SetDirection(Vector3.forward), "Origin and direction are required before confirming.");
            a.SetOrigin(new Vector3(2, 1, -3));
            check(!a.SetDirection(a.Origin + new Vector3(.01f, 0, 0)), "Direction points under 10 cm are rejected.");
            check(a.SetDirection(a.Origin + Vector3.right * .2f) && a.Confirm(), "Two-point horizontal alignment confirms.");
            b.SetOrigin(new Vector3(-4, .5f, 7)); b.SetDirection(b.Origin + Vector3.back * .2f); b.Confirm();
            Vector3 publicPoint = new Vector3(.2f, .03f, .35f);
            check(Vector3.Distance(a.ToCommunity(a.ToSession(publicPoint)), publicPoint) < .00001f, "Public/session position round-trip.");
            check(Vector3.Distance(b.ToCommunity(b.ToSession(publicPoint)), publicPoint) < .00001f, "Two different device origins retain the same public coordinate.");
            check(Vector3.Distance(a.ToSession(Vector3.forward * .2f), a.Origin + Vector3.right * .2f) < .00001f, "+Z follows the selected forward direction.");
            var before = a.Origin;
            a.Adjust(Vector3.right * .01f, 2);
            check(Mathf.Abs(Vector3.Distance(before, a.Origin) - .01f) < .00001f && !a.Confirmed, "Fine adjustment is one centimetre and requires confirmation.");
            a.Invalidate();
            check(!a.HasOrigin && !a.HasDirection && !a.Confirmed, "Tracking reset invalidates the whole session pose.");
            GenerateMarkers();
            var pixels = new BarcodeWriterPixelData { Format = BarcodeFormat.QR_CODE,
                Options = new EncodingOptions { Width = 512, Height = 512, Margin = 4 } }.Write(demo.QrPayload);
            string decoded = CommunityQrScanner.Decode(pixels.Pixels, pixels.Width, pixels.Height);
            check(decoded == demo.QrPayload, "The runtime RGBA decoder reads the generated QR.");
            var png = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                png.LoadImage(File.ReadAllBytes("Docs/CommunityMarkers/DEMO-01-QR.png"));
                var colors = png.GetPixels32(); var bytes = new byte[colors.Length * 4];
                for (int row = 0; row < png.height; row++)
                for (int col = 0; col < png.width; col++)
                {
                    var pixel = colors[(png.height - row - 1) * png.width + col];
                    int i = (row * png.width + col) * 4;
                    bytes[i] = pixel.r; bytes[i + 1] = pixel.g; bytes[i + 2] = pixel.b; bytes[i + 3] = pixel.a;
                }
                check(CommunityQrScanner.Decode(bytes, png.width, png.height) == demo.QrPayload, "The exported QR PNG is readable after file/texture row conversion.");
            }
            finally { UnityEngine.Object.DestroyImmediate(png); }
            var asset = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            check(asset && asset.Find(demo.calibrationBuildingId) >= 0, "Reference building uses a stable installed ID.");
            check(File.ReadAllText("Docs/CommunityMarkers/DEMO-01-A4.svg").Contains("width=\"210mm\""), "Printable marker has physical A4 dimensions.");
            Debug.Log("[CommunityPlaceChecks] PASS: " + assertions + " assertions (place/version resolution, public coordinates, alignment invalidation, QR round-trip and printable marker).");
        }
    }
}
