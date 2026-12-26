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
    SpeechRecognitionEngine activeLocalMic;
    Action stopLocalMic;

    void ToggleLocalVoice(TextBox text, TextBlock status, Button toggleBtn, Func<bool> autoExec)
    {
        if (stopLocalMic != null)
        {
            stopLocalMic();
            status.Text = "已停止本地语音收音。";
            return;
        }
        try
        {
            var all = SpeechRecognitionEngine.InstalledRecognizers();
            var info = all.FirstOrDefault(i => i.Culture.TwoLetterISOLanguageName == "zh") ??
                       all.FirstOrDefault();
            if (info == null)
            {
                status.Text = "未检测到系统语音识别引擎，请点右侧「系统听写(Win+H)」或在 Windows 设置安装中文语音包。";
                return;
            }
            var mic = new SpeechRecognitionEngine(info);
            activeLocalMic = mic;
            StopReading();
            var cmdChoices = new Choices(
                Commands()
                    .Concat(new[] { "五分钟后提醒我喝水", "十分钟后提醒我休息", "专注二十五分钟",
                                    "打开微信", "打开浏览器", "丢球", "抛逗猫球", "开始打工",
                                    "猜拳", "开启鼠标穿透", "关闭鼠标穿透" })
                    .Distinct()
                    .ToArray());
            var cmdGrammar = new Grammar(new GrammarBuilder(cmdChoices) { Culture = info.Culture }) {
                Priority = 20
            };
            mic.LoadGrammar(cmdGrammar);
            try
            {
                mic.LoadGrammar(new DictationGrammar { Priority = 0 });
            }
            catch
            {
            }
            mic.InitialSilenceTimeout = TimeSpan.FromSeconds(10);
            mic.EndSilenceTimeout = TimeSpan.FromMilliseconds(1100);
            mic.BabbleTimeout = TimeSpan.FromSeconds(15);

            bool done = false;
            Action finish = () =>
            {
                if (done)
                    return;
                done = true;
                stopLocalMic = null;
                if (activeLocalMic == mic)
                    activeLocalMic = null;
                try { mic.RecognizeAsyncCancel(); } catch { }
                try { mic.Dispose(); } catch { }
                if (toggleBtn != null)
                    toggleBtn.Content = "本地语音";
            };
            stopLocalMic = finish;
            OnLeave(finish);
            string lastHyp = "";
            mic.AudioLevelUpdated += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (done)
                    return;
                int bars = Math.Min(8, e.AudioLevel / 10);
                status.Text = "收音中 [" + new string('|', bars).PadRight(8, '.') + "] " +
                              (lastHyp == "" ? "请直接说出指令或聊天内容…" : "听到：" + lastHyp);
            }));
            mic.SpeechHypothesized += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (done || e.Result == null)
                    return;
                lastHyp = e.Result.Text;
                status.Text = "听到：" + lastHyp;
            }));
            mic.RecognizeCompleted += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (done)
                    return;
                string spoken = (!e.Cancelled && e.Error == null && e.Result != null &&
                                 e.Result.Confidence >= 0.22)
                                    ? e.Result.Text.Trim()
                                    : "";
                finish();
                if (spoken != "")
                {
                    text.Text = spoken;
                    if (autoExec != null && autoExec() && Plan(spoken))
                    {
                        status.Text = "已识别并触发指令：" + spoken;
                        return;
                    }
                    status.Text = "识别成功：" + spoken + "（可直接点发送或 AI 控电脑）";
                }
                else if (e.Error != null)
                    status.Text = "本地语音出错：" + e.Error.Message;
                else if (!e.Cancelled)
                    status.Text = "没有听清，请靠近麦克风重试，或点击「系统听写(Win+H)」。";
            }));
            try
            {
                mic.SetInputToDefaultAudioDevice();
                mic.RecognizeAsync(RecognizeMode.Single);
                if (toggleBtn != null)
                    toggleBtn.Content = "停止收音";
                status.Text = "本地语音已开启（" + info.Culture.Name + "），请说出指令或对话…";
            }
            catch (Exception ex)
            {
                finish();
                status.Text = "麦克风无法打开：" + ex.Message + "（请检查默认输入设备与麦克风权限）";
            }
        }
        catch (Exception ex)
        {
            status.Text = "本地语音启动失败：" + ex.Message;
        }
    }

    Action SpeechButtons(StackPanel p, TextBox t)
    {
        var status = Txt("内置 Windows 本地语音（支持指令 + 自由口述），无需安装外部服务。", 12, Soft);
        status.Margin = new Thickness(0, 5, 0, 5);
        var autoCheck = Toggle(null, "识别到本地指令后直接弹出执行确认", true);
        var autoRow = Row(autoCheck, Txt("  识别到本地指令后直接弹出执行确认", 11, Soft));
        autoRow.Margin = new Thickness(0, 0, 0, 6);
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
        p.Children.Add(buttons);
        p.Children.Add(status);
        p.Children.Add(autoRow);

        Button localBtn = null;
        Action startLocal = () => ToggleLocalVoice(t, status, localBtn, () => autoCheck.IsChecked == true);
        localBtn = Btn("本地语音", startLocal, Teal, "#FFFFFF");
        buttons.Children.Add(localBtn);

        buttons.Children.Add(Btn("系统听写",
                                 async () =>
                                 {
                                     t.Focus();
                                     Keyboard.Focus(t);
                                     await Task.Delay(90);
                                     try
                                     {
                                         DesktopInput.Combo("win+h");
                                         status.Text = "已呼出 Windows 系统听写（Win+H），请直接对麦克风说话。";
                                     }
                                     catch (Exception ex)
                                     {
                                         status.Text = "呼出系统听写失败：" + ex.Message;
                                     }
                                 },
                                 Mint, Ink));
        WhisperVoice(buttons, t, status);
        buttons.Children.Add(Btn("麦克风设置", () => Shell("ms-settings:privacy-microphone"), Mint, Ink));
        return startLocal;
    }
    void Tools()
    {
        var p = Panel("电脑操作");
        var aiGroup = Group(p, "AI 自主操控 · 参考 Kalino 引擎");
        var taskBox = Edit("", 400);
        taskBox.MinHeight = 42;
        taskBox.MaxHeight = 76;
        taskBox.TextWrapping = TextWrapping.Wrap;
        taskBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        taskBox.ToolTip = "例：打开记事本并写一段今日待办，或切换到浏览器搜索天气";
        var taskWrap = new StackPanel { Margin = new Thickness(12, 8, 12, 8) };
        taskWrap.Children.Add(
            Txt("支持任意开始菜单应用、UI Automation 控件树、SendInput 模拟键鼠与敏感操作二次确认（按 Esc 随时急停）",
                11, Soft));
        taskBox.Margin = new Thickness(0, 6, 0, 8);
        taskWrap.Children.Add(taskBox);
        var probeText = Txt("", 11, Soft);
        probeText.Margin = new Thickness(0, 6, 0, 0);
        probeText.Visibility = Visibility.Collapsed;
        var runBtn = Btn("AI 执行任务", () => StartDesktopAgent(taskBox.Text), Teal, "#FFFFFF");
        var probeBtn = Btn("探测桌面控件",
                           async () =>
                           {
                               probeText.Visibility = Visibility.Visible;
                               probeText.Text = "正在读取后台窗口 UIA 控件树与开始菜单应用…";
                               string summary = await Task.Run(() =>
                               {
                                   bool secure = DesktopAccess.IsSecureDesktop();
                                   var wins = DesktopApps.ListWindows(false, 8);
                                   int appCount = DesktopApps.ListStartMenuApps().Count;
                                   if (wins.Count == 0)
                                       return "安全桌面：" + (secure ? "是" : "否") +
                                              "  ·  开始菜单已索引 " + appCount + " 个应用  ·  暂无其他可见窗口";
                                   var target = wins[0];
                                   bool admin = DesktopAccess.IsWindowElevated(target.Hwnd);
                                   var ctrls = DesktopControls.SnapshotWindowControls(target.Hwnd, 16, 450);
                                   string preview = ctrls.Count == 0
                                                        ? "暂未发现命名交互控件"
                                                        : string.Join(" / ", ctrls.Take(5).Select(
                                                              c => "[" + c.RefId + "] " +
                                                                   (string.IsNullOrEmpty(c.Label) ? c.Role : c.Label)));
                                   return "目标窗口：" + target.App + " | " + target.Title +
                                          "  (" + (admin ? "管理员受限" : "可正常操控") + ")\n" +
                                          "已索引开始菜单应用 " + appCount + " 个  ·  识别控件 " + ctrls.Count +
                                          " 个：" + preview;
                               });
                               probeText.Text = summary;
                           },
                           Mint, Ink);
        var aiRow = Row(runBtn, probeBtn);
        if (running || agentRunning)
            aiRow.Children.Add(Btn("停止操控", StopDesktopAgent, Apricot, Ink));
        taskWrap.Children.Add(aiRow);
        taskWrap.Children.Add(probeText);
        AddLine(aiGroup, taskWrap);
        var visToggle = Toggle(null, "发送当前桌面缩略图给视觉模型（关闭则纯 UIA 控件模式）", o.ControlVision);
        visToggle.Checked += (s, e) => { o.ControlVision = true; SaveQuiet(); };
        visToggle.Unchecked += (s, e) => { o.ControlVision = false; SaveQuiet(); };
        Setting(aiGroup, "视觉模式（附带截图）", "关闭后仅发送窗口与 UIA 控件名称，适配纯文本模型", visToggle);
        var stepToggle = Toggle(null, "AI 自主操控每一步执行前均弹窗确认", o.ControlConfirmEveryStep);
        stepToggle.Checked += (s, e) => { o.ControlConfirmEveryStep = true; SaveQuiet(); };
        stepToggle.Unchecked += (s, e) => { o.ControlConfirmEveryStep = false; SaveQuiet(); };
        Setting(aiGroup, "每步都弹窗确认", "默认仅在发送、删除、支付与危险命令前强制二次确认", stepToggle);

        Label(p, "本地零 Token 快捷操作");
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
        if (running || agentRunning)
            ButtonFor(p, "停止剩余操作", StopDesktopAgent);
        Label(p, "选择已打开的窗口 · 已过滤隐藏 UWP 窗口（DWMWA_CLOAKED）");
        var windows = new ComboBox { Padding = new Thickness(6) };
        p.Children.Add(windows);
        foreach (var win in DesktopApps.ListWindows(true, 40))
        {
            string label = string.IsNullOrEmpty(win.App) || win.Title.Contains(win.App)
                               ? win.Title
                               : win.App + "  ·  " + win.Title;
            if (win.Minimized)
                label += " [最小化]";
            windows.Items.Add(new ComboBoxItem { Content = label, Tag = win });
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
                        var win = (WinInfo)item.Tag;
                        dialog.Close();
                        if (!Allow(op + "  ·  " + item.Content + "？"))
                            return;
                        try
                        {
                            var h = win.Hwnd;
                            if (op == "切换到")
                                DesktopApps.BringToFront(h);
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
                        catch (Exception ex)
                        {
                            Say(string.IsNullOrEmpty(ex.Message) ? "窗口状态已变或权限不足，请重新选择。" : ex.Message);
                        }
                    },
                    Mint, Ink));
        Label(p, "聊天里支持「打开微信 / 切换到浏览器 / 按下ctrl+c / 输入文字」等连招，按 Esc 随时停止。");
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
            if (n.Length > 0 && n.Length <= 40)
            {
                var startApp = DesktopApps.MatchStartApp(n, DesktopApps.ListStartMenuApps());
                if (startApp != null)
                    return () => DesktopApps.ActivateApp(startApp.Name);
            }
        }
        if (key.StartsWith("切换到") && key.Length > 3)
        {
            string target = key.Substring(3).Trim();
            if (target != "" && DesktopApps.MatchWindow(target, DesktopApps.ListWindows(true, 60)) != null)
                return () => DesktopApps.ActivateApp(target);
        }
        if (key.StartsWith("按下") && key.Length > 2)
        {
            string combo = key.Substring(2).Trim();
            try
            {
                foreach (var part in combo.Split('+'))
                    DesktopInput.ParseVk(part);
                return () =>
                {
                    string act = DesktopSafety.ActOfCombo(combo);
                    if (act != "" && !Allow("检测到敏感快捷键「" + combo + "」（" +
                                            DesktopSafety.CategoryTitle(act) + "），确认发送？"))
                        return;
                    DesktopInput.Combo(combo);
                };
            }
            catch
            {
            }
        }
        if (key.StartsWith("输入") && key.Length > 2)
        {
            string content = key.Substring(2);
            return () =>
            {
                string danger = DesktopSafety.FindErasingCommand(content);
                if (danger != "" && !Allow("检测到潜在删除命令「" + danger + "」，确认输入到当前焦点窗口？"))
                    return;
                DesktopInput.TypeText(content);
            };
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
        if (key == "丢球" || key == "抛逗猫球" || key == "逗猫球")
            return ToggleToyBall;
        if (key == "开始打工" || key == "打工")
            return () => StartActivity("express");
        if (key == "猜拳")
            return RockPaperScissors;
        if (key == "开启鼠标穿透" || key == "鼠标穿透")
            return () => SetClickThrough(true);
        if (key == "关闭鼠标穿透")
            return () => SetClickThrough(false);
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
        FeedSnack("小鱼干", 0, 18, 8, 2,
                  (fish + 1) % 3 == 0 ? "吃饱啦！奖励你一段猫猫舞～" : "咔嚓！今天的小鱼 +1  ·  " + (fish + 1),
                  7);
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
            cat.FlipX = dx < 0;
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
        cat.FlipX = false;
        if (chasing)
        {
            Left = origin.X;
            Top = origin.Y;
        }
        chasing = false;
    }
}
