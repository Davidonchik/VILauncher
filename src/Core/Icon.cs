// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VILauncher.Core
{
    /// <summary>
    /// The launcher's icon, drawn here (no picture in the repository): a dark tile with a
    /// synthwave sun, a palm and "VI". The exe's icon is made from it at build time
    /// (<c>--make-icon</c>), the windows' at start, and the game's window gets the same file.
    /// </summary>
    public static class Icon
    {
        static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        /// <summary>The icon on a 256 x 256 square.</summary>
        public static Drawing Make()
        {            var g = new DrawingGroup();
            var tile = new RectangleGeometry(new Rect(0, 0, 256, 256), 58, 58);
            g.ClipGeometry = tile;
            g.Children.Add(new GeometryDrawing(
                new LinearGradientBrush(C("#2D1145"), C("#0B0D1C"), 90), null, tile));
            // A glow behind the sun.
            g.Children.Add(new GeometryDrawing(
                new RadialGradientBrush(C("#88FF3D9A"), C("#00FF3D9A")), null, new EllipseGeometry(new Point(150, 118), 128, 112)));
            // The sun, cut by the horizon's bands.
            var sunBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                GradientStops = { new GradientStop(C("#FFE27A"), 0), new GradientStop(C("#FF8A3D"), 0.48), new GradientStop(C("#FF3D9A"), 1) },
            };
            Geometry sun = new EllipseGeometry(new Point(150, 112), 80, 80);
            var bands = new GeometryGroup();
            double y = 122, h = 4;
            for (int i = 0; i < 5; i++, y += h + 10, h += 2.5) bands.Children.Add(new RectangleGeometry(new Rect(40, y, 230, h)));
            sun = new CombinedGeometry(GeometryCombineMode.Exclude, sun, bands);
            g.Children.Add(new GeometryDrawing(sunBrush, null, sun));
            // A palm against the sun.
            var palm = new SolidColorBrush(C("#12081F"));
            foreach (var data in new[]
            {
                "M 194,256 C 193,214 189,170 177,121 L 184,119 C 197,168 204,212 207,256 Z",
                "M 180,116 C 200,94 232,92 254,114 C 230,106 206,108 182,122 Z",
                "M 180,116 C 160,94 124,94 106,117 C 130,108 154,110 178,122 Z",
                "M 180,116 C 190,86 214,71 238,73 C 215,81 198,96 184,120 Z",
                "M 180,116 C 168,86 145,73 122,77 C 145,83 162,98 176,120 Z",
                "M 182,118 C 207,121 226,138 232,162 C 217,145 200,132 180,124 Z",
                "M 178,118 C 153,123 136,140 132,164 C 145,147 160,134 180,124 Z",
            })
                g.Children.Add(new GeometryDrawing(palm, null, Geometry.Parse(data)));
            // "VI", with a shadow.
            var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal);
            var text = new FormattedText("VI", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 150, Brushes.White, 1.0);
            var letters = text.BuildGeometry(new Point(14, 62));
            var shadow = letters.Clone();
            shadow.Transform = new TranslateTransform(5, 6);
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0xB0, 0x0A, 0x04, 0x14)), null, shadow));
            g.Children.Add(new GeometryDrawing(
                new LinearGradientBrush(C("#FFFFFF"), C("#FFC4E1"), 90), new Pen(new SolidColorBrush(C("#33000000")), 2), letters));
            g.Freeze();
            return g;
        }

        /// <summary>The launcher's mark everywhere (heading, icons, boot and start screens, the
        /// game's F1 menu): the VI alone (<c>Assets\logo_vi_small.png</c>), no wordmark.</summary>
        public static BitmapSource SmallBrand()
        {
            if (smallBrand != null) return smallBrand;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.UriSource = new Uri("pack://application:,,,/VI-Launcher;component/Assets/logo_vi_small.png", UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            smallBrand = bmp;
            return bmp;
        }
        static BitmapSource smallBrand;

        /// <summary>The launcher's mark on a 256 x 256 square: the VI alone.</summary>
        public static Drawing Mark() => SmallMark();

        /// <summary>The VI alone on a 256 x 256 square (the drawn icon if the picture is missing).</summary>
        public static Drawing SmallMark()
        {
            BitmapSource bmp;
            try { bmp = SmallBrand(); } catch { return Make(); }
            var g = new DrawingGroup();
            var k = Math.Min(256.0 / bmp.PixelWidth, 256.0 / bmp.PixelHeight) * 0.94;
            var (w, h) = (bmp.PixelWidth * k, bmp.PixelHeight * k);
            g.Children.Add(new ImageDrawing(bmp, new Rect((256 - w) / 2, (256 - h) / 2, w, h)));
            g.Freeze();
            return g;
        }

        /// <summary>The heading's mark: the VI itself, no tile under it.</summary>
        public static BitmapSource TopLogo()
        {
            try { return SmallBrand(); } catch { return Render(76); }
        }

        /// <summary>The window's icon: the VI alone, so the taskbar's small size stays clear.</summary>
        public static BitmapSource WindowIcon() => Render(SmallMark(), 256);

        /// <summary>The mark as an .ico for the game's settings menu, made when the launcher is
        /// newer; empty if it cannot be made.</summary>
        public static string MenuFile()
        {
            var path = Path.Combine(Config.Dir, "menu.ico");
            try
            {
                var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (!System.IO.File.Exists(path) || System.IO.File.GetLastWriteTimeUtc(path) < System.IO.File.GetLastWriteTimeUtc(exe))
                    SaveIco(Mark(), path);
            }
            catch { }
            return System.IO.File.Exists(path) ? path : "";
        }

        public static BitmapSource Render(int size) => Render(Mark(), size);

        public static BitmapSource Render(Drawing drawing, int size)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
                dc.DrawDrawing(drawing);
                dc.Pop();
            }
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }

        /// <summary>Writes an .ico holding the icon at the usual sizes, each a PNG; the small
        /// frames wear the VI alone, where the wordmark would be a few pixels.</summary>
        public static void SaveIco(string path) => SaveIco(Mark(), SmallMark(), path);

        public static void SaveIco(Drawing drawing, string path) => SaveIco(drawing, drawing, path);

        static void SaveIco(Drawing large, Drawing small, string path)
        {
            var sizes = new[] { 256, 128, 64, 48, 40, 32, 24, 16 };
            var pngs = new List<byte[]>();
            foreach (var s in sizes)
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(Render(s <= 48 ? small : large, s)));
                using (var ms = new MemoryStream()) { enc.Save(ms); pngs.Add(ms.ToArray()); }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            using (var w = new BinaryWriter(System.IO.File.Create(path)))
            {
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
                var offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] % 256)); w.Write((byte)(sizes[i] % 256)); w.Write((byte)0); w.Write((byte)0);
                    w.Write((ushort)1); w.Write((ushort)32); w.Write(pngs[i].Length); w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (var p in pngs) w.Write(p);
            }
        }

        /// <summary>The icon file the game's window gets (%APPDATA%\VI-Launcher\vi.ico), made when
        /// missing or older than the launcher (the mark changes between builds).</summary>
        public static string File()
        {
            var path = Path.Combine(Config.Dir, "vi.ico");
            try
            {
                var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (!System.IO.File.Exists(path) || System.IO.File.GetLastWriteTimeUtc(path) < System.IO.File.GetLastWriteTimeUtc(exe))
                    SaveIco(path);
            }
            catch { }
            return path;
        }
    }
}
