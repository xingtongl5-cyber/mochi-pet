using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Diagnostics;
using Forms = System.Windows.Forms;
partial class Pet : Window
{
    Options o;
    Brain brain = new Brain();
    Friends friends;
    Room room;
    Forms.NotifyIcon tray;
    Random rnd = new Random();
    TextBlock bubble = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21,
                                       Foreground = Brush("#24464B") };
    Border card;
    Cat cat = new Cat();
    DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    Queue<Tuple<string, string>> queue = new Queue<Tuple<string, string>>();
    Dictionary<string, Packet> peers = new Dictionary<string, Packet>();
    string bubbleKey;
    int ttl, ticks, next = 240;
    bool busy;
    Window dialog;
    static SolidColorBrush Brush(string color)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(Styles.ColorOf(color)));
    }
    [STAThread]
    static void Main()
    {
        try
        {
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            new Application { ShutdownMode = ShutdownMode.OnMainWindowClose }.Run(new Pet());
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "团子启动失败");
        }
    }
    public Pet()
    {
        Updater.CleanupPrevious(AppDomain.CurrentDomain.BaseDirectory);
        bool first = !System.IO.File.Exists(Options.file);
        o = Options.Load();
        if (first || string.IsNullOrEmpty(o.Private))
        {
            if (string.IsNullOrEmpty(o.Private))
                o.Private = Friends.Create();
            o.Save();
        }
        cat.Eco = o.Eco;
        cat.Accessory = ActiveAccessory;
        ScheduleTalk();
        try
        {
            Cat.LoadAppearance(o);
        }
        catch
        {
            Cat.SetSkin("");
            Cat.Video("");
            try { Cat.LoadAppearance(new Options()); } catch { }
            Loaded += (s,e)=>Say("动画文件暂时不可用，已切换到默认外观。");
        }
        Title = "团子";
        Width = 280;
        Height = 379;
        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        Background = null;
        ShowInTaskbar = false;
        Topmost = true;
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 22;
        Top = area.Bottom - Height - 10;
        var g = new Grid();
        Content = g;
        card = new Border { Child = bubble,
                            Background = Brush("#FFFAF2"),
                            BorderBrush = Brush("#FFE1C6"),
                            BorderThickness = new Thickness(1.5),
                            CornerRadius = new CornerRadius(17, 17, 17, 4),
                            Padding = new Thickness(14, 9, 14, 9),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Bottom,
                            Margin = new Thickness(0, 0, 0, 183),
                            Visibility = Visibility.Hidden };
        g.Children.Add(card);
        g.Children.Add(cat);
        InitInteractionLayers(g);
        InitActivityPill(g);
        ScalePet();
        LocationChanged += (s, e) =>
        {
            if (!draggingPet)
                return;
            var now = DateTime.UtcNow;
            double dt = Math.Max(0.012, (now - dragPrevTime).TotalSeconds);
            dragLastVx = Math.Max(-22, Math.Min(22, (Left - dragPrevX) / (dt * 60.0)));
            dragLastVy = Math.Max(-22, Math.Min(22, (Top - dragPrevY) / (dt * 60.0)));
            dragPrevX = Left;
            dragPrevY = Top;
            dragPrevTime = now;
        };
        card.MouseLeftButtonDown += (s, e) =>
        {
            ttl = 1;
            if (bubbleKey != null)
                Conversation(bubbleKey);
        };
        cat.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ClickCount == 2)
            {
                Chat(false);
                return;
            }
            chasing = false;
            falling = false;
            StopPatrol();
            quickBar.Visibility = Visibility.Collapsed;
            var clickPos = e.GetPosition(cat);
            var x = Left;
            var y = Top;
            dragPrevX = x;
            dragPrevY = y;
            dragLastVx = dragLastVy = 0;
            dragPrevTime = DateTime.UtcNow;
            draggingPet = true;
            try
            {
                DragMove();
            }
            catch
            {
            }
            draggingPet = false;
            OnPetDragFinished(x, y, clickPos);
        };
        cat.MouseRightButtonUp += (s, e) => ShowPetContextMenu();
        tray = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Information,
                                      Text = "团子 · 右键托盘或桌宠菜单", Visible = true,
                                      ContextMenuStrip = BuildTrayMenu() };
        tray.MouseClick += (s, e) =>
            Dispatcher.Invoke(new Action(() =>
                                         {
                                             if (e.Button == Forms.MouseButtons.Left)
                                             {
                                                 if (clickThrough)
                                                     SetClickThrough(false);
                                                 if (!IsVisible)
                                                     Show();
                                                 if (trayShowItem != null)
                                                     trayShowItem.Text = "隐藏桌宠 (Ctrl+Alt+M)";
                                                 Activate();
                                             }
                                         }));
        Closed += (s, e) =>
        {
            UnregisterGlobalHotkeys();
            CloseToyBall();
            clock.Stop();
            if (fxTimer != null)
                fxTimer.Stop();
            if (physicsTimer != null)
                physicsTimer.Stop();
            if (quickHideTimer != null)
                quickHideTimer.Stop();
            cat.Stop();
            audioMeter.Dispose();
            StopReading();
            if (dialog != null)
                dialog.Close();
            Cat.Video("");
            tray.Dispose();
            if (room != null)
                room.Dispose();
            if (friends != null)
                friends.Dispose();
        };
        Loaded += (s, e) =>
        {
            RegisterGlobalHotkeys();
            cat.Play(1);
            bool checkedIn = TryDailyCheckIn();
            if (o.Talk && !Quiet)
                Say(o.Love <= 3 ? "我是团子！摸摸我的头、双击聊天，右键打开快捷菜单。"
                    : checkedIn ? Greeting(DateTime.Now.Hour) + " 今日签到小鱼干 +5！"
                                : Greeting(DateTime.Now.Hour));
            LoadLetters();
            UpdateBadge();
            Connect();
            clock.Tick += (a, b) => Tick();
            clock.Start();
        };
    }
    string Pick(params string[] lines)
    {
        return lines[rnd.Next(lines.Length)];
    }
    void Say(string line, string key = null)
    {
        if (String.IsNullOrWhiteSpace(line))
            return;
        line = System.Text.RegularExpressions.Regex.Replace(line, @"\s+", " ").Trim();
        while (line.Length > 90 && queue.Count < 32)
        {
            int len = Char.IsHighSurrogate(line[89]) ? 89 : 90;
            queue.Enqueue(Tuple.Create(line.Substring(0, len), key));
            line = line.Substring(len);
        }
        if (queue.Count < 32)
            queue.Enqueue(Tuple.Create(line, key));
        if (ttl == 0)
            Next();
    }
    void Next()
    {
        if (queue.Count == 0)
        {
            card.Visibility = Visibility.Hidden;
            return;
        }
        var message = queue.Dequeue();
        bubble.Text = message.Item1;
        bubbleKey = message.Item2;
        card.Cursor = bubbleKey == null ? Cursors.Arrow : Cursors.Hand;
        card.ToolTip = bubbleKey == null ? null : "点击回复";
        ttl = 4 + bubble.Text.Length / 12;
        card.Visibility = Visibility.Visible;
    }
    void Tick()
    {
        ticks++;
        CheckTimers();
        TickActivity();
        UpdateCareStats();
        StepWindowDock();
        CheckMusicAndWork();
        MaybeStartPatrol();
        if (ttl > 0 && --ttl == 0)
            Next();
        if (ticks % 10 == 0 && room != null)
            try
            {
                room.Send();
            }
            catch
            {
                if (ticks == 10)
                    Say("局域网暂时不可用");
            }
        foreach (var k in peers
                     .Where(x => DateTime.UtcNow.Ticks - x.Value.time > TimeSpan.TicksPerSecond * 35)
                     .Select(x => x.Key)
                     .ToArray())
        {
            peers.Remove(k);
            if (redrawMail != null)
                redrawMail();
        }
        if (CanChat())
        {
            ScheduleTalk();
            cat.Play(1);
            var lines = CurrentChar.IdleLines;
            Say(lines != null && lines.Length > 0
                    ? Pick(lines)
                    : Pick("伸伸爪子，也活动一下肩膀吧～", "你忙你的，我负责看守鼠标。",
                           "今天喝水了吗？我去舔一口。", "月亮邮局来信：今天也要善待自己。"));
        }
    }
    static void Ignore(Task t)
    {
    }
    void Connect()
    {
        if (room != null)
            room.Dispose();
        room = null;
        peers.Clear();
        if (friends != null)
            friends.Dispose();
        friends = new Friends(o);
        friends.Receipt = Delivered;
        foreach (var n in friends.channels.Keys)
            Ignore(friends.Watch(n, Incoming, text => Say(text)));
        string lanRoom = !string.IsNullOrWhiteSpace(o.Room)
                             ? o.Room
                             : (o.LanDiscover ? "mochi-lan-nearby-default-v1" : "");
        if (lanRoom == "")
            return;
        try
        {
            var lanOpts = new Options { Name = o.Name, LanId = o.LanId, Room = lanRoom };
            room = new Room(lanOpts);
            room.Received = p =>
            {
                bool added = !peers.ContainsKey(p.id);
                if (peers.Count < 128 || !added)
                    peers[p.id] = p;
                if (added && redrawMail != null)
                    redrawMail();
                if (p.ack != "")
                    Delivered(RoomKey(p.id), p.ack);
                if (p.msg != "")
                    Incoming(RoomKey(p.to == "" ? "" : p.id), p.name, p.msg, p.seq);
            };
            Ignore(room.Listen());
            room.Send();
        }
        catch
        {
            Say("无法加入局域网，请检查网络和防火墙。");
        }
    }
    bool Allow(string q)
    {
        return (IsVisible
                    ? MessageBox.Show(this, q, "团子 · 本次授权", MessageBoxButton.YesNo, MessageBoxImage.Question,
                                      MessageBoxResult.No)
                    : MessageBox.Show(q, "团子 · 本次授权", MessageBoxButton.YesNo, MessageBoxImage.Question,
                                      MessageBoxResult.No)) == MessageBoxResult.Yes;
    }
    async void Wallpaper(bool ai)
    {
        if (busy)
            return;
        if (ai && !Allow("将当前壁纸缩略图发送到 " + o.Endpoint().Host + " 识别？"))
            return;
        busy = true;
        cat.Stay(3);
        var approved = o;
        var model = brain;
        try
        {
            var b = await Task.Run(() => Scene.Read(ai));
            var a = ai ? await model.Ask(approved, "说出壁纸里的具体事物，想象你在里面玩，40字内。", b) : b;
            Say(a);
            if (!ai)
                sceneText = a;
            ReactToScene(a);
        }
        catch
        {
            cat.Stay(0);
            Say("无法读取壁纸或调用视觉模型。");
        }
        finally
        {
            busy = false;
            cat.Hold = 0;
        }
    }
}
