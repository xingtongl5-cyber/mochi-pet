using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
partial class Cat : FrameworkElement
{
    static BitmapSource[] art = new BitmapSource[9];
    static BitmapSource sheet;
    static int[] rows = { 0, 0, 3, 8, 7, 6, 4, 0, 3 };
    static int[] counts = { 6, 8, 8, 4, 5, 8, 6, 6, 6 };
    public static void SetSkin(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            crops.Clear();
            sheet = null;
            return;
        }
        if (!System.IO.Path.IsPathRooted(path) || path.StartsWith(@"\") ||
            new System.IO.FileInfo(path).Length > 16777216)
            throw new Exception();
        using (var file = System.IO.File.OpenRead(path))
        {
            var decoder =
                BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var f = decoder.Frames[0];
            if (f.PixelWidth != 1536 || (f.PixelHeight != 1872 && f.PixelHeight != 2288))
                throw new Exception();
            var copy = new WriteableBitmap(f);
            copy.Freeze();
            crops.Clear();
            sheet = copy;
        }
    }
    public static BitmapSource Frame(int i, int tick = 0)
    {
        if (sheet != null)
        {
            int row = rows[i];
            int col = i == 1 ? 2 : tick / 4 % counts[row];
            return new CroppedBitmap(sheet, new Int32Rect(col * 192, row * 208, 192, 208));
        }
        if (art[i] == null)
        {
            using (var stream = typeof(Cat).Assembly.GetManifestResourceStream("atlas.bin"))
            {
                int size = 216 * 216 * 4;
                stream.Position = i * size;
                byte[] pixels = new System.IO.BinaryReader(stream).ReadBytes(size);
                var b = BitmapSource.Create(216, 216, 96, 96, PixelFormats.Pbgra32, null, pixels, 864);
                b.Freeze();
                art[i] = b;
            }
        }
        return art[i];
    }
}
