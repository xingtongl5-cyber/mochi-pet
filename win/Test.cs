using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Media;
class Test
{
    static readonly Stopwatch clock = Stopwatch.StartNew();
    [DllImport("user32.dll")]
    static extern uint GetGuiResources(IntPtr process, uint flags);
    public static void Step(string msg)
    {
        Console.WriteLine("[{0,5}ms] {1}", clock.ElapsedMilliseconds, msg);
    }
    public static uint GuiObjects(uint flags)
    {
        return GetGuiResources(Process.GetCurrentProcess().Handle, flags);
    }
    static void Check(bool ok, string msg)
    {
        if (!ok)
            throw new Exception(msg);
        Console.WriteLine("PASS " + msg);
    }
    [STAThread]
    static int Main()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "mochi-test-" + Guid.NewGuid().ToString("N"));
        Options.file = Path.Combine(testRoot, "settings");
        try
        {
            Step("start network and protocol tests");
            Run().GetAwaiter().GetResult();
            System.Windows.Media.RenderOptions.ProcessRenderMode =
                System.Windows.Interop.RenderMode.SoftwareOnly;
            var app = new Application();
            var pet = new Pet();
            app.DispatcherUnhandledException += (s, e) =>
            {
                Console.WriteLine("FAIL " + e.Exception.GetType() + " " + e.Exception.Message + " " +
                                  e.Exception.StackTrace);
                Environment.Exit(1);
            };

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, e) =>
            {
                Console.WriteLine("Test WS MiB " + Process.GetCurrentProcess().WorkingSet64 / 1048576.0);
                timer.Stop();
                pet.Close();
            };
            pet.Loaded += (s, e) => pet.Dispatcher.BeginInvoke(new Action(() =>
                                                                          {
                                                                              pet.TestUi();
                                                                              timer.Start();
                                                                          }));
            app.Run(pet);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            return 1;
        }
        finally
        {
            try
            {
                if (Directory.Exists(testRoot))
                    Directory.Delete(testRoot, true);
            }
            catch
            {
            }
        }
    }
    static async Task Run()
    {
        string partial = "";
        using (var c = new CancellationTokenSource(5000))
        {
            string transcript = await Gateway.Listen(x => partial = x, c.Token, () => new byte[3200], 18895);
            Check(partial == "打开" && transcript == "打开画图", "Kalino protocol");
        }
        var api = new Options { Url = "http://127.0.0.1:18896/v1", Model = "mock", Key = "fake" };
        Check(await new Brain().Ask(api, "hi") == "pong", "AI chat");
        Check(await new Brain().AskStateless(api, new System.Collections.Generic.List<object> {
                  new { role = "user", content = "hi" }
              }) == "pong",
              "AI stateless agent request");
        var fetchedModels = await ModelCatalog.FetchRemoteModelsAsync(api.Url, api.Key);
        Check(fetchedModels.Count == 3 && fetchedModels.Contains("deepseek-chat") &&
                  ModelCatalog.DetectPresetIndex("https://api.deepseek.com/v1") == 1 &&
                  ModelCatalog.DetectPresetIndex("http://127.0.0.1:11434/v1") == 7,
              "model catalog provider detection and /models remote fetch");
        Check(await ModelCatalog.TestConnectionAsync(api) >= 0, "AI connection latency test");
        byte[] sampleWav = VoiceWav.WrapPcm16(new byte[3200], 16000);
        Check(sampleWav.Length == 3244 && sampleWav[0] == 'R' && sampleWav[1] == 'I' &&
                  sampleWav[8] == 'W' && sampleWav[9] == 'A',
              "WAV PCM16 encoder");
        Check(await VoiceWav.TranscribeAsync(api, sampleWav) == "打开记事本",
              "Whisper /audio/transcriptions client");
        Check(Pet.ComputeClickThroughExStyle(0, true) == 0x00080020 &&
                  Pet.ComputeClickThroughExStyle(0x00080020, false) == 0x00080000,
              "click-through WS_EX_LAYERED + WS_EX_TRANSPARENT flags");
        Check(Updater.ResolveRepo(new Options()) == "xingtongl5-cyber/mochi-pet",
              "updater default repo binding");
        Check(Updater.NormalizeRepo("demo/mochi") == "demo/mochi" &&
                  Updater.NormalizeRepo("https://github.com/demo/mochi.git") == "demo/mochi" &&
                  Updater.NormalizeRepo("not valid/repo/extra") == "",
              "updater repo normalization");
        Check(Updater.IsNewer("v9.9.9") && !Updater.IsNewer("v" + Updater.AppVersion) &&
                  !Updater.IsNewer("v0.0.1"),
              "updater semver comparison");
        var release = await Updater.CheckAsync("demo/mochi", "http://127.0.0.1:18896", "http://127.0.0.1:18896");
        Check(release.HasUpdate && release.Tag == "v9.9.9" && release.AssetName == "Mochi-Windows.zip",
              "updater GitHub release check");
        var fallbackRelease =
            await Updater.CheckAsync("demo/mochi-rl", "http://127.0.0.1:18896", "http://127.0.0.1:18896");
        Check(fallbackRelease.HasUpdate && fallbackRelease.Tag == "v9.9.9" &&
                  fallbackRelease.AssetUrl.EndsWith("/releases/download/v9.9.9/Mochi-Windows.zip"),
              "updater rate-limit redirect fallback");
        string fakeDir = Path.Combine(Path.GetTempPath(), "mochi-upd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fakeDir);
        try
        {
            File.WriteAllText(Path.Combine(fakeDir, "Mochi.exe"), "OLD-MOCHI-EXE");
            bool releasedHandle = false;
            string installed = await Updater.DownloadAndApplyAsync(release, fakeDir, () => releasedHandle = true);
            Check(releasedHandle && File.ReadAllText(installed) == "NEW-MOCHI-EXE-9.9.9" &&
                      File.ReadAllText(Path.Combine(fakeDir, "Mochi.exe.old")) == "OLD-MOCHI-EXE" &&
                      File.ReadAllText(Path.Combine(fakeDir, "WINDOWS.md")) == "release 9.9.9",
                  "updater download, swap, and rollback backup");
            Updater.CleanupPrevious(fakeDir);
            Check(!File.Exists(Path.Combine(fakeDir, "Mochi.exe.old")) &&
                      !Directory.Exists(Path.Combine(fakeDir, ".update")),
                  "updater post-restart cleanup");
        }
        finally
        {
            if (Directory.Exists(fakeDir))
                Directory.Delete(fakeDir, true);
        }
        var a = new Options { Relay = "http://127.0.0.1:17888", Room = Room.Token() };
        var b = new Options { Relay = a.Relay, Room = a.Room };
        a.Contacts = "B " + Friends.Code(b);
        b.Contacts = "A " + Friends.Code(a);
        using (var x = new Friends(a)) using (var y = new Friends(b))
        {
            var key = x.channels.Values.First();
            var raw = key.Encode(new Packet { msg = "hello" });
            Check(y.channels.Values.First().Decode(raw).msg == "hello", "ECDH");
            raw[17] ^= 1;
            Check(key.Decode(raw) == null, "tamper rejected");
            var result = new TaskCompletionSource<string>();
            var delivered = new TaskCompletionSource<bool>();
            x.Receipt = (id, seq) =>
            {
                if (seq == "sample")
                    delivered.TrySetResult(true);
            };
            await x.Send("好友 · B", "你好", "sample");
            var listen = y.Watch("好友 · A", (keyId, n, m, seq) => result.TrySetResult(m), Console.WriteLine);
            await Task.WhenAny(result.Task, Task.Delay(4000));
            Check(result.Task.IsCompleted && result.Task.Result == "你好", "relay queued");
            var reply = new TaskCompletionSource<string>();
            var watch = x.Watch("好友 · B", (keyId, n, m, seq) => reply.TrySetResult(m), Console.WriteLine);
            await Task.WhenAny(delivered.Task, Task.Delay(4000));
            Check(delivered.Task.IsCompleted, "relay delivery acknowledgement");
            await Task.Delay(300);
            await y.Send("好友 · A", "back");
            await Task.WhenAny(reply.Task, Task.Delay(4000));
            Check(reply.Task.IsCompleted && reply.Task.Result == "back", "relay live");
        }
        using (var r = new Room(a)) using (var s = new Room(b))
        {
            var result = new TaskCompletionSource<string>();
            s.Received = p => result.TrySetResult(p.msg);
            var task = s.Listen();
            r.Send("", "lan");
            await Task.WhenAny(result.Task, Task.Delay(3000));
            Check(result.Task.IsCompleted && result.Task.Result == "lan", "multicast");
        }
        // Zero-server ntfy transport + 1-click 8-char invite code pairing
        string invite = Pairing.GenerateCode();
        Check(Pairing.NormalizeCode(invite).Length == 8 && Pairing.NormalizeCode("invalid") == "",
              "invite code generation and normalization");
        var pa = new Options { Name = "小团", Relay = "http://127.0.0.1:18896/ntfy", Private = Friends.Create() };
        var pb = new Options { Name = "小满", Relay = "http://127.0.0.1:18896/ntfy", Private = Friends.Create() };
        using (var cts = new CancellationTokenSource(6000))
        {
            var hostTask = Pairing.HostAsync(pa, invite, cts.Token);
            await Task.Delay(250);
            var joinTask = Pairing.JoinAsync(pb, invite, cts.Token);
            var resA = await hostTask;
            var resB = await joinTask;
            Check(resA.Alias == "小满" && resA.PublicKey == Friends.Code(pb) &&
                      resB.Alias == "小团" && resB.PublicKey == Friends.Code(pa),
                  "1-click invite pairing key exchange");
            pa.Contacts = resA.Alias + " " + resA.PublicKey;
            pb.Contacts = resB.Alias + " " + resB.PublicKey;
        }
        using (var nx = new Friends(pa)) using (var ny = new Friends(pb))
        {
            var got = new TaskCompletionSource<string>();
            var ack = new TaskCompletionSource<bool>();
            nx.Receipt = (id, seq) =>
            {
                if (seq == "ntfy-seq")
                    ack.TrySetResult(true);
            };
            var watchY = ny.Watch("好友 · 小团", (k, n, m, seq) => got.TrySetResult(m), Console.WriteLine);
            var watchX = nx.Watch("好友 · 小满", (k, n, m, seq) => {}, Console.WriteLine);
            await Task.Delay(250);
            await nx.Send("好友 · 小满", "戳了戳你的团子 ✦", "ntfy-seq");
            await Task.WhenAny(got.Task, Task.Delay(4000));
            await Task.WhenAny(ack.Task, Task.Delay(4000));
            Check(got.Task.IsCompleted && got.Task.Result == "戳了戳你的团子 ✦" && ack.Task.IsCompleted,
                  "ntfy E2EE messaging, remote poke, and delivery receipt");
        }

        // Kalino-ported Windows desktop control engine unit tests
        Check(DesktopInput.NativeInputSize == (IntPtr.Size == 8 ? 40 : 28),
              "Win32 SendInput struct ABI size");
        Check(DesktopInput.ParseVk("ctrl") == 0x11 && DesktopInput.ParseVk("enter") == 0x0D &&
                  DesktopInput.ParseVk("a") == 0x41 && DesktopInput.ParseVk("f5") == 0x74,
              "keyboard VK parser");
        Check(!DesktopAccess.IsSecureDesktop() && !DesktopAccess.IsWindowElevated(IntPtr.Zero),
              "UAC secure desktop and UIPI elevation probes");
        int lw, lh;
        DesktopScreen.LogicalSize(out lw, out lh);
        Check(DesktopScreen.Scale() >= 1.0 && lw >= 320 && lh >= 240, "DPI logical screen metrics");
        DesktopScreen.CaptureJpegBase64(640, out lw, out lh); // warm up GDI+ once
        uint gdiSnapBefore = GuiObjects(0);
        string snapB64 = "";
        for (int s = 0; s < 3; s++)
            snapB64 = DesktopScreen.CaptureJpegBase64(640, out lw, out lh);
        byte[] snapBytes = Convert.FromBase64String(snapB64);
        uint gdiSnapAfter = GuiObjects(0);
        Check(snapBytes.Length > 500 && snapBytes[0] == 0xFF && snapBytes[1] == 0xD8 &&
                  (int)gdiSnapAfter - (int)gdiSnapBefore <= 2,
              "cursor-composited JPEG screen snapshot with zero GDI leak (" + gdiSnapBefore + "->" +
                  gdiSnapAfter + ")");

        var mockApps = new[] {
            new AppEntry { Name = "Notepad", LaunchTarget = "shell:AppsFolder\\notepad" },
            new AppEntry { Name = "Google Chrome", LaunchTarget = "shell:AppsFolder\\chrome" },
            new AppEntry { Name = "WeChat", LaunchTarget = "shell:AppsFolder\\wechat" }
        };
        Check(DesktopApps.MatchStartApp("记事本", mockApps).Name == "Notepad" &&
                  DesktopApps.MatchStartApp("chrome", mockApps).Name == "Google Chrome" &&
                  DesktopApps.MatchStartApp("微信", mockApps).Name == "WeChat" &&
                  DesktopApps.MatchStartApp("任意路径.exe", mockApps) == null &&
                  DesktopApps.MatchStartApp(@"C:\Windows\notepad.exe", mockApps) == null,
              "Start Menu app matching and raw-path rejection");
        var realStartApps = DesktopApps.ListStartMenuApps();
        Check(realStartApps != null && realStartApps.Count > 0,
              "live shell:AppsFolder enumeration (" + (realStartApps == null ? 0 : realStartApps.Count) + " apps)");
        var openWins = DesktopApps.ListWindows(true, 40);
        uint selfPid = (uint)Process.GetCurrentProcess().Id;
        Check(openWins.All(w => w.Pid != selfPid), "DWM window listing excludes self");
        var visibleWins = DesktopApps.ListWindows(false, 20);
        var swUia = Stopwatch.StartNew();
        var liveControls = visibleWins.Count > 0
                               ? DesktopControls.SnapshotWindowControls(visibleWins[0].Hwnd, 16, 450)
                               : new System.Collections.Generic.List<ControlInfo>();
        swUia.Stop();
        Check(liveControls != null && swUia.ElapsedMilliseconds < 1200,
              "bounded off-thread UI Automation probe (" + liveControls.Count + " controls in " +
                  swUia.ElapsedMilliseconds + "ms)");

        // Kalino safety gate tests: send / delete / pay / false-positives / shell commands / keypad exemption
        Func<string, string, SafetyVerdict> evalBtn = (lbl, role) =>
            DesktopSafety.Evaluate(
                new DesktopStep { Kind = "press", Target = "e1", Label = "点击按钮" },
                new ControlInfo { Role = role, Label = lbl, X = 10, Y = 10, W = 60, H = 30, Enabled = true },
                null, false);
        Check(evalBtn("发送", "push button").Category == "send" &&
                  evalBtn("Resend", "push button").Category == "send" &&
                  !evalBtn("Sender Name", "push button").NeedsConfirm &&
                  evalBtn("Delete", "menu item").Category == "delete" &&
                  !evalBtn("Eraser tool", "push button").NeedsConfirm &&
                  !evalBtn("Deleted Items", "push button").NeedsConfirm &&
                  evalBtn("确认付款", "push button").Category == "pay" &&
                  evalBtn("Checkout", "push button").Category == "pay" &&
                  !evalBtn("View payload", "push button").NeedsConfirm,
              "Kalino 3-tier safety gate word boundaries and false-positive resistance");

        Check(DesktopSafety.ActOfCombo("ctrl+enter") == "send" &&
                  DesktopSafety.ActOfCombo("shift+delete") == "delete" &&
                  DesktopSafety.ActOfCombo("ctrl+c") == "",
              "safety shortcut classification");
        Check(DesktopSafety.FindErasingCommand("npm run build && rm -rf dist") != "" &&
                  DesktopSafety.FindErasingCommand("git reset --hard HEAD") != "" &&
                  DesktopSafety.FindErasingCommand("Remove-Item -Recurse C:\\tmp") != "" &&
                  DesktopSafety.FindErasingCommand("visit a farm") == "" &&
                  DesktopSafety.FindErasingCommand("docker run --rm alpine") == "",
              "dangerous erasing command regex");

        var keypad = new System.Collections.Generic.List<ControlInfo>();
        for (int d = 0; d <= 9; d++)
        {
            int col = d == 0 ? 1 : (d - 1) % 3;
            int row = d == 0 ? 3 : (d - 1) / 3;
            keypad.Add(new ControlInfo {
                Role = "push button", Label = d.ToString(),
                X = 100 + col * 50, Y = 200 + row * 40, W = 44, H = 34, Enabled = true
            });
        }
        var calcDel = new ControlInfo { Role = "push button", Label = "Delete", X = 250, Y = 200, W = 44, H = 34, Enabled = true };
        var acctDel = new ControlInfo { Role = "push button", Label = "Delete Account", X = 250, Y = 200, W = 90, H = 34, Enabled = true };
        var clickDel = new DesktopStep { Kind = "press", Target = "e11", Label = "删除" };
        Check(!DesktopSafety.Evaluate(clickDel, calcDel, keypad, false).NeedsConfirm &&
                  DesktopSafety.Evaluate(clickDel, calcDel, null, false).NeedsConfirm &&
                  DesktopSafety.Evaluate(clickDel, acctDel, keypad, false).NeedsConfirm,
              "calculator keypad Delete exemption");

        var parsed = DesktopStep.Parse("```json\n{\"kind\":\"seq\",\"label\":\"输入并发送\",\"args\":{\"steps\":[{\"kind\":\"type\",\"args\":{\"text\":\"rm -rf build\"}},{\"kind\":\"keys\",\"args\":{\"combo\":\"ctrl+enter\"}}]}}\n```");
        var seqVerdict = DesktopSafety.Evaluate(parsed, null, null, true);
        Check(parsed.SubSteps.Count == 2 && seqVerdict.NeedsConfirm &&
                  seqVerdict.Reason.Contains("rm -rf build") && seqVerdict.Reason.Contains("ctrl+enter"),
              "DesktopStep JSON parser and seq batch safety verdict");
        bool badUrlRejected = false;
        try { DesktopStep.Parse("{\"kind\":\"open_url\",\"args\":{\"url\":\"file:///C:/Windows/win.ini\"}}"); }
        catch { badUrlRejected = true; }
        bool nestedSeqRejected = false;
        try { DesktopStep.Parse("{\"kind\":\"seq\",\"args\":{\"steps\":[{\"kind\":\"press\",\"target\":\"e1\"}]}}"); }
        catch { nestedSeqRejected = true; }
        Check(badUrlRejected && nestedSeqRejected, "DesktopStep schema security validation");
    }
}
partial class Pet
{
    static readonly bool saveShots = Environment.GetEnvironmentVariable("MOCHI_SHOTS") == "1";
    void Pump()
    {
        Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => {}));
    }
    void TestNewFeatures()
    {
        Test.Step("begin feature tests");
        if (!QuietHour(0, 23, 7) || QuietHour(12, 23, 7) || QuietHour(12, 12, 12))
            throw new Exception("quiet");
        if (NormalizeTask("十分钟后提醒我喝水") != "提醒10分钟喝水" ||
            NormalizeTask("团子请帮我专注二十五分钟") != "专注25分钟" ||
            NormalizeTask("请打开 画图。") != "打开画图")
            throw new Exception("speech normalization");
        using (var pixels = new System.Drawing.Bitmap(48, 48))
        {
            using (var g = System.Drawing.Graphics.FromImage(pixels))
            {
                g.Clear(System.Drawing.Color.SkyBlue);
                g.FillRectangle(System.Drawing.Brushes.ForestGreen, 0, 24, 48, 24);
                if (!Scene.Describe(pixels).Contains("草地"))
                    throw new Exception("landscape");
                g.Clear(System.Drawing.Color.Black);
                if (!Scene.Describe(pixels).Contains("暗"))
                    throw new Exception("night");
            }
        }
        o.Shortcuts.Add("示例目录", Environment.SystemDirectory);
        if (Resolve("打开示例目录") == null || Commands(false).Contains("打开示例目录"))
            throw new Exception("local shortcut");
        o.Alarms.Add(new Alarm { When = DateTime.UtcNow.AddMinutes(15).Ticks, Message = "起身伸个懒腰",
                                 Focus = true });
        o.Save();
        if (!Focusing || Options.Load().Alarms.Count != 1)
            throw new Exception("focus");
        Routines();
        Shot("routines");
        o.Alarms[0].When = DateTime.UtcNow.AddSeconds(-2).Ticks;
        CheckTimers();
        if (Focusing || Options.Load().Alarms.Count != 0)
            throw new Exception("expired");
        o.Shortcuts.Clear();
        history.Add("我    今天寄出的信到哪里了？");
        history.Add("团子    刚过云朵邮局，再翻过两座小山就到啦。");
        Chat();
        Shot("chatroom");
        history.Clear();
        Companion();
        Shot("companion");
        Config(true);
        Shot("social");
        o.MuteMail = true;
        o.KeepMail = true;
        var key = RoomKey("");
        var item = Record(key, "房间", "今天下班后一起去公园吗？", true, "test-out");
        Delivered(key, item.Seq);
        Incoming(key, "小满", "去呀！我带上相机。", "test-a");
        Incoming(key, "小满", "去呀！我带上相机。", "test-a");
        Incoming(key, "小满", "六点钟，老地方见。", "test-b");
        if (Unread != 2 || mail.Count != 3 || item.State != "已送达")
            throw new Exception("messages");
        mail.Clear();
        LoadLetters();
        if (mail.Count != 3 || Unread != 2 || mail[0].Body != "六点钟，老地方见。")
            throw new Exception("mail DPAPI");
        room = new Room(o, false);
        Inbox();
        Shot("inbox");
        Conversation(key);
        Shot("thread");
        if (Unread != 0)
            throw new Exception("read status");
        dialog.Close();
        room.Dispose();
        room = null;
        mail.Clear();
        o.MuteMail = false;
        o.KeepMail = false;
        UpdateBadge();
        Console.WriteLine("PASS timing, command grammar, local scene, private shortcuts, encrypted " +
                          "history, unread, replies");
    }
    void Shot(string n)
    {
        dialog.UpdateLayout();
        var im = new System.Windows.Media.Imaging.RenderTargetBitmap(
            752, 532, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        im.Render(dialog);
        if (!saveShots)
            return;
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(im));
        using (var file = File.Create("dist/" + n + ".png")) enc.Save(file);
    }
    static System.Collections.Generic.IEnumerable<T> Controls<T>(DependencyObject root)
        where T : DependencyObject
    {
        if (root is T)
            yield return (T)root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var item in Controls<T>(VisualTreeHelper.GetChild(root, i)))
                yield return item;
    }
    void ClickControl(string title)
    {
        dialog.UpdateLayout();
        var button = Controls<Button>(dialog).Single(b => b.Content as string == title);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    void TestPreferences()
    {
        Test.Step("begin preference and interaction tests");
        Menu();
        dialog.UpdateLayout();
        var slider = Controls<Slider>(dialog).Single();
        slider.Value = 85;
        if (o.Size != 85 || !Controls<TextBlock>(dialog).Any(t => t.Text == "85%"))
            throw new Exception("Scale binding");
        slider.Value = 100;
        ClickControl("浅色");
        if (Styles.dark || Options.Load().Theme != 1)
            throw new Exception("Theme save");
        ClickControl("深色");
        if (!Styles.dark || Options.Load().Theme != 2)
            throw new Exception("Dark theme");
        Settings();
        dialog.UpdateLayout();
        var modelCombo = Controls<ComboBox>(dialog).Skip(1).First();
        modelCombo.Text = "test-model";
        var inputs = Controls<TextBox>(dialog).ToArray();
        inputs.Last().Text = "https://github.com/demo/mochi.git";
        Controls<PasswordBox>(dialog).Single().Password = "fake";
        if (!Controls<Button>(dialog).Any(b => b.Content as string == "拉取可用模型") ||
            !Controls<Button>(dialog).Any(b => b.Content as string == "测试连接") ||
            !Controls<Button>(dialog).Any(b => b.Content as string == "检查并更新") ||
            !Controls<Button>(dialog).Any(b => b.Content as string == "打开发布页"))
            throw new Exception("Settings model/update controls missing");
        ClickControl("保存设置");
        var saved = Options.Load();
        if (saved.Key != "fake" || saved.Model != "test-model" || saved.Theme != 2 ||
            saved.UpdateRepo != "demo/mochi")
            throw new Exception("model save");
        Settings();
        ClickControl("陪伴与节能");
        dialog.UpdateLayout();
        var toggles = Controls<CheckBox>(dialog).ToArray();
        var combos = Controls<ComboBox>(dialog).ToArray();
        if (toggles.Length != 10 || combos.Length != 3)
            throw new Exception("Companion controls: " + toggles.Length);
        foreach (var c in toggles)
        {
            var dot = (FrameworkElement)c.Template.FindName("dot", c);
            if ((dot.HorizontalAlignment == HorizontalAlignment.Right) != (c.IsChecked == true))
                throw new Exception("Toggle position");
        }
        toggles[0].IsChecked = false;
        Pump();
        if (!combos[0].IsLoaded)
            throw new Exception("Combo not loaded");
        combos[0].IsDropDownOpen = true;
        Pump();
        dialog.UpdateLayout();
        if (!((System.Windows.Controls.Primitives.Popup)combos[0].Template.FindName("PART_Popup", combos[0]))
                 .IsOpen)
            throw new Exception("Combo popup");
        if (!HasOpenDropDown(dialog))
            throw new Exception("Open dropdown detection");
        combos[0].SelectedIndex = 2;
        combos[0].IsDropDownOpen = false;
        if (HasOpenDropDown(dialog))
            throw new Exception("Closed dropdown detection");
        combos[1].SelectedIndex = 21;
        ClickControl("保存偏好");
        saved = Options.Load();
        if (saved.Talk || saved.TalkMinutes != 15 || saved.QuietFrom != 21 || saved.Model != "test-model")
            throw new Exception("Companion save");
        Companion();
        ClickControl("好友与局域网");
        dialog.UpdateLayout();
        Controls<Expander>(dialog).Single().IsExpanded = true;
        ClickControl("生成随机房间码");
        if (!Controls<TextBox>(dialog).Any(t => t.Text.Length >= 16))
            throw new Exception("Room generator");
        InviteFriend();
        dialog.UpdateLayout();
        JoinFriend();
        dialog.UpdateLayout();
        // Verify VPet-style hit zones, continuous petting strokes, and Bond progression
        if (ClassifyHit(new Point(90, 30), 180, 176) != HitZone.Head ||
            ClassifyHit(new Point(90, 80), 180, 176) != HitZone.Cheek ||
            ClassifyHit(new Point(20, 130), 180, 176) != HitZone.Tail ||
            ClassifyHit(new Point(90, 130), 180, 176) != HitZone.Body)
            throw new Exception("Hit zones");
        bool rubbed = false;
        for (int k = 0; k < 6; k++)
            rubbed |= DetectPettingWave(new Point(k % 2 == 0 ? 40 : 140, 36), 180, 176);
        if (!rubbed)
            throw new Exception("Petting wave detection");
        var bLvl = Bond.Evaluate(120);
        if (bLvl.Level < 6 || bLvl.Title != "云朵送信官")
            throw new Exception("Bond level progression");
        int beforeFish = o.Fish;
        o.Fish = 5;
        FeedSnack("热牛奶", 2, 14, 18, 4, "测试零食", 7);
        if (o.Fish != 3)
            throw new Exception("Snack fish deduction");
        o.Fish = beforeFish;
        // Verify multi-character library, switching, custom create/export/import/delete, window snap, AudioMeter
        var allChars = Characters.LoadAll();
        if (allChars.Count < 3 || !allChars.Any(c => c.Id == "yuzu") || !allChars.Any(c => c.Id == "sora"))
            throw new Exception("Built-in characters missing");
        ApplyCharacter("yuzu", false);
        if (CurrentChar.Name != "柚子" || ActiveAccessory != "ribbon" || o.CharacterId != "yuzu")
            throw new Exception("Character switch failed");
        CharacterHub();
        Shot("characters");
        var custom = Characters.CreateCustom("测试猫", "测试搭子", "你是测试猫", "", "crown");
        string tmpZip = Path.Combine(Path.GetTempPath(), "mochi-char-export-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            Characters.ExportZip(custom, tmpZip);
            Characters.DeleteCustom(custom);
            var reimported = Characters.ImportZip(tmpZip);
            if (reimported.Name != "测试猫" || reimported.Accessory != "crown")
                throw new Exception("Character zip roundtrip failed");
            Characters.DeleteCustom(reimported);
        }
        finally
        {
            if (File.Exists(tmpZip))
                File.Delete(tmpZip);
        }
        ApplyCharacter("mochi", false);
        double snapTop;
        if (!ComputeWindowSnap(new Rect(200, 320, 800, 500), new Rect(0, 0, 1920, 1040), 400, -40, 280, 379,
                               out snapTop) ||
            Math.Abs(snapTop - (320 - 379 + 12)) > 0.1)
            throw new Exception("Window top snap valid case");
        if (ComputeWindowSnap(new Rect(0, 0, 1920, 1040), new Rect(0, 0, 1920, 1040), 400, 0, 280, 379,
                              out snapTop))
            throw new Exception("Window top snap should reject maximized window");
        using (var meter = new AudioMeter())
        {
            float pk = meter.Peak();
            if (pk < 0f || pk > 2f)
                throw new Exception("AudioMeter peak out of range: " + pk);
        }
        // Verify click-through toggle visual state, VPet jobs/achievements, toy ball, and RPS game
        SetClickThrough(true);
        if (!clickThrough || Math.Abs(cat.Opacity - 0.50) > 0.05)
            throw new Exception("Click-through enable visual state");
        SetClickThrough(false);
        if (clickThrough || Math.Abs(cat.Opacity - 1.0) > 0.05)
            throw new Exception("Click-through disable visual state");
        int fishBeforeJob = o.Fish;
        StartActivity("express");
        if (activeJob == null || activityPill.Visibility != Visibility.Visible)
            throw new Exception("VPet activity start");
        StopActivity(true);
        if (activeJob != null || o.Fish != fishBeforeJob + 3 || o.JobsDone < 1 ||
            !UnlockedAchievements(o).Any(a => a.Contains("勤劳小邮差")))
            throw new Exception("VPet activity completion and achievement");
        ToggleToyBall();
        if (toyBall == null)
            throw new Exception("Toy ball spawn");
        ToggleToyBall();
        if (toyBall != null)
            throw new Exception("Toy ball close");
        RockPaperScissors();
        Shot("rps");
        if (!Controls<Button>(dialog).Any(b => b.Content as string == "石头"))
            throw new Exception("RPS UI missing");
        Chat(false);
        dialog.UpdateLayout();
        if (!Controls<Button>(dialog).Any(b => b.Content as string == "本地语音") ||
            !Controls<Button>(dialog).Any(b => b.Content as string == "系统听写") ||
            !Controls<Button>(dialog).Any(b => b.Content as string == "云端语音") ||
            !Controls<ComboBox>(dialog).Any())
            throw new Exception("Chat voice and quick model switcher controls missing");
        if (Resolve("丢球") == null || Resolve("开始打工") == null || Resolve("猜拳") == null ||
            Resolve("开启鼠标穿透") == null)
            throw new Exception("Play/click-through local commands missing");
        Console.WriteLine("PASS scale, themes, model, companion, switch positions, dropdown, LAN expander, " +
                          "pairing UI, petting zones, bond progression, character hub, window snap, audio meter " +
                          "and settings persistence");
    }
    void TestEdgeCases()
    {
        Test.Step("begin DPI, solid fallback, long contacts, restore, and leak tests");
        // 1. DPI & negative multi-monitor rounding check (100%, 125%, 150%)
        var b100 = GlassHost.ComputeBounds(new Point(100, 50), new Point(820, 550), 720);
        if (b100.Width != 720 || b100.Height != 500 || b100.Diameter != 32)
            throw new Exception("100% DPI bounds");
        var b125 = GlassHost.ComputeBounds(new Point(125.4, 62.6), new Point(1025.4, 687.6), 720);
        if (b125.X != 125 || b125.Y != 63 || b125.Width != 900 || b125.Height != 625 || b125.Diameter != 40)
            throw new Exception("125% DPI bounds");
        var bNeg = GlassHost.ComputeBounds(new Point(-1200.6, -20.4), new Point(-120.6, 729.6), 720);
        if (bNeg.X != -1201 || bNeg.Y != -20 || bNeg.Width != 1080 || bNeg.Height != 750 || bNeg.Diameter != 48)
            throw new Exception("150% negative monitor bounds");

        // 2. Solid fallback (Windows transparency disabled) in light & dark modes
        Styles.ForceTransparency = false;
        try
        {
            foreach (int theme in new[] { 1, 2 })
            {
                o.Theme = theme;
                Menu();
                Pump();
                Shot("solid-home-" + theme);
                Settings();
                Pump();
                Shot("solid-settings-" + theme);
                dialog.Close();
            }
        }
        finally
        {
            Styles.ForceTransparency = null;
        }

        // 3. Long contacts list scrolling & edit action
        var lines = Enumerable.Range(1, 10)
                        .Select(i => "联系人" + i + " " + Friends.Code(new Options { Private = Friends.Create() }))
                        .ToArray();
        o.Contacts = string.Join("\n", lines);
        Config(true);
        Pump();
        dialog.UpdateLayout();
        var editButtons = Controls<Button>(dialog).Where(b => b.Content as string == "编辑").ToArray();
        if (editButtons.Length != 10)
            throw new Exception("Long contacts count: " + editButtons.Length);
        var scroller = Controls<ScrollViewer>(dialog).First();
        if (scroller.ScrollableHeight <= 0)
            throw new Exception("Long contacts did not become scrollable");
        Shot("contacts-long");
        editButtons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        dialog.UpdateLayout();
        if (Controls<Button>(dialog).Count(b => b.Content as string == "编辑") != 9)
            throw new Exception("Contact edit remove");
        o.Contacts = "";
        dialog.Close();

        // 4. Restore default appearance (恢复团子)
        Cat.Video("");
        o.Clip = "missing.mochi";
        o.Skin = "missing.png";
        Settings();
        ClickControl("恢复团子");
        if (o.Clip != "" || o.Skin != "")
            throw new Exception("Restore cleared options");
        if (File.Exists(Cat.BundledPath) && Cat.ClipCount != 8)
            throw new Exception("Restore bundled clips");
        dialog.Close();

        // 5. Measure page-switch reuse latency & repeated open/close resource release
        var sw = Stopwatch.StartNew();
        Settings();
        long tOpenGlass = sw.ElapsedMilliseconds;
        sw.Restart();
        Companion();
        long tSwitchGlass = sw.ElapsedMilliseconds;
        Pump();
        dialog.Close();
        Console.WriteLine("Timing glass: initial open={0}ms, page switch={1}ms", tOpenGlass, tSwitchGlass);

        Pump();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        uint gdiBefore = Test.GuiObjects(0);
        uint userBefore = Test.GuiObjects(1);
        for (int i = 0; i < 6; i++)
        {
            Menu();
            Settings();
            Companion();
            Config(true);
            dialog.Close();
        }
        Pump();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        uint gdiAfter = Test.GuiObjects(0);
        uint userAfter = Test.GuiObjects(1);
        int gdiDelta = (int)gdiAfter - (int)gdiBefore;
        int userDelta = (int)userAfter - (int)userBefore;
        Console.WriteLine("Resource check (6 full open/close, 24 pages): GDI {0}->{1} ({2:+#;-#;0}), USER {3}->{4} ({5:+#;-#;0})",
                          gdiBefore, gdiAfter, gdiDelta, userBefore, userAfter, userDelta);
        if (gdiDelta > 10 || userDelta > 10)
            throw new Exception("GUI resource leak detected");
        Console.WriteLine("PASS DPI bounds, solid fallback, long contacts scroll, restore skin, and resource release");
    }
    public void TestUi()
    {
        o.Theme = 1;
        TestNewFeatures();
        foreach (var cmd in Commands())
            if (Resolve(cmd) == null)
                throw new Exception(cmd);
        if (Resolve("打开任意路径.exe") != null)
            throw new Exception();
        if (Resolve("按下ctrl+c") == null || Resolve("输入hello") == null)
            throw new Exception("local keyboard/text resolve");
        Test.Step("render light pages");
        Menu();
        Shot("home");
        if (File.Exists(Cat.BundledPath))
        {
            if (Cat.ClipCount != 8)
                throw new Exception("missing animation");
            Gallery();
            Shot("gallery");
            Console.WriteLine("PASS auto-loaded all eight Muse clips");
        }
        Game();
        Shot("game");
        Chat();
        Shot("chat");
        Inbox();
        Shot("friends");
        Settings();
        Shot("settings");
        Tools();
        Shot("tools");
        if (!Controls<Button>(dialog).Any(b => b.Content as string == "AI 执行任务") ||
            !Controls<Button>(dialog).Any(b => b.Content as string == "探测桌面控件") ||
            Controls<CheckBox>(dialog).Count() != 2)
            throw new Exception("Tools AI control panel missing");
        Test.Step("render dark pages");
        o.Theme = 2;
        Menu();
        Shot("home-dark");
        Companion();
        Shot("companion-dark");
        Settings();
        Shot("settings-dark");
        Config(true);
        Shot("social-dark");
        Tools();
        Shot("tools-dark");
        Inbox();
        Shot("inbox-dark");
        Chat();
        Shot("chat-dark");
        Routines();
        Shot("routines-dark");
        TestPreferences();
        TestEdgeCases();
        if (dialog != null)
            dialog.Close();
        Console.WriteLine("PASS UI and " + Commands().Length + " actions");
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(
            280, 379, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        UpdateLayout();
        image.Render(this);
        if (saveShots)
        {
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using (var f = File.Create("dist/preview.png")) png.Save(f);
        }
        Test.Step("UI tests finished");
    }
}
