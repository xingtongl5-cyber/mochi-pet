using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Speech.Recognition;
using System.Text.RegularExpressions;
using System.IO;
using System.Windows.Threading;
partial class Pet
{
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    static extern bool ShowWindowAsync(IntPtr h, int mode);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr z, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")]
    static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    static string[] apps = { "记事本",     "计算器",   "画图",       "资源管理器",
                             "任务管理器", "截图工具", "字符映射表", "放大镜" };
    static string[] files = { "notepad.exe", "calc.exe",         "mspaint.exe", "explorer.exe",
                              "Taskmgr.exe", "SnippingTool.exe", "charmap.exe", "Magnify.exe" };
    static string[] folders = { "桌面", "文档", "图片", "音乐", "视频", "下载" };
    static Environment.SpecialFolder[] known = { Environment.SpecialFolder.DesktopDirectory,
                                                 Environment.SpecialFolder.MyDocuments,
                                                 Environment.SpecialFolder.MyPictures,
                                                 Environment.SpecialFolder.MyMusic,
                                                 Environment.SpecialFolder.MyVideos };
    static string[] settings = { "系统设置", "显示设置", "声音设置",  "蓝牙设置",
                                 "网络设置", "壁纸设置", "麦克风设置" };
    static string[] links = { "ms-settings:",
                              "ms-settings:display",
                              "ms-settings:sound",
                              "ms-settings:bluetooth",
                              "ms-settings:network",
                              "ms-settings:personalization-background",
                              "ms-settings:privacy-microphone" };
    string[] Commands(bool local = true)
    {
        return apps.Concat(folders)
            .Concat(settings)
            .Select(x => "打开" + x)
            .Concat(new[] { "专注25分钟", "休息5分钟", "报时", "追鼠标", "喂小鱼", "跳舞", "本地看看壁纸" })
            .Concat(local ? o.Shortcuts.Keys.Select(k => "打开" + k) : Enumerable.Empty<string>())
            .ToArray();
    }
    bool running, stop;
    void Voice(TextBox text, TextBlock status)
    {
        try
        {
            var info = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(
                i => i.Culture.TwoLetterISOLanguageName == "zh");
            if (info == null)
            {
                status.Text = "未安装中文离线识别包。可用下方系统听写。";
                return;
            }
            var mic = new SpeechRecognitionEngine(info);
            var g = new GrammarBuilder { Culture = info.Culture };
            StopReading();
            g.Append(new Choices(
                Commands()
                    .Concat(new[] { "五分钟后提醒我喝水", "十分钟后提醒我休息", "专注二十五分钟" })
                    .ToArray()));
            mic.LoadGrammar(new Grammar(g));
            mic.InitialSilenceTimeout = TimeSpan.FromSeconds(6);
            bool done = false;
            Action finish = () =>
            {
                if (done)
                    return;
                done = true;
                mic.Dispose();
            };
            OnLeave(finish);
            mic.RecognizeCompleted += (s, e) => Dispatcher.BeginInvoke(new Action(
                () =>
                {
                    if (done)
                        return;
                    if (!e.Cancelled && e.Error == null && e.Result != null && e.Result.Confidence >= .45)
                    {
                        text.Text = e.Result.Text;
                        status.Text = "听到了，检查文字后再发送。";
                    }
                    else
                        status.Text = "没有听清，请再试一次。";
                    finish();
                }));
            try
            {
                mic.SetInputToDefaultAudioDevice();
                mic.RecognizeAsync(RecognizeMode.Single);
                status.Text = "正在听一句指令，例如“打开画图”。关闭窗口停止。";
            }
            catch
            {
                finish();
                throw;
            }
        }
        catch
        {
            status.Text = "无法使用麦克风，请检查语音包和麦克风权限。";
        }
    }
    void SpeechButtons(StackPanel p, TextBox t)
    {
        var status = Txt("离线指令需要中文语音包，系统听写可能联网。", 12, Soft);
        status.Margin = new Thickness(0, 5, 0, 5);
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        p.Children.Add(buttons);
        p.Children.Add(status);
        Kalino(buttons, t, status);
        buttons.Children.Add(Btn("离线指令", () => Voice(t, status), Mint, Ink));
        buttons.Children.Add(Btn("系统听写",
                                 () =>
                                 {
                                     t.Focus();
                                     if (!t.IsKeyboardFocused)
                                         return;
                                     keybd_event(91, 0, 0, UIntPtr.Zero);
                                     keybd_event(72, 0, 0, UIntPtr.Zero);
                                     keybd_event(72, 0, 2, UIntPtr.Zero);
                                     keybd_event(91, 0, 2, UIntPtr.Zero);
                                 },
                                 Mint, Ink));
    }
    void Tools()
    {
        var p = Panel("电脑操作");
        var tabs = new Grid();
        int prevIndex=-1;
        p.Children.Add(tabs);
        var actions =
            new System.Windows.Controls.Primitives.UniformGrid { Columns = 3,
                                                                 Margin = new Thickness(0, 8, 0, 4) };
        p.Children.Add(actions);
        Action<int> render = null;
        render = index =>
        {
            tabs.Children.Clear();
            actions.Children.Clear();
            var groups = new[] { "应用", "文件夹", "系统", "小助手" };
            tabs.Children.Add(Segments(groups,index,slot=>render(slot),prevIndex));
            prevIndex=index;
            var offsets = new[] { 0, 8, 14, 21, 28 };
            foreach (var cmd in Commands().Skip(offsets[index]).Take(offsets[index + 1] - offsets[index]))
            {
                string q = cmd;
                actions.Children.Add(Btn(q.Replace("打开", ""),
                                         () =>
                                         {
                                             dialog.Close();
                                             Plan(q);
                                         },
                                         Mint, Ink));
            }
        };
        render(0);
        p.Children.Add(Row(Btn("快捷任务与提醒", Routines, Mint, Ink, "\uE823"),
                           Btn("用语音下指令", Chat, Apricot, Ink, "\uE720")));
        if (running)
            ButtonFor(p, "停止剩余操作", () => stop = true);
        Label(p, "选择已打开的窗口 · 标题只在本机显示");
        var windows = new ComboBox { Padding = new Thickness(6) };
        p.Children.Add(windows);
        foreach (var proc in Process.GetProcesses())
            using (proc)
            try
            {
                if (proc.Id != Process.GetCurrentProcess().Id && proc.MainWindowHandle != IntPtr.Zero &&
                    proc.MainWindowTitle != "")
                    windows.Items.Add(
                        new ComboBoxItem { Content = proc.MainWindowTitle,
                                           Tag = Tuple.Create(proc.Id, proc.MainWindowHandle) });
            }
            catch
            {
            }
        if (windows.Items.Count > 0)
            windows.SelectedIndex = 0;
        var ops = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3,
                                                                       Margin = new Thickness(0, 8, 0, 0) };
        p.Children.Add(ops);
        foreach (var op in new[] { "切换到", "最小化", "最大化", "恢复", "靠左半屏", "靠右半屏" })
            ops.Children.Add(
                Btn(op,
                    () =>
                    {
                        var item = windows.SelectedItem as ComboBoxItem;
                        if (item == null)
                            return;
                        var tag = (Tuple<int, IntPtr>)item.Tag;
                        dialog.Close();
                        if (!Allow(op + "  ·  " + item.Content + "？"))
                            return;
                        try
                        {
                            using (var proc = Process.GetProcessById(tag.Item1))
                            {
                                var h = proc.MainWindowHandle;
                                if (h == IntPtr.Zero || h != tag.Item2 ||
                                    proc.MainWindowTitle != (string)item.Content)
                                    throw new Exception();
                                if (op == "切换到")
                                {
                                    ShowWindowAsync(h, 9);
                                    if (!SetForegroundWindow(h))
                                        throw new Exception();
                                }
                                else if (op.StartsWith("靠"))
                                {
                                    var area = System.Windows.Forms.Screen.FromHandle(h).WorkingArea;
                                    ShowWindowAsync(h, 9);
                                    if (!SetWindowPos(h, IntPtr.Zero,
                                                      area.Left + (op == "靠左半屏" ? 0 : area.Width / 2),
                                                      area.Top, area.Width / 2, area.Height, 4))
                                        throw new Exception();
                                }
                                else
                                    ShowWindowAsync(h, op == "最小化" ? 6 : op == "最大化" ? 3 : 9);
                            }
                        }
                        catch
                        {
                            Say("窗口状态已变或权限不足，请重新选择。");
                        }
                    },
                    Mint, Ink));
        Label(p, "在聊天里可以连续下达多条指令，按 Esc 停止后续步骤。");
    }
    static void Shell(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
    Action Resolve(string q)
    {
        string key = NormalizeTask(q);
        if (key.StartsWith("打开") || key.StartsWith("启动"))
        {
            var n = key.Substring(2);
            string custom;
            if (o.Shortcuts.TryGetValue(n, out custom))
                return () => OpenLocal(custom);
            int i = Array.IndexOf(apps, n);
            if (i >= 0)
                return () => Process.Start(new ProcessStartInfo(PathToApp(i)) { UseShellExecute = false });
            int j = Array.IndexOf(folders, n);
            if (j >= 0)
                return () =>
                {
                    var path = j == 5 ? System.IO.Path.Combine(
                                            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                                            "Downloads")
                                      : Environment.GetFolderPath(known[j]);
                    if (!Directory.Exists(path))
                        throw new IOException();
                    Shell(path);
                };
            int k = Array.IndexOf(settings, n);
            if (k >= 0)
                return () => Shell(links[k]);
        }
        if (key.StartsWith("搜索") && key.Length > 2)
            return () => Shell("https://www.bing.com/search?q=" +
                               Uri.EscapeDataString(key.Substring(2).Trim()));
        if (key == "报时")
            return () => Say("现在是 " + DateTime.Now.ToString("HH:mm"));
        if (key == "追鼠标")
            return Chase;
        if (key == "喂小鱼")
            return Feed;
        if (key == "跳舞")
            return () => cat.Play(2);
        if (key == "本地看看壁纸")
            return () => Wallpaper(false);
        var match = Regex.Match(key, @"^(提醒|专注|休息)([0-9]{1,3})分钟(.*)$");
        if (match.Success && int.Parse(match.Groups[2].Value) > 0)
            return () => Remind(int.Parse(match.Groups[2].Value), match.Groups[3].Value,
                                match.Groups[1].Value == "专注");
        return null;
    }
    static string PathToApp(int i)
    {
        return System.IO.Path.Combine(i == 3 ? Environment.GetFolderPath(Environment.SpecialFolder.Windows)
                                             : Environment.SystemDirectory,
                                      files[i]);
    }
    bool Plan(string q)
    {
        var lines = Regex
                        .Split(q.Trim().TrimEnd('。', '！'),
                               @"(?:[，,；;]\s*|然后|接着|再(?=打开|启动|休息|专注|提醒))")
                        .Where(x => x.Trim() != "")
                        .Select(x => x.Trim())
                        .ToArray();
        var steps = lines.Select(Resolve).ToArray();
        if (steps.Length == 0 || steps.All(x => x == null))
            return false;
        if (steps.Length > 8 || steps.Contains(null))
        {
            Say("最多八步，有未识别的操作时整组取消。");
            return true;
        }
        if (running)
        {
            Say("先等当前操作结束吧～");
            return true;
        }
        var preview = lines
                          .Select(x =>
                                  {
                                      var key = NormalizeTask(x);
                                      string path;
                                      return key.StartsWith("打开") &&
                                                     o.Shortcuts.TryGetValue(key.Substring(2), out path)
                                                 ? key + "   " + path
                                                 : key;
                                  })
                          .ToArray();
        if (Allow("执行以下操作？执行中按 Esc 停止后续步骤。\n\n" +
                  string.Join("\n", preview.Select((x, i) => (i + 1) + "  " + x))))
            Execute(steps);
        return true;
    }
    async void Execute(Action[] steps)
    {
        running = true;
        stop = false;
        try
        {
            GetAsyncKeyState(27);
            foreach (var act in steps)
            {
                for (int i = 0; i < 12; i++)
                {
                    await Task.Delay(45);
                    if (stop || GetAsyncKeyState(27) != 0)
                    {
                        Say("后续步骤已取消。");
                        return;
                    }
                }
                cat.Play(4);
                act();
                if (timerRefresh != null)
                    timerRefresh();
            }
        }
        catch
        {
            Say("操作未完成，后续步骤已停止。");
        }
        finally
        {
            running = false;
        }
    }
    int fish;
    void Feed()
    {
        o.Love++;
        SaveQuiet();
        fish++;
        cat.Play(7);
        Say(fish % 3 == 0 ? "吃饱啦！奖励你一段猫猫舞～" : "咔嚓！今天的小鱼 +1  ·  " + fish);
        if (fish % 3 == 0)
            LaterDance();
    }
    async void LaterDance()
    {
        await Task.Delay(3200);
        cat.Play(2);
    }
    bool chasing;
    async void Chase()
    {
        if (chasing)
        {
            chasing = false;
            return;
        }
        chasing = true;
        cat.Running(true);
        Say("十秒内让我抓住你的鼠标！");
        var origin = new Point(Left, Top);
        for (int i = 0; i < 250 && chasing && IsVisible; i++)
        {
            var target = Mouse.GetPosition(this);
            var dx = target.X - 140;
            var dy = target.Y - 240;
            var len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 33 && i > 15)
            {
                cat.Play(2);
                Say("抓到了！这只小老鼠归我啦。");
                break;
            }
            if (cat.Hold != 9 && i % 32 == 0)
                cat.Play(3);
            var area = SystemParameters.WorkArea;
            Left = Math.Max(area.Left - 55, Math.Min(area.Right - 225, Left + dx * 9 / Math.Max(9, len)));
            Top = Math.Max(area.Top - 110, Math.Min(area.Bottom - Height, Top + dy * 9 / Math.Max(9, len)));
            await Task.Delay(40);
        }
        cat.Running(false);
        if (chasing)
        {
            Left = origin.X;
            Top = origin.Y;
        }
        chasing = false;
    }
}
partial class Pet
{
    async void Suggest(TextBox input)
    {
        string request = input.Text.Trim();
        if (request == "" || busy)
            return;
        var w = dialog;
        int token = pageSeq;
        busy = true;
        try
        {
            input.IsEnabled = false;
            string prompt = "将用户请求拆成最多8个允许的操作。只返回以中文逗号分隔的操作名称，不要解释，不" +
                            "支持时仅返回无。可选操作：" + string.Join("、", Commands(false)) +
                            "。用户请求：" + request;
            var reply = (await new Brain().Ask(o, prompt)).Trim().TrimEnd('。');
            if (pageSeq != token || dialog != w)
                return;
            var lines = reply.Split(new[] { '，', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(x => x.Trim())
                            .ToArray();
            if (lines.Length < 1 || lines.Length > 8 || lines.Any(x => !Commands(false).Contains(x)))
            {
                MessageBox.Show(w, "未生成可执行的操作，请检查模型配置或查看可用操作。");
                return;
            }
            w.Close();
            Plan(string.Join("，", lines));
        }
        catch
        {
            if (pageSeq == token && dialog == w)
                MessageBox.Show(w, "无法生成任务，请检查模型配置。");
        }
        finally
        {
            busy = false;
            input.IsEnabled = true;
        }
    }
}
