using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

enum HitZone
{
    Head,
    Cheek,
    Body,
    Tail
}

partial class Pet
{
    [StructLayout(LayoutKind.Sequential)]
    struct WinRect
    {
        public int Left, Top, Right, Bottom;
    }
    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr hwnd, int index, int style);
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out WinRect rect);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    sealed class Particle
    {
        public FrameworkElement Visual;
        public double X, Y, Vx, Vy, Life, MaxLife;
    }

    Canvas fxLayer;
    Border quickBar;
    DispatcherTimer fxTimer;
    DispatcherTimer physicsTimer;
    DispatcherTimer quickHideTimer;
    readonly List<Particle> particles = new List<Particle>();

    // VPet-style continuous petting stroke detector (no button hold needed).
    int waveCount;
    bool? waveLeft;
    bool? waveHead;
    DateTime lastWaveAt = DateTime.MinValue;
    DateTime lastRubReward = DateTime.MinValue;

    // Physics / edge hide / autonomous patrol / window-top sitting / music dance state.
    double fallVy, fallVx;
    bool falling;
    int sideHidden; // -1 = tucked left, 0 = normal, +1 = tucked right
    bool peeking;
    bool clickThrough;
    bool draggingPet;
    double dragPrevX, dragPrevY, dragLastVx, dragLastVy;
    DateTime dragPrevTime = DateTime.MinValue;
    int nextPatrolTick = 50;
    double patrolTargetX;
    bool patrolling;
    IntPtr dockedHwnd = IntPtr.Zero;
    double dockOffsetX;
    AudioMeter audioMeter = new AudioMeter();
    int musicStreak;
    int lastMusicAnimTick = -20;
    int activeInputStreak;
    int lastWorkCheerTick = -600;
    System.Windows.Forms.ToolStripMenuItem trayThroughItem;
    System.Windows.Forms.ToolStripMenuItem trayShowItem;
    bool hotkeysBound;

    public static bool ComputeWindowSnap(Rect winRect, Rect workArea, double petLeft, double petTop,
                                         double petWidth, double petHeight, out double snapTop)
    {
        snapTop = 0;
        if (winRect.Width < 180 || winRect.Height < 120)
            return false;
        // Do not snap onto maximized windows touching the top of the screen.
        if (winRect.Top < workArea.Top + 60)
            return false;
        double petCenterX = petLeft + petWidth * 0.5;
        if (petCenterX < winRect.Left + 24 || petCenterX > winRect.Right - 24)
            return false;
        double petFootY = petTop + petHeight;
        if (Math.Abs(petFootY - winRect.Top) > 58)
            return false;
        snapTop = winRect.Top - petHeight + 12;
        return snapTop >= workArea.Top - 80;
    }

    Rect GetDpiRect(IntPtr hwnd)
    {
        WinRect raw;
        if (!GetWindowRect(hwnd, out raw))
            return Rect.Empty;
        var source = PresentationSource.FromVisual(this);
        double sx = source != null && source.CompositionTarget != null
                        ? source.CompositionTarget.TransformFromDevice.M11
                        : 1.0;
        double sy = source != null && source.CompositionTarget != null
                        ? source.CompositionTarget.TransformFromDevice.M22
                        : 1.0;
        return new Rect(raw.Left * sx, raw.Top * sy, Math.Max(0, (raw.Right - raw.Left) * sx),
                        Math.Max(0, (raw.Bottom - raw.Top) * sy));
    }

    bool TryDockToForeground()
    {
        if (!o.WindowSnap)
            return false;
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || !IsWindowVisible(fg) || IsIconic(fg))
            return false;
        uint pid;
        GetWindowThreadProcessId(fg, out pid);
        if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id)
            return false;
        var winRect = GetDpiRect(fg);
        if (winRect.IsEmpty)
            return false;
        double snapTop;
        if (!ComputeWindowSnap(winRect, SystemParameters.WorkArea, Left, Top, Width, Height, out snapTop))
            return false;
        dockedHwnd = fg;
        dockOffsetX = Math.Max(12, Math.Min(winRect.Width - Width - 12, Left - winRect.Left));
        Left = winRect.Left + dockOffsetX;
        Top = snapTop;
        cat.Play(1);
        SpawnEffect("坐上窗口顶边!", false);
        Say("找到个好位置，我就坐在这个窗口上面陪你～");
        return true;
    }

    void StepWindowDock()
    {
        if (dockedHwnd == IntPtr.Zero)
            return;
        if (!o.WindowSnap || !IsWindowVisible(dockedHwnd) || IsIconic(dockedHwnd))
        {
            dockedHwnd = IntPtr.Zero;
            StartGravityFall();
            return;
        }
        var winRect = GetDpiRect(dockedHwnd);
        var area = SystemParameters.WorkArea;
        if (winRect.IsEmpty || winRect.Top < area.Top + 40)
        {
            dockedHwnd = IntPtr.Zero;
            StartGravityFall();
            return;
        }
        Left = Math.Max(area.Left - 40, Math.Min(area.Right - Width + 40, winRect.Left + dockOffsetX));
        Top = winRect.Top - Height + 12;
    }

    void StartGravityFall(double initVx = 0, double initVy = 1.5)
    {
        var area = SystemParameters.WorkArea;
        double floorTop = area.Bottom - Height - 10;
        if (o.Gravity && (Top < floorTop - 16 || Math.Abs(initVx) > 2.5 || initVy < -2.0))
        {
            falling = true;
            fallVx = Math.Max(-22, Math.Min(22, initVx));
            fallVy = Math.Max(-22, Math.Min(16, initVy));
            cat.Play(2);
            if (initVy < -6 || Top < area.Top + 120)
                Say(Pick("哇啊飞起来啦——", "呼呼～高空跳伞开始！"));
            physicsTimer.Start();
        }
    }

    void CheckMusicAndWork()
    {
        if (!IsVisible)
            return;
        // 1. WASAPI playback peak detector for music rhythm dance (no mic/recording).
        if (o.MusicDance && !chasing && !falling && !running && !agentRunning && !busy && !Quiet && dialog == null)
        {
            float peak = audioMeter.Peak();
            if (peak > 0.06f)
            {
                musicStreak++;
                if (musicStreak >= 2)
                {
                    cat.BeatBounce = (ticks % 2 == 0) ? Math.Min(8.0, 2.5 + peak * 9.0) : 0;
                    cat.InvalidateVisual();
                    if (ticks - lastMusicAnimTick >= 6)
                    {
                        lastMusicAnimTick = ticks;
                        cat.Play(2);
                        SpawnMusicNotes();
                    }
                }
            }
            else
            {
                if (cat.BeatBounce > 0)
                {
                    cat.BeatBounce = 0;
                    cat.InvalidateVisual();
                }
                musicStreak = 0;
            }
        }
        else if (cat.BeatBounce > 0)
        {
            cat.BeatBounce = 0;
            cat.InvalidateVisual();
            musicStreak = 0;
        }

        // 2. Zero-hook work activity rhythm cheer via GetLastInputInfo (never reads any key).
        if (o.WorkBuddy && !Quiet && !away && dialog == null && ttl == 0)
        {
            if (IdleSeconds() <= 4)
                activeInputStreak++;
            else
                activeInputStreak = 0;
            if (activeInputStreak >= 60 && ticks - lastWorkCheerTick >= 600)
            {
                lastWorkCheerTick = ticks;
                activeInputStreak = 0;
                cat.Play(1);
                SpawnEffect("工作加油!", false);
                Say(Pick("好认真！我就在旁边替你加油～", "手速好快，记得眨眨眼睛放松一下肩颈哦！",
                         "进展顺利吗？累了就摸摸我的头充充电！"));
            }
        }
    }

    void SpawnMusicNotes()
    {
        if (fxLayer == null)
            return;
        double cx = Width * 0.5;
        double baseY = Height - 150 * o.Size / 100.0;
        for (int i = 0; i < 3; i++)
        {
            var note = new TextBlock {
                Text = i % 2 == 0 ? "\u266A" : "\u266B",
                FontSize = rnd.Next(13, 18),
                Foreground = Brush(i % 2 == 0 ? "#007AFF" : "#AF52DE")
            };
            AddParticle(note, cx + rnd.Next(-44, 44), baseY + rnd.Next(-14, 14),
                        (rnd.NextDouble() - 0.5) * 1.2, -1.3 - rnd.NextDouble() * 0.9, 28 + rnd.Next(10));
        }
        if (!fxTimer.IsEnabled)
            fxTimer.Start();
    }

    static HitZone ClassifyHit(Point p, double width, double height)
    {
        double nx = width > 0 ? p.X / width : 0.5;
        double ny = height > 0 ? p.Y / height : 0.5;
        if (ny < 0.36)
            return HitZone.Head;
        if (ny < 0.56)
            return HitZone.Cheek;
        if (nx < 0.28 || nx > 0.78)
            return HitZone.Tail;
        return HitZone.Body;
    }

    void InitInteractionLayers(Grid root)
    {
        fxLayer = new Canvas { IsHitTestVisible = false, ClipToBounds = false };
        root.Children.Add(fxLayer);

        quickBar = BuildQuickBar();
        root.Children.Add(quickBar);

        fxTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        fxTimer.Tick += (s, e) => StepParticles();

        physicsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        physicsTimer.Tick += (s, e) => StepPhysics();

        quickHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
        quickHideTimer.Tick += (s, e) =>
        {
            quickHideTimer.Stop();
            if (!cat.IsMouseOver && !quickBar.IsMouseOver)
                quickBar.Visibility = Visibility.Collapsed;
        };

        cat.MouseMove += OnPetMouseMove;
        cat.MouseEnter += OnPetMouseEnter;
        cat.MouseLeave += OnPetMouseLeave;
        quickBar.MouseEnter += (s, e) => quickHideTimer.Stop();
        quickBar.MouseLeave += (s, e) => quickHideTimer.Start();
    }

    Border BuildQuickBar()
    {
        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        Action<string, string, Action> addBtn = (text, tip, act) =>
        {
            var b = new Button {
                Content = text,
                ToolTip = tip,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(2, 0, 2, 0),
                Background = Brushes.Transparent,
                Foreground = Brush("#202124"),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            b.Click += (s, e) =>
            {
                quickBar.Visibility = Visibility.Collapsed;
                act();
            };
            strip.Children.Add(b);
        };
        addBtn("抛球", "抛出物理逗猫球一起玩", ToggleToyBall);
        addBtn("打工", "开始快捷打工/专注赚鱼干", () => StartActivity("express"));
        addBtn("语音", "打开本地语音控制", () => Chat(true));
        addBtn("聊天", "打开 AI 聊天", () => Chat(false));
        addBtn("穿透", "开启鼠标穿透（Ctrl+Alt+T 恢复）", ToggleClickThrough);
        addBtn("小屋", "打开团子小屋", Menu);

        var bar = new Border {
            Child = strip,
            Background = new SolidColorBrush(Color.FromArgb(242, 252, 252, 254)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(52, 0, 0, 0)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(4, 3, 4, 3),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 162),
            Visibility = Visibility.Collapsed
        };
        return bar;
    }

    void UpdateQuickBarMargin()
    {
        if (quickBar != null)
            quickBar.Margin = new Thickness(0, 0, 0, Math.Max(110, 158 * o.Size / 100.0));
    }

    void OnPetMouseEnter(object sender, MouseEventArgs e)
    {
        quickHideTimer.Stop();
        if (sideHidden != 0 && !peeking)
        {
            peeking = true;
            var area = SystemParameters.WorkArea;
            Left = sideHidden < 0 ? area.Left - 52 : area.Right - Width + 52;
            cat.Play(1);
            return;
        }
        if (card.Visibility != Visibility.Visible && !chasing && !falling)
            quickBar.Visibility = Visibility.Visible;
    }

    void OnPetMouseLeave(object sender, MouseEventArgs e)
    {
        quickHideTimer.Start();
        if (sideHidden != 0 && peeking)
        {
            peeking = false;
            var area = SystemParameters.WorkArea;
            Left = sideHidden < 0 ? area.Left - Width + 72 : area.Right - 72;
        }
    }

    void OnPetMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed || chasing || falling)
            return;
        var p = e.GetPosition(cat);
        if (DetectPettingWave(p, cat.ActualWidth > 0 ? cat.ActualWidth : 180,
                              cat.ActualHeight > 0 ? cat.ActualHeight : 176))
        {
            if ((DateTime.UtcNow - lastRubReward).TotalMilliseconds < 1400)
                return;
            lastRubReward = DateTime.UtcNow;
            o.PetCount++;
            cat.PulseSquash(1.12, 0.90);
            if (waveHead == true)
            {
                cat.Play(1);
                ApplyInteraction(2, 3, 0, 1, "摸头杀 +2 亲密 · +1 鱼", true);
                Say(Pick("呼噜呼噜～好舒服，再多揉两下嘛～", "耳朵要融化啦！心情超好！",
                         "被这样摸头的话，今天能多送十封信！"));
            }
            else
            {
                cat.Play(2);
                ApplyInteraction(1, 2, 0, 0, "挠痒痒 +1 亲密", false);
                Say(Pick("哈哈哈哈好痒！别挠肚肚啦！", "喵呜～再挠我就要翻肚皮咯！"));
            }
        }
    }

    bool DetectPettingWave(Point p, double w, double h)
    {
        if ((DateTime.UtcNow - lastWaveAt).TotalSeconds > 1.8)
        {
            waveCount = 0;
            waveLeft = null;
            waveHead = null;
        }
        lastWaveAt = DateTime.UtcNow;
        bool onHead = p.Y < h * 0.48;
        if (waveHead.HasValue && waveHead.Value != onHead)
        {
            waveCount = 0;
            waveHead = onHead;
            waveLeft = null;
            return false;
        }
        waveHead = onHead;
        bool switched = false;
        if (p.X < w * 0.42 && waveLeft != true)
        {
            waveLeft = true;
            switched = true;
        }
        else if (p.X > w * 0.58 && waveLeft != false)
        {
            waveLeft = false;
            switched = true;
        }
        if (switched && ++waveCount >= 4)
        {
            waveCount = 0;
            return true;
        }
        return false;
    }

    void HandleHit(HitZone zone)
    {
        if (sideHidden != 0)
        {
            PopOutFromEdge();
            return;
        }
        cat.PulseSquash(1.12, 0.89);
        switch (zone)
        {
        case HitZone.Head:
            o.PetCount++;
            cat.Play(1);
            ApplyInteraction(1, 2, 0, rnd.Next(3) == 0 ? 1 : 0, "摸摸头 +1 亲密", true);
            Say(CurrentChar.PetLines != null && CurrentChar.PetLines.Length > 0
                    ? Pick(CurrentChar.PetLines)
                    : Pick("呼噜呼噜……", "今天也摸到好运啦！", "再挠挠耳朵嘛～", "被摸头就元气满满！"));
            break;
        case HitZone.Cheek:
            cat.Play(2);
            ApplyInteraction(1, 2, 0, 0, "捏脸蛋 +1 亲密", true);
            Say(Pick("唔——脸蛋要被捏成小团子啦！", "呜喵？不可以随便捏邮差的脸喔～",
                     "软软的吧？每天都有认真吃鲷鱼烧！"));
            break;
        case HitZone.Tail:
            cat.Play(4);
            ApplyInteraction(1, 1, 0, 0, "尾巴轻晃", false);
            Say(Pick("呀！尾巴是很敏感的！", "这可是我最蓬松的宝贝尾巴～", "轻点拉，会炸毛的喵！"));
            break;
        default:
            cat.Play(2);
            ApplyInteraction(1, 2, 0, 0, "戳戳肚肚 +1 亲密", false);
            Say(Pick("喵？我在听，有什么吩咐呀？", "嘿嘿好痒，要不要一起玩接星星？",
                     "挎包里装满了信，不能戳扁啦～"));
            break;
        }
    }

    void PopOutFromEdge()
    {
        var area = SystemParameters.WorkArea;
        Left = sideHidden < 0 ? area.Left + 18 : area.Right - Width - 18;
        sideHidden = 0;
        peeking = false;
        cat.Play(2);
        Say("蹦出来啦！刚刚在边上偷偷看你呢～");
    }

    void OnPetDragFinished(double startX, double startY, Point clickPos)
    {
        double dist = Math.Abs(startX - Left) + Math.Abs(startY - Top);
        if (dist < 5)
        {
            HandleHit(ClassifyHit(clickPos, cat.ActualWidth > 0 ? cat.ActualWidth : 180,
                                  cat.ActualHeight > 0 ? cat.ActualHeight : 176));
            return;
        }
        patrolling = false;
        dockedHwnd = IntPtr.Zero;
        var area = SystemParameters.WorkArea;
        if (Left <= area.Left - 30)
        {
            sideHidden = -1;
            peeking = false;
            Left = area.Left - Width + 72;
            Say("先贴在左边偷偷看你工作～");
            return;
        }
        if (Left + Width >= area.Right + 30)
        {
            sideHidden = 1;
            peeking = false;
            Left = area.Right - 72;
            Say("先躲在右边啦，鼠标靠近我就探头！");
            return;
        }
        sideHidden = 0;
        peeking = false;
        if (TryDockToForeground())
            return;
        bool flicked = (DateTime.UtcNow - dragPrevTime).TotalMilliseconds < 140 &&
                       (Math.Abs(dragLastVx) > 3.5 || dragLastVy < -3.5);
        StartGravityFall(flicked ? dragLastVx : 0, flicked ? dragLastVy : 1.5);
    }

    void StepPhysics()
    {
        var area = SystemParameters.WorkArea;
        double floorTop = area.Bottom - Height - 10;
        if (falling)
        {
            fallVy = Math.Min(26, fallVy + 1.15);
            Left += fallVx;
            Top += fallVy;
            fallVx *= 0.96;
            if (Left < area.Left - 36)
            {
                Left = area.Left - 36;
                fallVx = Math.Abs(fallVx) * 0.65;
            }
            else if (Left + Width > area.Right + 36)
            {
                Left = area.Right + 36 - Width;
                fallVx = -Math.Abs(fallVx) * 0.65;
            }
            if (Top < area.Top - 60)
            {
                Top = area.Top - 60;
                fallVy = Math.Abs(fallVy) * 0.5;
            }
            if (Top >= floorTop)
            {
                Top = floorTop;
                falling = false;
                fallVx = 0;
                fallVy = 0;
                cat.Play(1);
                cat.PulseSquash(1.20, 0.82);
                SpawnEffect("安全着陆!", false);
            }
            return;
        }
        if (patrolling)
        {
            if (chasing || toyBall != null || dialog != null || !IsVisible || sideHidden != 0)
            {
                StopPatrol();
                return;
            }
            double dx = patrolTargetX - Left;
            cat.FlipX = dx < 0;
            if (Math.Abs(dx) <= 2.5)
            {
                Left = patrolTargetX;
                StopPatrol();
                return;
            }
            Left += Math.Sign(dx) * 2.2;
            return;
        }
        physicsTimer.Stop();
    }

    void StopPatrol()
    {
        patrolling = false;
        cat.Running(false);
        cat.FlipX = false;
        if (!falling)
            physicsTimer.Stop();
    }

    void MaybeStartPatrol()
    {
        if (!o.Patrol || o.Eco || away || Quiet || busy || running || agentRunning || chasing || falling || patrolling ||
            toyBall != null || activeJob != null || sideHidden != 0 || dockedHwnd != IntPtr.Zero ||
            dialog != null || !IsVisible || ticks < nextPatrolTick)
            return;
        nextPatrolTick = ticks + rnd.Next(55, 110);
        var area = SystemParameters.WorkArea;
        double minX = area.Left + 24, maxX = Math.Max(minX, area.Right - Width - 24);
        double delta = (rnd.Next(2) == 0 ? -1 : 1) * rnd.Next(70, 170);
        double target = Math.Max(minX, Math.Min(maxX, Left + delta));
        if (Math.Abs(target - Left) < 40)
            return;
        patrolTargetX = target;
        patrolling = true;
        cat.Running(true);
        physicsTimer.Start();
    }

    public void SpawnEffect(string text, bool hearts)
    {
        if (fxLayer == null)
            return;
        double cx = Width * 0.5;
        double baseY = Height - 150 * o.Size / 100.0;
        if (!string.IsNullOrEmpty(text))
        {
            var pill = new Border {
                Background = new SolidColorBrush(Color.FromArgb(228, 255, 250, 242)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(160, 255, 198, 165)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3, 8, 3),
                Child = new TextBlock {
                    Text = text,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brush("#9A4D31")
                }
            };
            AddParticle(pill, cx - 44, baseY - 18, 0, -1.1, 36);
        }
        for (int i = 0; i < 4; i++)
        {
            var glyph = new TextBlock {
                Text = hearts ? "\u2665" : "\u2726",
                FontSize = rnd.Next(12, 18),
                Foreground = Brush(hearts ? (i % 2 == 0 ? "#FF5B7F" : "#FF8AA4") : "#F5B400")
            };
            AddParticle(glyph, cx + rnd.Next(-42, 42), baseY + rnd.Next(-16, 18),
                        (rnd.NextDouble() - 0.5) * 1.4, -1.2 - rnd.NextDouble() * 1.1, 28 + rnd.Next(10));
        }
        if (!fxTimer.IsEnabled)
            fxTimer.Start();
    }

    void AddParticle(FrameworkElement visual, double x, double y, double vx, double vy, double maxLife)
    {
        if (particles.Count >= 24)
        {
            fxLayer.Children.Remove(particles[0].Visual);
            particles.RemoveAt(0);
        }
        Canvas.SetLeft(visual, x);
        Canvas.SetTop(visual, y);
        fxLayer.Children.Add(visual);
        particles.Add(new Particle { Visual = visual, X = x, Y = y, Vx = vx, Vy = vy, MaxLife = maxLife });
    }

    void StepParticles()
    {
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            var pt = particles[i];
            pt.Life += 1;
            pt.X += pt.Vx;
            pt.Y += pt.Vy;
            Canvas.SetLeft(pt.Visual, pt.X);
            Canvas.SetTop(pt.Visual, pt.Y);
            double remain = 1.0 - pt.Life / pt.MaxLife;
            pt.Visual.Opacity = Math.Max(0, remain);
            if (pt.Life >= pt.MaxLife)
            {
                fxLayer.Children.Remove(pt.Visual);
                particles.RemoveAt(i);
            }
        }
        if (particles.Count == 0)
            fxTimer.Stop();
    }

    void ToggleClickThrough()
    {
        SetClickThrough(!clickThrough);
    }

    public static int ComputeClickThroughExStyle(int currentExStyle, bool enable)
    {
        const int WS_EX_TRANSPARENT = 0x00000020;
        const int WS_EX_LAYERED = 0x00080000;
        int layered = currentExStyle | WS_EX_LAYERED;
        return enable ? (layered | WS_EX_TRANSPARENT) : (layered & ~WS_EX_TRANSPARENT);
    }

    void SetClickThrough(bool enable)
    {
        clickThrough = enable;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int ex = GetWindowLong(hwnd, -20);
            int next = ComputeClickThroughExStyle(ex, enable);
            SetWindowLong(hwnd, -20, next);
            // SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        }
        cat.Opacity = enable ? 0.50 : 1.0;
        if (trayThroughItem != null)
            trayThroughItem.Checked = enable;
        if (tray != null)
            tray.Text = enable ? "团子 · 鼠标穿透中（Ctrl+Alt+T 恢复）" : "团子 · 右键托盘或桌宠菜单";
        if (enable)
        {
            quickBar.Visibility = Visibility.Collapsed;
            Say("已开启鼠标穿透（半透明）。按 Ctrl+Alt+T 或右键托盘可随时恢复。");
            try
            {
                if (tray != null)
                    tray.ShowBalloonTip(3500, "团子 · 鼠标穿透已开启",
                                        "按 Ctrl+Alt+T 或单击/右键托盘图标即可恢复互动。",
                                        System.Windows.Forms.ToolTipIcon.Info);
            }
            catch
            {
            }
        }
        else
        {
            cat.PulseSquash(1.10, 0.90);
            Say("已关闭鼠标穿透，恢复互动啦！");
        }
        UpdateBadge();
    }

    void RegisterGlobalHotkeys()
    {
        if (hotkeysBound)
            return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;
        var src = HwndSource.FromHwnd(hwnd);
        if (src == null)
            return;
        src.AddHook(HotkeyWndProc);
        // MOD_ALT (1) | MOD_CONTROL (2) | MOD_NOREPEAT (0x4000)
        RegisterHotKey(hwnd, 9001, 0x4003, 0x54); // Ctrl+Alt+T -> toggle click-through
        RegisterHotKey(hwnd, 9002, 0x4003, 0x4D); // Ctrl+Alt+M -> toggle show/hide pet
        hotkeysBound = true;
    }

    void UnregisterGlobalHotkeys()
    {
        if (!hotkeysBound)
            return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(hwnd, 9001);
            UnregisterHotKey(hwnd, 9002);
        }
        hotkeysBound = false;
    }

    IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312) // WM_HOTKEY
        {
            int id = wParam.ToInt32();
            if (id == 9001)
            {
                ToggleClickThrough();
                handled = true;
            }
            else if (id == 9002)
            {
                if (IsVisible)
                    Hide();
                else
                    Show();
                if (trayShowItem != null)
                    trayShowItem.Text = IsVisible ? "隐藏桌宠 (Ctrl+Alt+M)" : "显示桌宠 (Ctrl+Alt+M)";
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    void ShowPetContextMenu()
    {
        var menu = new ContextMenu();
        Action<string, Action> add = (title, act) =>
        {
            var mi = new MenuItem { Header = title };
            mi.Click += (s, e) => act();
            menu.Items.Add(mi);
        };
        var openHome = new MenuItem { Header = "打开团子小屋", FontWeight = FontWeights.SemiBold };
        openHome.Click += (s, e) => Menu();
        menu.Items.Add(openHome);
        menu.Items.Add(new Separator());
        add(toyBall != null ? "收起逗猫球" : "抛逗猫球玩耍", ToggleToyBall);
        var workMenu = new MenuItem { Header = activeJob != null ? ("正在" + activeJob.Verb + "…") : "打工赚钱 / 专注" };
        if (activeJob != null)
        {
            var stopMi = new MenuItem { Header = "提前结束当前任务" };
            stopMi.Click += (s, e) => StopActivity(false);
            workMenu.Items.Add(stopMi);
        }
        else
        {
            foreach (var job in Activities)
            {
                var j = job;
                var jm = new MenuItem { Header = j.Name + " · +" + j.FishReward + "鱼" };
                jm.Click += (s, e) => StartActivity(j.Id);
                workMenu.Items.Add(jm);
            }
        }
        menu.Items.Add(workMenu);
        add("猜拳小游戏", RockPaperScissors);
        add("喂一条小鱼干", Feed);
        menu.Items.Add(new Separator());
        add("本地语音控制", () => Chat(true));
        add("打开 AI 聊天", () => Chat(false));
        add("AI 自主操控电脑", Tools);
        add("角色库与换装", CharacterHub);
        menu.Items.Add(new Separator());
        var throughMi = new MenuItem { Header = "鼠标穿透 (Ctrl+Alt+T)", IsCheckable = true, IsChecked = clickThrough };
        throughMi.Click += (s, e) => ToggleClickThrough();
        menu.Items.Add(throughMi);
        add("隐藏桌宠 (Ctrl+Alt+M)", () =>
        {
            Hide();
            if (trayShowItem != null)
                trayShowItem.Text = "显示桌宠 (Ctrl+Alt+M)";
        });
        menu.PlacementTarget = cat;
        menu.IsOpen = true;
    }

    System.Windows.Forms.ContextMenuStrip BuildTrayMenu()
    {
        var strip = new System.Windows.Forms.ContextMenuStrip();
        Action<string, Action> add = (title, act) =>
            strip.Items.Add(title, null, (s, e) => Dispatcher.BeginInvoke(act));
        add("打开团子小屋", Menu);
        add("本地语音控制", () => Chat(true));
        add("AI 操控电脑", Tools);
        add("抛逗猫球玩耍", ToggleToyBall);
        strip.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        trayThroughItem = new System.Windows.Forms.ToolStripMenuItem("鼠标穿透 (Ctrl+Alt+T)") {
            CheckOnClick = false, Checked = clickThrough
        };
        trayThroughItem.Click += (s, e) => Dispatcher.BeginInvoke(new Action(ToggleClickThrough));
        strip.Items.Add(trayThroughItem);
        trayShowItem = new System.Windows.Forms.ToolStripMenuItem("隐藏桌宠 (Ctrl+Alt+M)");
        trayShowItem.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsVisible)
                Hide();
            else
                Show();
            trayShowItem.Text = IsVisible ? "隐藏桌宠 (Ctrl+Alt+M)" : "显示桌宠 (Ctrl+Alt+M)";
        }));
        strip.Items.Add(trayShowItem);
        add("回到屏幕右下角", () =>
        {
            if (clickThrough)
                SetClickThrough(false);
            sideHidden = 0;
            peeking = false;
            dockedHwnd = IntPtr.Zero;
            var a = SystemParameters.WorkArea;
            Left = a.Right - Width - 22;
            Top = a.Bottom - Height - 10;
            Show();
        });
        strip.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        add("退出团子", Close);
        return strip;
    }
}
