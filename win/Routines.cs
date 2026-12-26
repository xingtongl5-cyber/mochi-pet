using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Speech.Synthesis;

class Alarm
{
    public long When;
    public string Message;
    public bool Focus;
}
class Win32Owner : System.Windows.Forms.IWin32Window
{
    public IntPtr Handle { get; private set; }
    public Win32Owner(Window window)
    {
        Handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
    }
}
partial class Pet
{
    static string Minutes(string spoken)
    {
        spoken = spoken.Replace("两", "二");
        const string digits = "零一二三四五六七八九";
        int value;
        if (int.TryParse(spoken, out value))
            return spoken;
        if (spoken.Length == 1 && digits.Contains(spoken))
            return digits.IndexOf(spoken).ToString();
        var parts = spoken.Split('十');
        if (parts.Length != 2 || parts[0].Length > 1 || parts[1].Length > 1)
            return "";
        int tens = parts[0] == "" ? 1 : digits.IndexOf(parts[0]);
        int ones = parts[1] == "" ? 0 : digits.IndexOf(parts[1]);
        return tens > 0 && ones >= 0 ? (tens * 10 + ones).ToString() : "";
    }
    static string NormalizeTask(string input)
    {
        string q =
            Regex.Replace(input.Trim().TrimEnd('。', '！'), "^(请|帮我|团子|先|再|把|然后|麻烦你|给我)+", "")
                .Trim();
        q = Regex.Replace(q, "^(启动|运行)", "打开");
        if (q.StartsWith("打开"))
            q = "打开" + q.Substring(2).Trim();
        var m = Regex.Match(q, @"^(提醒我?|开始专注|专注|休息)?\s*([0-9零一二两三四五六七八九十]{1,3})\s*" +
                                   @"分钟(后|以后)?\s*(提醒我?)?\s*(.*)$");
        if (!m.Success || (m.Groups[1].Value == "" && m.Groups[4].Value == ""))
            return q;
        string action = m.Groups[1].Value.Replace("开始", "");
        if (action != "专注" && action != "休息")
            action = "提醒";
        return action + Minutes(m.Groups[2].Value) + "分钟" + m.Groups[5].Value;
    }
    void Remind(int minutes, string message, bool focus = false)
    {
        if (o.Alarms.Count >= 24)
            throw new InvalidOperationException();
        o.Alarms.Add(new Alarm { When = DateTime.UtcNow.AddMinutes(minutes).Ticks,
                                 Message = string.IsNullOrWhiteSpace(message)
                                               ? (focus ? "专注结束，活动一下吧。" : "休息一下吧。")
                                               : message,
                                 Focus = focus });
        SaveQuiet();
        Say("记好啦，" + minutes + " 分钟后提醒你。");
    }
    bool Focusing
    {
        get {
            return o.Alarms.Any(x => x.Focus && x.When > DateTime.UtcNow.Ticks);
        }
    }
    void CheckTimers()
    {
        if (o.Alarms.Count == 0)
            return;
        long now = DateTime.UtcNow.Ticks;
        if (!o.Alarms.Any(x => x.When <= now))
            return;
        var expired = o.Alarms.Where(x => x.When <= now).ToList();
        o.Alarms.RemoveAll(x => x.When <= now);
        SaveQuiet();
        foreach (var x in expired)
        {
            var note = "时间到！" + x.Message;
            Say(note);
            cat.Play(2);
            if (!IsVisible)
                tray.ShowBalloonTip(5000, "团子提醒", note, System.Windows.Forms.ToolTipIcon.Info);
        }
        if (timerRefresh != null)
            timerRefresh();
    }
    Action timerRefresh;
    void Routines()
    {
        var p = Panel("快捷任务");
        var w = dialog;
        var launch = Group(p, "应用与文件夹");
        var alias = InputRow(launch, "指令名称", "最多 12 个汉字、字母或数字", "", 12, 192);
        Action<string> add = path =>
        {
            string n = alias.Text.Trim();
            if (!Regex.IsMatch(n, @"^[一-龥A-Za-z0-9]{1,12}$") || Commands().Contains("打开" + n) ||
                o.Shortcuts.Count >= 16 || n.Contains("然后") || n.Contains("接着"))
            {
                MessageBox.Show(w, "名称无效或重复，最多 16 个自定义项目。");
                return;
            }
            if (!LocalPath(path))
            {
                MessageBox.Show(w, "请选择本机固定磁盘上的应用或文件夹。");
                return;
            }
            o.Shortcuts.Add(n, path);
            SaveQuiet();
            Routines();
        };
        Setting(
            launch, "打开目标", "例如添加「画板」，再说「打开画板」",
            Row(Btn("选择应用",
                    () =>
                    {
                        var d = new Microsoft.Win32.OpenFileDialog { Filter = "本地应用|*.exe",
                                                                     CheckFileExists = true };
                        if (d.ShowDialog(w) == true &&
                            d.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            add(d.FileName);
                    },
                    Mint, Ink),
                Btn("选择文件夹",
                    () =>
                    {
                        using (var d = new System.Windows.Forms.FolderBrowserDialog {
                            ShowNewFolderButton = false
                        }) if (d.ShowDialog(new Win32Owner(w)) == System.Windows.Forms.DialogResult.OK)
                            add(d.SelectedPath);
                    },
                    Mint, Ink)));
        Footer(Btn("返回操作", Tools, Mint, Ink));
        foreach (var entry in o.Shortcuts.ToArray())
        {
            var row = Row(Btn("打开" + entry.Key, () => Plan("打开" + entry.Key), Mint, Ink),
                          Btn("移除",
                              () =>
                              {
                                  o.Shortcuts.Remove(entry.Key);
                                  SaveQuiet();
                                  Routines();
                              },
                              Apricot, Ink));
            row.ToolTip = entry.Value;
            Setting(launch, "已添加", null, row);
        }
        var reminders = Group(p, "计时提醒");
        var line = InputRow(reminders, "提醒内容", "退出后会在下次启动时补发", "10分钟后提醒我喝水", 80);
        var create =
            Btn("添加提醒",
                () =>
                {
                    if (!Regex.IsMatch(NormalizeTask(line.Text), @"^(专注|休息|提醒)[1-9][0-9]{0,2}分钟"))
                    {
                        MessageBox.Show(w, "例如“十分钟后提醒我喝水”，支持 1 到 999 分钟。");
                        return;
                    }
                    var cmd = NormalizeTask(line.Text);
                    if (Regex.IsMatch(cmd, "[,，;；]|然后|接着|再打开"))
                    {
                        MessageBox.Show(w, "此处一次只添加一条提醒。");
                        return;
                    }
                    Plan(cmd);
                });
        create.IsDefault = true;
        Setting(reminders, "添加到日程", "支持 1 到 999 分钟", create);
        var timers = new StackPanel();
        p.Children.Add(timers);
        timerRefresh = () =>
        {
            timers.Children.Clear();
            if (o.Alarms.Count == 0)
                return;
            var scheduled = Group(timers, "待办提醒");
            foreach (var alarm in o.Alarms.OrderBy(x => x.When))
            {
                var due = new DateTime(alarm.When, DateTimeKind.Utc).ToLocalTime();
                Setting(scheduled, alarm.Message, due.ToString("MM/dd HH:mm"),
                        Btn("取消",
                            () =>
                            {
                                o.Alarms.Remove(alarm);
                                SaveQuiet();
                                timerRefresh();
                            },
                            Apricot, Ink));
            }
        };
        OnLeave(() => timerRefresh = null);
        timerRefresh();
    }
    static bool LocalPath(string path)
    {
        return Regex.IsMatch(path, @"^[a-zA-Z]:[\\/]") &&
               new DriveInfo(System.IO.Path.GetPathRoot(path)).DriveType == DriveType.Fixed;
    }
    static void OpenLocal(string path)
    {
        if (!LocalPath(path))
            throw new IOException();
        if (Directory.Exists(path))
            Shell(path);
        else if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            Process.Start(new ProcessStartInfo(
                path) { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(path) });
        else
            throw new FileNotFoundException();
    }
    SpeechSynthesizer reader;
    void StopReading()
    {
        if (reader == null)
            return;
        reader.SpeakAsyncCancelAll();
        reader.Dispose();
        reader = null;
    }
    void ReadReply(string text)
    {
        if (!o.ReadAloud)
            return;
        try
        {
            StopReading();
            var speaker = reader = new SpeechSynthesizer();
            var voice = speaker.GetInstalledVoices().FirstOrDefault(
                v => v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == "zh");
            if (voice == null)
            {
                StopReading();
                Say("没有找到中文桌面语音包。");
                return;
            }
            speaker.SelectVoice(voice.VoiceInfo.Name);
            speaker.SpeakCompleted += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
                                                                                  {
                                                                                      if (reader == speaker)
                                                                                          StopReading();
                                                                                  }));
            speaker.SpeakAsync(text.Substring(0, Math.Min(280, text.Length)));
        }
        catch
        {
            StopReading();
            Say("朗读暂时不可用。");
        }
    }
}
