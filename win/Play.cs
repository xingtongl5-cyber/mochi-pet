using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

// High-playability desktop loops inspired by VPet (Work/Study jobs + achievements) and
// LGaben/Desktop-Pets (real throwable desktop physics toy ball + interactive minigames).

sealed class PetActivity
{
    public string Id, Name, Verb;
    public int DurationSec, FishReward, LoveReward;
    public string[] FinishEvents;
}

sealed class PetBallWindow : Window
{
    public double Vx, Vy;
    public bool Dragged;
    Point lastScreen;
    DateTime lastSample = DateTime.UtcNow;
    public Action OnUserThrow;

    public PetBallWindow()
    {
        Title = "逗猫球";
        Width = 42;
        Height = 42;
        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Cursor = Cursors.Hand;

        var g = new Grid { ToolTip = "按住拖动并甩出逗猫球，ESC 或右键收起" };
        var body = new Ellipse {
            Width = 34, Height = 34,
            Fill = new RadialGradientBrush(Color.FromRgb(255, 198, 132), Color.FromRgb(236, 98, 72)),
            Stroke = new SolidColorBrush(Color.FromRgb(166, 56, 38)),
            StrokeThickness = 1.6
        };
        var stripe = new Path {
            Data = Geometry.Parse("M9,14 Q21,21 33,14 M9,28 Q21,21 33,28"),
            Stroke = new SolidColorBrush(Color.FromArgb(190, 255, 248, 232)),
            StrokeThickness = 1.8,
            IsHitTestVisible = false
        };
        var shine = new Ellipse {
            Width = 8, Height = 8,
            Fill = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(11, 9, 0, 0),
            IsHitTestVisible = false
        };
        g.Children.Add(body);
        g.Children.Add(stripe);
        g.Children.Add(shine);
        Content = g;

        MouseLeftButtonDown += (s, e) =>
        {
            Dragged = true;
            Vx = Vy = 0;
            lastScreen = PointToScreen(e.GetPosition(this));
            lastSample = DateTime.UtcNow;
            CaptureMouse();
        };
        MouseMove += (s, e) =>
        {
            if (!Dragged)
                return;
            var cur = PointToScreen(e.GetPosition(this));
            var src = PresentationSource.FromVisual(this);
            double sx = src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformFromDevice.M11 : 1.0;
            double sy = src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;
            double dx = (cur.X - lastScreen.X) * sx;
            double dy = (cur.Y - lastScreen.Y) * sy;
            double dt = Math.Max(0.012, (DateTime.UtcNow - lastSample).TotalSeconds);
            Left += dx;
            Top += dy;
            Vx = Math.Max(-28, Math.Min(28, dx / (dt * 60.0)));
            Vy = Math.Max(-28, Math.Min(28, dy / (dt * 60.0)));
            lastScreen = cur;
            lastSample = DateTime.UtcNow;
        };
        MouseLeftButtonUp += (s, e) =>
        {
            if (!Dragged)
                return;
            Dragged = false;
            ReleaseMouseCapture();
            if (Math.Abs(Vx) < 1.5 && Math.Abs(Vy) < 1.5)
            {
                Vx = 10;
                Vy = -11;
            }
            if (OnUserThrow != null)
                OnUserThrow();
        };
    }
}

partial class Pet
{
    public static readonly PetActivity[] Activities = {
        new PetActivity {
            Id = "express", Name = "同城快件（1分钟）", Verb = "派件中",
            DurationSec = 60, FishReward = 3, LoveReward = 2,
            FinishEvents = new[] {
                "快件准时送达！收件人夸我跑得比风还快，小鱼干 +3！",
                "路上顺手帮邻居家捡回一封信，额外获赞，小鱼干 +3！"
            }
        },
        new PetActivity {
            Id = "mail", Name = "云朵送信（5分钟）", Verb = "送信中",
            DurationSec = 300, FishReward = 8, LoveReward = 5,
            FinishEvents = new[] {
                "云朵邮路全部派完啦！带回 8 条亮晶晶的小鱼干！",
                "翻过三朵积雨云送完信，邮局发了全勤小鱼干 +8！"
            }
        },
        new PetActivity {
            Id = "cafe", Name = "猫咖兼职（15分钟）", Verb = "打工中",
            DurationSec = 900, FishReward = 20, LoveReward = 10,
            FinishEvents = new[] {
                "猫咖今天人气爆棚！端了三十杯拿铁，薪水小鱼干 +20！",
                "客人都来摸我头拍照，店长发了双倍奖金，小鱼干 +20！"
            }
        },
        new PetActivity {
            Id = "study", Name = "一起番茄专注（25分钟）", Verb = "专注中",
            DurationSec = 1500, FishReward = 30, LoveReward = 15,
            FinishEvents = new[] {
                "25 分钟专注圆满完成！你超棒的，奖励小鱼干 +30！",
                "叮铃铃～番茄钟响啦！活动一下肩颈喝口水，小鱼干 +30！"
            }
        }
    };

