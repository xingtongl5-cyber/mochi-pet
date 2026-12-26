using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Cat
{
    // MCH2 contains numbered MCHI records. Keep only one decoded frame per visible pet.
    sealed class Segment
    {
        public int Rate, Count;
        public long Offset;
        public int Duration { get { return (1000 * Count + Rate - 1) / Rate; } }
    }
    static readonly int[] Slots = { 0, 2, 3, 5, 6, 8, 7, 9 };
    static Dictionary<int, Segment> clips = new Dictionary<int, Segment>();
    static FileStream video;
    public static string BundledPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Mochi.mochipack"); } }
    public static int ClipCount { get { return clips.Count; } }
    public static void LoadAppearance(Options options)
    {
        string path = options.Clip;
        if (string.IsNullOrEmpty(path) && string.IsNullOrEmpty(options.Skin) && File.Exists(BundledPath))
            path = BundledPath;
        if (string.IsNullOrEmpty(options.Skin))
        {
            Video(path);
            SetSkin("");
            return;
        }
        SetSkin(options.Skin);
        Video(path);
    }
    readonly byte[] pixels = new byte[160 * 160 * 4];
    WriteableBitmap surface;
    Segment displayed;
    int lastIndex = -1;
    static Segment FindClip(int pose)
    {
        Segment result;
        clips.TryGetValue(pose == 4 ? 3 : pose, out result);
        return result;
    }
    public static void Video(string path)
    {
        var next = new Dictionary<int, Segment>();
        FileStream stream = null;
        if (!string.IsNullOrEmpty(path))
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            try
            {
                using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
                {
                    int magic = r.ReadInt32();
                    bool pack = magic == 0x3248434d;
                    if (!pack && magic != 0x4948434d) throw new InvalidDataException();
                    int records = pack ? r.ReadInt32() : 1;
                    if (records < 1 || records > Slots.Length) throw new InvalidDataException();
                    for (int i = 0; i < records; i++)
                    {
                        int slot = pack ? r.ReadInt32() : 0;
                        if (slot < 0 || slot >= Slots.Length || (pack && r.ReadInt32() != 0x4948434d))
                            throw new InvalidDataException();
                        var clip = new Segment { Rate = r.ReadInt32(), Count = r.ReadInt32(), Offset = stream.Position };
                        if (clip.Rate < 8 || clip.Rate > 30 || clip.Count < 2 || clip.Count > 180)
                            throw new InvalidDataException();
                        next.Add(Slots[slot], clip);
                        stream.Seek(clip.Count * 102400L, SeekOrigin.Current);
                    }
                    if (stream.Position != stream.Length) throw new InvalidDataException();
                }
            }
            catch { stream.Dispose(); throw; }
        }
        if (video != null) video.Dispose();
        clips = next;
        video = stream;
    }
    bool DrawClip(DrawingContext dc, long elapsed)
    {
        var clip = FindClip(pose);
        if (clip == null) return false;
        int frame = (int)(elapsed * clip.Rate / 1000 % clip.Count);
        if (displayed != clip || lastIndex != frame)
        {
            try
            {
                video.Position = clip.Offset + frame * (long)pixels.Length;
                int done = 0;
                while (done < pixels.Length)
                {
                    int got = video.Read(pixels, done, pixels.Length - done);
                    if (got == 0) throw new EndOfStreamException();
                    done += got;
                }
            }
            catch (IOException) { Video(""); return false; }
            if (surface == null) surface = new WriteableBitmap(160, 160, 96, 96, PixelFormats.Bgra32, null);
            surface.WritePixels(new Int32Rect(0, 0, 160, 160), pixels, 640, 0);
            displayed = clip;
            lastIndex = frame;
        }
        // The Muse takes have a little extra transparent headroom for the jump.
        dc.DrawImage(surface, video.Name.Equals(BundledPath,StringComparison.OrdinalIgnoreCase)
            ? new Rect(0, 0, 180, 180) : new Rect(10, 15, 160, 160));
        return true;
    }
    public void Running(bool value)
    {
        if (value && FindClip(9) != null) Stay(9);
        else if (!value && Hold == 9)
        {
            Hold = 0;
            if (pose == 9) Switch(0, 0);
        }
    }
}
