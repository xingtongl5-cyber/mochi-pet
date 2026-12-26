using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;
class Playback
{
    [STAThread]
    static int Main(string[] args)
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application();
        if (args.Length > 0)
            Cat.Video(args[0]);
        var cat = new Cat();
        if(args.Length>1 && args[1]=="--export")return cat.Export();
        var screen = new Window { WindowStyle = WindowStyle.None,
                                  AllowsTransparency = true,
                                  Background = Brushes.Transparent,
                                  Width = 180,
                                  Height = 176,
                                  Content = cat,
                                  Topmost = true };
        var stamps = new List<long>();
        cat.Painted = ms => stamps.Add(ms);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        var watch = new Stopwatch();
        int frames = 0;
        byte[] data = new byte[180 * 176 * 4];
        using (var stream = File.Create("dist/run.raw"))
        {
            screen.Loaded += (s, e) =>
            {
                watch.Start();
                timer.Start();
            };
            timer.Tick += (s, e) =>
            {
                int idx = (int)(watch.ElapsedMilliseconds * 25 / 1000);
                if (idx < frames)
                    return;
                if (idx >= 300)
                {
                    timer.Stop();
                    screen.Close();
                    return;
                }
                if (frames <= 76 && idx >= 76)
                    cat.Play(1);
                if (frames <= 128 && idx >= 128)
                    cat.Play(2);
                if (frames <= 172 && idx >= 172)
                    cat.Play(7);
                var im = new RenderTargetBitmap(180, 176, 96, 96, PixelFormats.Pbgra32);
                im.Render(cat);
                im.CopyPixels(data, 720, 0);
                while (frames <= idx)
                {
                    stream.Write(data, 0, data.Length);
                    frames++;
                }
            };
            app.Run(screen);
        }
        var gaps = stamps.Skip(1).Select((value, i) => value - stamps[i]).OrderBy(x => x).ToArray();
        if (gaps.Length < 1)
            return 1;
        Console.WriteLine("paint count {0} / {1} ms, p95 {2}ms, max {3}ms, gaps over 100 ms {4}",
                          stamps.Count, watch.ElapsedMilliseconds, gaps[(int)(.95 * gaps.Length)],
                          gaps.Last(), gaps.Count(x => x > 100));
        return stamps.Count >= 220 && gaps[(int)(.95 * gaps.Length)] <= 70 ? 0 : 2;
    }
}

partial class Cat
{
    // Test-only deterministic rendering of every source frame through the WPF player.
    public int Export()
    {
        int total=0;
        using(var output=File.Create("dist/muse.bgra"))
        {
            var data=new byte[180*180*4];
            for(int i=0;i<8;i++)
            {
                Preview(i);
                var clip=FindClip(pose);
                if(clip==null || clip.Rate!=24)throw new InvalidDataException();
                var seen=new HashSet<int>();
                for(int j=0;j<clip.Count;j++)
                {
                    var layer=new DrawingVisual();
                    using(var dc=layer.RenderOpen())
                    {
                        if(!DrawClip(dc,(j*1000+23)/24))throw new Exception("Missing frame");
                    }
                    if(lastIndex!=j)throw new Exception("Frame index mismatch");
                    var im=new RenderTargetBitmap(180,180,96,96,PixelFormats.Pbgra32);
                    im.Render(layer);
                    im.CopyPixels(data,720,0);
                    int hash=17;
                    for(int k=0;k<data.Length;k+=29)hash=unchecked(hash*31+data[k]);
                    seen.Add(hash);
                    output.Write(data,0,data.Length);total++;
                }
                Console.WriteLine("slot {0}: {1} rendered / {2} distinct",i+1,clip.Count,seen.Count);
                if(seen.Count<12)throw new Exception("No motion");
            }
        }
        return total==552?0:1;
    }
}
