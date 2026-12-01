// <copyright file="PresetIcons.cs" company="AAllard">License: http://www.gnu.org/licenses/gpl.html GPL version 3.</copyright>

namespace FileConverterExtension
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Drawing.Text;

    /// <summary>
    /// Menu icons for presets, by kind of output (image, video, audio, animation, PDF, combine), drawn from the Windows
    /// icon font so they stay sharp at any display scale. Disabled presets get a dimmed icon.
    /// </summary>
    internal static class PresetIcons
    {
        private static readonly string[] IconFonts = { "Segoe Fluent Icons", "Segoe MDL2 Assets" };
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();

        private enum Kind
        {
            Image,
            Animation,
            Video,
            Audio,
            Pdf,
            Combine,
            Other,
        }

        public static Bitmap Get(PresetReference preset, bool enabled, Size size)
        {
            Kind kind = preset.CombinesFiles ? Kind.Combine : GetKind(preset.OutputType);
            string key = $"{kind}|{enabled}|{size.Width}x{size.Height}";
            lock (Cache)
            {
                if (!Cache.TryGetValue(key, out Bitmap bitmap))
                {
                    bitmap = Draw(kind, enabled, size);
                    Cache[key] = bitmap;
                }

                // Each menu item gets its own copy: Explorer disposes menus and may build them on other threads.
                return (Bitmap)bitmap.Clone();
            }
        }

        private static Kind GetKind(string outputType)
        {
            switch (outputType)
            {
                case "Avif":
                case "Bmp":
                case "Ico":
                case "Jpg":
                case "Png":
                case "Tiff":
                case "Webp":
                    return Kind.Image;

                case "Gif":
                case "AnimatedWebp":
                    return Kind.Animation;

                case "Avi":
                case "Mkv":
                case "Mp4":
                case "Ogv":
                case "Webm":
                    return Kind.Video;

                case "Aac":
                case "Flac":
                case "Mp3":
                case "Ogg":
                case "Wav":
                    return Kind.Audio;

                case "Pdf":
                    return Kind.Pdf;

                default:
                    return Kind.Other;
            }
        }

        private static Bitmap Draw(Kind kind, bool enabled, Size size)
        {
            // Glyphs of the Windows icon font, and a color per kind of output (readable on light and dark menus).
            char glyph;
            Color color;
            switch (kind)
            {
                case Kind.Image:
                    glyph = ''; // Photo
                    color = Color.FromArgb(0x2E, 0xA0, 0x43);
                    break;
                case Kind.Animation:
                    glyph = ''; // Slideshow
                    color = Color.FromArgb(0xD0, 0x6A, 0x00);
                    break;
                case Kind.Video:
                    glyph = ''; // Video
                    color = Color.FromArgb(0x88, 0x5B, 0xD8);
                    break;
                case Kind.Audio:
                    glyph = ''; // MusicNote
                    color = Color.FromArgb(0xE0, 0x3E, 0x8A);
                    break;
                case Kind.Pdf:
                    glyph = ''; // PDF
                    color = Color.FromArgb(0xD9, 0x3A, 0x2E);
                    break;
                case Kind.Combine:
                    glyph = ''; // Stacked pages
                    color = Color.FromArgb(0xD9, 0x3A, 0x2E);
                    break;
                default:
                    glyph = ''; // Document
                    color = Color.FromArgb(0x60, 0x7D, 0x8B);
                    break;
            }

            if (!enabled)
            {
                color = Color.FromArgb(0x70, 0x8A, 0x8A, 0x8A);
            }

            var bitmap = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Font font = CreateFont(size.Height))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                graphics.Clear(Color.Transparent);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString(glyph.ToString(), font, brush, new RectangleF(0, 0, size.Width, size.Height), format);
            }

            return bitmap;
        }

        private static Font CreateFont(int pixelHeight)
        {
            foreach (string name in IconFonts)
            {
                try
                {
                    using (var family = new FontFamily(name))
                    {
                        return new Font(family, pixelHeight * 0.9f, GraphicsUnit.Pixel);
                    }
                }
                catch (ArgumentException)
                {
                    // Font not installed (Segoe Fluent Icons is Windows 11 only): try the next one.
                }
            }

            return new Font(SystemFonts.MenuFont.FontFamily, pixelHeight * 0.8f, GraphicsUnit.Pixel);
        }
    }
}