    PetActivity activeJob;
    int jobRemainingSec;
    Border activityPill;
    TextBlock activityText;

    PetBallWindow toyBall;
    DispatcherTimer ballTimer;
    int ballIdleTicks;
    int ballCatchesThisRound;

    void InitActivityPill(Grid root)
    {
        activityText = new TextBlock {
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#FFFFFF")
        };
        activityPill = new Border {
            Child = activityText,
            Background = new SolidColorBrush(Color.FromArgb(228, 0, 122, 255)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 3, 9, 3),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 4),
            Visibility = Visibility.Collapsed,
            Cursor = Cursors.Hand,
            ToolTip = "点击可提前结束当前打工/学习"
        };
        activityPill.MouseLeftButtonUp += (s, e) =>
        {
            if (activeJob != null &&
                Allow("提前结束「" + activeJob.Name + "」？（提前结束不发放报酬）"))
                StopActivity(false);
        };
        root.Children.Add(activityPill);
    }

    public void StartActivity(string id)
    {
        var job = Activities.FirstOrDefault(a => a.Id == id) ?? Activities[0];
        if (activeJob != null)
        {
            Say("正在" + activeJob.Verb + "，还剩 " + FormatMmSs(jobRemainingSec) + "。点击底部标签可取消。");
            return;
        }
        activeJob = job;
        jobRemainingSec = job.DurationSec;
        cat.Stay(3);
        cat.PulseSquash(1.10, 0.90);
        UpdateActivityPill();
        Say("收到！开始「" + job.Name + "」，完成后领 " + job.FishReward + " 条小鱼干～");
    }

    void UpdateActivityPill()
    {
        if (activityPill == null)
            return;
        if (activeJob == null)
        {
            activityPill.Visibility = Visibility.Collapsed;
            return;
        }
        activityText.Text = activeJob.Verb + " " + FormatMmSs(jobRemainingSec) + " · +" + activeJob.FishReward + "鱼";
        activityPill.Visibility = Visibility.Visible;
    }

    void TickActivity()
    {
        if (activeJob == null)
            return;
        jobRemainingSec--;
        if (jobRemainingSec <= 0)
        {
            StopActivity(true);
            return;
        }
        UpdateActivityPill();
    }

    void StopActivity(bool completed)
    {
        var job = activeJob;
        activeJob = null;
        jobRemainingSec = 0;
        cat.Stay(0);
        UpdateActivityPill();
        if (job == null)
            return;
        if (!completed)
        {
            Say("已取消「" + job.Name + "」，休息一下吧～");
            return;
        }
        o.JobsDone++;
        cat.Play(2);
        cat.PulseSquash(1.16, 0.86);
        string line = job.FinishEvents != null && job.FinishEvents.Length > 0
                          ? Pick(job.FinishEvents)
                          : ("完成「" + job.Name + "」，小鱼干 +" + job.FishReward + "！");
        ApplyInteraction(job.LoveReward, 12, -5, job.FishReward,
                         job.Verb + "完成 +" + job.FishReward + "鱼", true);
        Say(line);
        if (!IsVisible)
            tray.ShowBalloonTip(4000, "团子打工完成", line, System.Windows.Forms.ToolTipIcon.Info);
    }

    static string FormatMmSs(int sec)
    {
        int s = Math.Max(0, sec);
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    public static List<string> UnlockedAchievements(Options o)
    {
        var list = new List<string>();
        if (o == null)
            return list;
        if (o.Love >= 1) list.Add("初次相遇");
        if (o.PetCount >= 10) list.Add("摸头大师 (" + o.PetCount + ")");
        if (o.BallCatches >= 3) list.Add("接球健将 (" + o.BallCatches + ")");
        if (o.JobsDone >= 1) list.Add("勤劳小邮差 (" + o.JobsDone + ")");
        if (o.RpsWins >= 3) list.Add("猜拳达人 (" + o.RpsWins + ")");
        if (Bond.Evaluate(o.Love).Level >= 5) list.Add("铁杆搭子 Lv." + Bond.Evaluate(o.Love).Level);
        return list;
    }

    public void ToggleToyBall()
    {
        if (toyBall != null)
        {
            CloseToyBall("收好逗猫球啦，共接住 " + ballCatchesThisRound + " 次！");
            return;
        }
        if (clickThrough)
            SetClickThrough(false);
        sideHidden = 0;
        peeking = false;
        dockedHwnd = IntPtr.Zero;
        StopPatrol();
        chasing = false;
        ballIdleTicks = 0;
        ballCatchesThisRound = 0;

        var area = SystemParameters.WorkArea;
        toyBall = new PetBallWindow {
            Left = Math.Max(area.Left + 40, Math.Min(area.Right - 80, Left - 120)),
            Top = Math.Max(area.Top + 60, area.Bottom - 260),
            Vx = -9.5,
            Vy = -10.5
        };
        toyBall.MouseRightButtonUp += (s, e) => CloseToyBall("收好逗猫球啦！");
        toyBall.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape)
                CloseToyBall("收好逗猫球啦！");
        };
        toyBall.OnUserThrow = () =>
        {
            ballIdleTicks = 0;
            cat.Play(3);
            Say(Pick("哇！球飞出去啦，我去追！", "看我飞扑接住它！"));
        };
        toyBall.Show();
        cat.Running(true);
        Say("逗猫球来啦！拖动并甩出小球，右键或 Esc 收起～");

        if (ballTimer == null)
        {
            ballTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            ballTimer.Tick += (s, e) => StepToyBall();
        }
        ballTimer.Start();
    }

    void CloseToyBall(string bye = null)
    {
        if (ballTimer != null)
            ballTimer.Stop();
        if (toyBall != null)
        {
            try { toyBall.Close(); } catch { }
            toyBall = null;
        }
        cat.Running(false);
        cat.FlipX = false;
        if (!string.IsNullOrEmpty(bye))
            Say(bye);
    }

    void StepToyBall()
    {
        if (toyBall == null || !IsVisible)
        {
            CloseToyBall();
            return;
        }
        if ((GetAsyncKeyState(27) & 0x8001) != 0)
        {
            CloseToyBall("已按 Esc 收起逗猫球。");
            return;
        }
        var area = SystemParameters.WorkArea;
        double floorBall = area.Bottom - toyBall.Height - 6;
        if (!toyBall.Dragged)
        {
            toyBall.Vy += 0.62;
            toyBall.Left += toyBall.Vx;
            toyBall.Top += toyBall.Vy;
            if (toyBall.Left < area.Left + 4)
            {
                toyBall.Left = area.Left + 4;
                toyBall.Vx = Math.Abs(toyBall.Vx) * 0.78;
            }
            else if (toyBall.Left + toyBall.Width > area.Right - 4)
            {
                toyBall.Left = area.Right - 4 - toyBall.Width;
                toyBall.Vx = -Math.Abs(toyBall.Vx) * 0.78;
            }
            if (toyBall.Top < area.Top + 4)
            {
                toyBall.Top = area.Top + 4;
                toyBall.Vy = Math.Abs(toyBall.Vy) * 0.75;
            }
            if (toyBall.Top >= floorBall)
            {
                toyBall.Top = floorBall;
                if (Math.Abs(toyBall.Vy) > 2.2)
                    toyBall.Vy = -toyBall.Vy * 0.68;
                else
                    toyBall.Vy = 0;
                toyBall.Vx *= 0.94;
            }
        }

        // Pet chases ball along desktop!
        double ballCx = toyBall.Left + toyBall.Width * 0.5;
        double petCx = Left + Width * 0.5;
        double dx = ballCx - petCx;
        if (Math.Abs(dx) > 10)
        {
            cat.FlipX = dx < 0;
            double speed = Math.Min(9.5, 4.0 + Math.Abs(dx) * 0.03);
            Left = Math.Max(area.Left - 40, Math.Min(area.Right - Width + 40, Left + Math.Sign(dx) * speed));
        }
        double petFloor = area.Bottom - Height - 10;
        if (Top < petFloor - 2)
            Top = Math.Min(petFloor, Top + 6);

        double petCy = Top + Height - 70;
        double ballCy = toyBall.Top + toyBall.Height * 0.5;
        double dist = Math.Sqrt(dx * dx + (ballCy - petCy) * (ballCy - petCy));
        if (!toyBall.Dragged && dist < 68 && toyBall.Top > area.Bottom - 180)
        {
            ballCatchesThisRound++;
            o.BallCatches++;
            ballIdleTicks = 0;
            cat.Play(2);
            cat.PulseSquash(1.18, 0.84);
            // Bounce the ball joyfully back into the air!
            toyBall.Vx = (rnd.Next(2) == 0 ? -1 : 1) * rnd.Next(7, 14);
            toyBall.Vy = -rnd.Next(12, 18);
            ApplyInteraction(2, 4, 0, ballCatchesThisRound % 2 == 1 ? 1 : 0,
                             "接球成功 #" + ballCatchesThisRound, true);
            Say(Pick("接住啦！顶回给你～", "啪！一记喵喵头球！", "好耶！再扔远一点嘛！"));
        }
        else if (!toyBall.Dragged && Math.Abs(toyBall.Vx) < 0.2 && Math.Abs(toyBall.Vy) < 0.2)
        {
            if (++ballIdleTicks > 1800)
                CloseToyBall("玩累啦，先把逗猫球收起来休息会儿～");
        }
    }

    void RockPaperScissors()
    {
        var p = Panel("猜拳大作战");
        var header = Box(Row(Art(2, 76),
                             Txt("和 " + CurrentChar.Name + " 猜拳！\n赢一局奖励 +2 小鱼干与 +2 亲密度，不扣鱼干。", 13, Ink)),
                         Mint, 14, 8);
        p.Children.Add(header);
        var result = Txt("请出拳：石头、剪刀、还是布？", 14, Ink, true);
        result.Margin = new Thickness(0, 12, 0, 8);
        p.Children.Add(result);
        var scoreTxt = Txt("本轮战绩：0 胜 0 平 0 负  ·  累计胜场：" + o.RpsWins, 12, Soft);
        p.Children.Add(scoreTxt);
        int wins = 0, draws = 0, losses = 0;
        string[] names = { "石头", "剪刀", "布" };
        var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 12, 0, 8) };
        for (int i = 0; i < 3; i++)
        {
            int mine = i;
            row.Children.Add(Btn(names[i],
                                 () =>
                                 {
                                     int petMove = rnd.Next(3);
                                     int diff = (mine - petMove + 3) % 3;
                                     if (diff == 0)
                                     {
                                         draws++;
                                         cat.Play(3);
                                         result.Text = "你出【" + names[mine] + "】，" + CurrentChar.Name +
                                                       "也出【" + names[petMove] + "】—— 平局！再来！";
                                     }
                                     else if (diff == 2)
                                     {
                                         wins++;
                                         o.RpsWins++;
                                         cat.Play(2);
                                         ApplyInteraction(2, 3, 0, 2, "猜拳获胜 +2鱼", true);
                                         result.Text = "你出【" + names[mine] + "】，" + CurrentChar.Name +
                                                       "出【" + names[petMove] + "】—— 你赢啦！小鱼干 +2，亲密 +2！";
                                     }
                                     else
                                     {
                                         losses++;
                                         cat.Play(1);
                                         ApplyInteraction(1, 2, 0, 0, "猜拳互动 +1亲密", false);
                                         result.Text = "你出【" + names[mine] + "】，" + CurrentChar.Name +
                                                       "出【" + names[petMove] + "】—— 嘿嘿我赢啦！";
                                     }
                                     scoreTxt.Text = "本轮战绩：" + wins + " 胜 " + draws + " 平 " + losses +
                                                     " 负  ·  累计胜场：" + o.RpsWins;
                                 },
                                 i == 0 ? Teal : i == 1 ? Apricot : Mint,
                                 i == 0 ? "#FFFFFF" : Ink));
        }
        p.Children.Add(row);
        Footer(Btn("返回桌宠", Menu, Mint, Ink));
    }
}
