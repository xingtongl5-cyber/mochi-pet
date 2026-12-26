// Compile the original sheet to the native premultiplied WPF texture format.
using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
class Pack
{
    [STAThread]
    static void Main()
    {
        using (var input = File.OpenRead("mochi.png")) using (var output = File.Create("../dist/atlas.bin"))
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.StreamSource = input;
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = 648;
            b.EndInit();
            var first = new PngBitmapEncoder();
            first.Frames.Add(BitmapFrame.Create(new CroppedBitmap(b, new System.Windows.Int32Rect(0, 0, 216, 216))));
            using (var image = File.Create("../dist/mochi-idle.png")) first.Save(image);
            // Render the same game sprite at a consistent scale for video keyframes.
            var src = new BitmapImage(new Uri(Path.GetFullPath("mochi.png")));
            Directory.CreateDirectory("../dist/Muse");
            for (int i = 0; i < 9; i++)
            {
                var sprite = new CroppedBitmap(src, new System.Windows.Int32Rect(i % 3 * 418, i / 3 * 418, 418, 418));
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.Lime, null, new System.Windows.Rect(0,0,512,512));
                    dc.DrawImage(sprite, new System.Windows.Rect(47,54,418,418));
                }
                var scene = new RenderTargetBitmap(512,512,96,96,PixelFormats.Pbgra32);
                scene.Render(visual);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(scene));
                using (var file = File.Create("../dist/Muse/"+(i==0?"START":"pose-"+i)+".png")) png.Save(file);
            }
            var native = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0);
            for (int i = 0; i < 9; i++)
            {
                var pixels = new byte[216 * 216 * 4];
                native.CopyPixels(new System.Windows.Int32Rect(i % 3 * 216, i / 3 * 216, 216, 216), pixels,
                                  216 * 4, 0);
                output.Write(pixels, 0, pixels.Length);
            }
        }
    }
}
