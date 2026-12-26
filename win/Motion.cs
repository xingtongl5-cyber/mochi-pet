using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
partial class Cat
{
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render);
    int pose;
    public int Hold;
    public bool Eco;
    public bool FlipX;
    public string Accessory = "none";
    public double BeatBounce;
    double squashX = 1.0, squashY = 1.0;
    public void PulseSquash(double sx = 1.12, double sy = 0.88)
    {
        squashX = sx;
        squashY = sy;
        InvalidateVisual();
    }
    long until, start;
    int previous;
    long transition = -1000;
    public Action<long> Painted = null;
    public void Stop()
    {
        timer.Stop();
        surface = null;
        displayed = null;
        lastIndex = -1;
    }
    public Cat()
    {
        Width = 180;
        Height = 176;
        VerticalAlignment = VerticalAlignment.Bottom;
        Cursor = System.Windows.Input.Cursors.Hand;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
        timer.Interval = TimeSpan.FromMilliseconds(20);
        timer.Tick += (s, e) =>
        {
            bool squashing = Math.Abs(squashX - 1.0) > 0.005 || Math.Abs(squashY - 1.0) > 0.005;
            if (squashing)
            {
                squashX += (1.0 - squashX) * 0.24;
                squashY += (1.0 - squashY) * 0.24;
                if (Math.Abs(squashX - 1.0) <= 0.005) squashX = 1.0;
                if (Math.Abs(squashY - 1.0) <= 0.005) squashY = 1.0;
            }
            if (until > 0 && watch.ElapsedMilliseconds >= until)
                Switch(Hold, 0);
            var clip = FindClip(pose);
            int interval = clip!=null ? 13 :
                Eco && pose == 0 && !squashing && watch.ElapsedMilliseconds - start > 400 ? 58 : 20;
            if (timer.Interval.TotalMilliseconds != interval)
                timer.Interval = TimeSpan.FromMilliseconds(interval);
            if(!squashing && clip!=null && displayed==clip && lastIndex==(watch.ElapsedMilliseconds-start)*clip.Rate/1000%clip.Count)
                return;
            InvalidateVisual();
        };
        IsVisibleChanged += (s, e) =>
        {
            if (IsVisible)
                timer.Start();
            else
                timer.Stop();
        };
        Loaded += (s, e) =>
        {
            if (IsVisible)
                timer.Start();
        };
        Unloaded += (s, e) => timer.Stop();
    }
    void Switch(int n, int duration)
    {
        long now = watch.ElapsedMilliseconds;
        if (timer.Interval.TotalMilliseconds != 20)
            timer.Interval = TimeSpan.FromMilliseconds(20);
        previous = pose == 9 ? 0 : pose;
        pose = n;
        transition = start = now;
        var clip = FindClip(n);
        until = duration == 0 ? 0 : now + (clip == null ? duration : clip.Duration);
        if (video != null || sheet != null)
            transition = -1000;
        InvalidateVisual();
    }
    public void Stay(int n)
    {
        Hold = n;
        Switch(n, 0);
    }
    public void Play(int mood)
    {
        if (mood == 0)
            return;
        Switch(new[] { 1, 2, 6, 2, 4, 7, 5, 8, 3 }[mood],
               new[] { 150, 1800, 1500, 1800, 2300, 5400, 2800, 3100, 2500 }[mood]);
    }
    static int[][] times = { new[] { 280, 110, 110, 140, 140, 320 },
                             new[] { 120, 120, 120, 120, 120, 120, 120, 220 },
                             new[] { 120, 120, 120, 120, 120, 120, 120, 220 },
                             new[] { 140, 140, 140, 280 },
                             new[] { 140, 140, 140, 140, 280 },
                             new[] { 140, 140, 140, 140, 140, 140, 140, 240 },
                             new[] { 150, 150, 150, 150, 150, 260 },
                             new[] { 120, 120, 120, 120, 120, 220 },
                             new[] { 150, 150, 150, 150, 150, 280 } };
    static int Column(int row, long ms)
    {
        var a = times[row];
        int period = 0;
        foreach (int n in a)
            period += n;
        int at = (int)(ms % period), i = 0;
        while (at >= a[i])
            at -= a[i++];
        return i;
    }
    static Dictionary<int, BitmapSource> crops = new Dictionary<int, BitmapSource>();
    static BitmapSource Slice(int row, long clock)
    {
        int col = Column(row, clock), key = row * 8 + col;
        BitmapSource frame;
        if (!crops.TryGetValue(key, out frame))
        {
            frame = new CroppedBitmap(sheet, new Int32Rect(col * 192, row * 208, 192, 208));
            frame.Freeze();
            crops[key] = frame;
        }
        return frame;
    }
    protected override void OnRender(DrawingContext d)
    {
        long now = watch.ElapsedMilliseconds;
        if (Painted != null)
            Painted(now);
        double t = now * .001, age = (now - start) * .001;
        bool bounced = BeatBounce > 0.1;
        bool transformed = FlipX || Math.Abs(squashX - 1.0) > 0.002 || Math.Abs(squashY - 1.0) > 0.002;
        if (bounced)
            d.PushTransform(new TranslateTransform(0, -BeatBounce));
        if (transformed)
            d.PushTransform(new ScaleTransform((FlipX ? -1.0 : 1.0) * squashX, squashY, 90, 170));
        try
        {
            if (DrawClip(d, now - start))
            {
                DrawAccessory(d, t);
                return;
            }
            if (pose == 9)
                pose = Hold = 0;
            if (sheet != null)
            {
                d.DrawImage(Slice(rows[pose], now - start), new Rect(13, 10, 154, 166));
                DrawAccessory(d, t);
                return;
            }
            // Cut at the top of a short anticipation hop. Two faces must never be visible together.
            double progress = Math.Min(1, (now - transition) / 240.0);
            double hop = progress * (1 - progress) * 4;
            d.PushTransform(new TranslateTransform(0, -hop * 7));
            Draw(d, progress < .42 ? previous : pose, t, age);
            d.Pop();
            DrawAccessory(d, t);
        }
        finally
        {
            if (transformed)
                d.Pop();
            if (bounced)
                d.Pop();
        }
    }
    static readonly Geometry starPin = Shape("M116,22 L119,29 L127,30 L121,35 L123,43 L116,39 L109,43 L111,35 L105,30 L113,29 Z");
    static readonly Geometry heartPin = Shape("M116,38 C108,32 104,26 108,22 C111,19 115,21 116,24 C117,21 121,19 124,22 C128,26 124,32 116,38 Z");
    static readonly Geometry crownPin = Shape("M76,28 L79,16 L86,23 L91,13 L96,23 L103,16 L106,28 Z");
    static readonly Geometry bowLeft = Shape("M113,29 L102,22 L101,35 Z");
    static readonly Geometry bowRight = Shape("M117,29 L128,22 L129,35 Z");
    static readonly Pen accStroke = CreateAccPen();
    static Pen CreateAccPen()
    {
        var p = new Pen(new SolidColorBrush(Color.FromArgb(190, 90, 52, 28)), 1.3) {
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        return p;
    }
    void DrawAccessory(DrawingContext d, double t)
    {
        if (string.IsNullOrEmpty(Accessory) || Accessory == "none")
            return;
        double bob = Math.Sin(t * 2.6) * 1.4;
        d.PushTransform(new TranslateTransform(0, bob));
        switch (Accessory)
        {
        case "star":
            d.DrawGeometry(Brushes.Gold, accStroke, starPin);
            break;
        case "heart":
            d.DrawGeometry(Brushes.HotPink, accStroke, heartPin);
            break;
        case "crown":
            d.DrawGeometry(Brushes.Gold, accStroke, crownPin);
            d.DrawEllipse(Brushes.Crimson, null, new Point(91, 23), 2.2, 2.2);
            break;
        case "ribbon":
            d.DrawGeometry(Brushes.Coral, accStroke, bowLeft);
            d.DrawGeometry(Brushes.Coral, accStroke, bowRight);
            d.DrawEllipse(Brushes.Gold, accStroke, new Point(115, 29), 3.4, 3.4);
            break;
        }
        d.Pop();
    }
}
partial class Cat
{
    // Local joint coordinates expressed in the 418-unit design cell.
    static Geometry Shape(string path)
    {
        var g = Geometry.Parse(path);
        g.Freeze();
        return g;
    }
    static readonly Geometry tail = Shape("M30,234 L103,233 Q139,223 151,258 L126,296 L140,358 L28,365 Z");
    static readonly Geometry torso =
        Shape("M0,225 L418,225 L418,418 L0,418 Z M0,225 L0,365 L135,365 L123,293 L145,257 L110,225 Z");
    static readonly Geometry head =
        Shape("M0,0 L418,0 L418,232 L250,230 L223,218 L193,227 L145,235 L0,229 Z");
    static readonly Geometry paw = Shape("M274,196 L302,161 L358,144 L370,234 L327,261 L303,246 Z");
    static readonly Geometry waveBase =
        Shape("M0,0 L418,0 L418,418 L0,418 Z M289,206 L318,165 L359,150 L371,233 L325,254 L311,240 Z");
    static void Layer(DrawingContext d, int n, Geometry shape, double rotation, double x, double y,
                      double rise = 0)
    {
        d.PushTransform(new TranslateTransform(0, -rise));
        d.PushTransform(new RotateTransform(rotation, x, y));
        d.PushClip(shape);
        d.DrawImage(Frame(n), new Rect(0, 0, 418, 418));
        d.Pop();
        d.Pop();
        d.Pop();
    }
    void Draw(DrawingContext d, int n, double t, double age)
    {
        double breath = Math.Sin(t * 2.55), lean = Math.Sin(t * 1.73), bob = 0;
        if (n == 6)
        {
            double phase = (Math.Max(0, age - .10) % .66) / .66;
            bob = 4 * phase * (1 - phase) * 47;
        }
        d.PushTransform(new TranslateTransform(13, 20));
        d.PushTransform(new ScaleTransform(154.0 / 418, 154.0 / 418));
        d.PushTransform(new TranslateTransform(0, -bob));
        if (n == 0)
        {
            Layer(d, 0, tail, 8 + 9 * Math.Sin(t * 3.6), 144, 310);
            Layer(d, 0, torso, lean * .9, 205, 396);
            double cycle = t % 8.9;
            int eyes =
                cycle > 1.6 && cycle < 1.76 || cycle > 5.7 && cycle < 5.86 || cycle > 6.01 && cycle < 6.14
                    ? 1
                    : 0;
            Layer(d, eyes, head, lean * 2.3 + Math.Sin(t * .74) * 1.8, 213, 218, 3 * breath);
        }
        else
        {
            double angle = n == 8   ? 3 * Math.Sin(t * 9)
                           : n == 4 ? 2.6 * Math.Sin(t * 6)
                           : n == 7 ? 1.6 * breath
                                    : lean * 2.5;
            d.PushTransform(new RotateTransform(angle, 211, 380));
            if (n == 2)
            {
                Layer(d, n, waveBase, 0, 0, 0);
                Layer(d, n, paw, Math.Sin(age * 13) * 10, 305, 237);
            }
            else
                d.DrawImage(Frame(n), new Rect(0, 0, 418, 418));
            d.Pop();
            if (n == 7 || n == 6 || n == 5 || n == 8 || n == 4)
            {
                for (int j = 0; j < 3; j++)
                {
                    double f = (t * .65 + j / 3.0) % 1;
                    double x = 340 + 26 * Math.Sin(5 * f + j), y = 210 - 180 * f;
                    double size = Math.Sin(f * Math.PI) * 10;
                    d.DrawEllipse(n == 5 ? Brushes.LightCoral : Brushes.Goldenrod, null, new Point(x, y),
                                  size * .38, size);
                    d.DrawEllipse(Brushes.PeachPuff, null, new Point(x, y), size, size * .33);
                }
            }
        }
        d.Pop();
        d.Pop();
        d.Pop();
    }
}
