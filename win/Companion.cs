using System;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Runtime.InteropServices;

partial class Pet
{
    [StructLayout(LayoutKind.Sequential)]
    struct LastInput
    {
        public uint Size, Time;
    }
    [DllImport("user32.dll")]
    static extern bool GetLastInputInfo(ref LastInput info);
    static uint IdleSeconds()
    {
        var info = new LastInput { Size = 8 };
        return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) / 1000 : 0;
    }
    static bool QuietHour(int hour, int start, int end)
    {
        return start == end ? false : start < end ? hour >= start && hour < end : hour >= start || hour < end;
    }
    bool Quiet
    {
        get {
            return Focusing || QuietHour(DateTime.Now.Hour, o.QuietFrom, o.QuietTo);
        }
    }
    bool away, scanning;
    string wallpaperStamp = "", sceneText = "";
    int nextCheck = 0, lastWelcome = -900;
    static string Greeting(int hour)
    {
        if (hour < 6)
            return "夜班邮差在这里。忙完就一起休息吧。";
        if (hour < 11)
            return "早上好！今天的第一封信，寄给你。";
        if (hour < 14)
            return "午间投递时间，别忘了照顾自己的胃。";
        if (hour < 18)
            return "下午好，我刚给云朵盖了个邮戳。";
        return "晚上好！月亮邮局开门啦。";
    }
    void ScheduleTalk()
    {
        next = ticks + (o.TalkMinutes == 0 ? rnd.Next(240, 601) : o.TalkMinutes * 60);
    }
    async void CheckScene()
    {
        if (scanning)
            return;
        scanning = true;
        try
        {
            string stamp = await Task.Run(() => Scene.Stamp());
            if (stamp == wallpaperStamp || !o.AutoScene)
                return;
            string text = await Task.Run(() => Scene.Read(false));
            if (!o.AutoScene)
                return;
            wallpaperStamp = stamp;
            sceneText = text;
            if (!Quiet && o.Talk && !busy && IsVisible && ttl == 0 && !away)
            {
                Say(text);
                ReactToScene(text);
                ScheduleTalk();
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (Exception)
        {
            nextCheck = ticks + 300;
        }
        finally
        {
            scanning = false;
        }
    }
    void ReactToScene(string text)
    {
        cat.Play(text.Contains("暗") || text.Contains("夜")     ? 5
                 : text.Contains("暖") || text.Contains("栗子") ? 7
                 : text.Contains("蓝") || text.Contains("海")   ? 8
                                                                : 2);
    }
    bool CanChat()
    {
        bool idle = IdleSeconds() >= 300;
        bool returned = away && !idle;
        away = idle;
        if (!IsVisible)
            return false;
        if (o.AutoScene && ticks >= nextCheck)
        {
            nextCheck = ticks + 60;
            CheckScene();
        }
        if (away || !o.Talk || Quiet || busy || running || agentRunning || chasing || ttl != 0 || dialog != null)
            return false;
        if (returned && ticks - lastWelcome > 900)
        {
            lastWelcome = ticks;
            cat.Play(1);
            Say(Unread > 0 ? "欢迎回来！有 " + Unread + " 条未读消息。" : "回来啦！我把座位给你看好啦。");
            ScheduleTalk();
            return false;
        }
        return ticks >= next;
    }
    CheckBox Toggle(StackPanel p, string label, bool state)
    {
        var c =
            new CheckBox { Content = label, ToolTip = label, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(c, label);
        c.IsChecked = state;
        RoutedEventHandler animate = (s, e) =>
        {
            if (!c.IsLoaded || !SystemParameters.ClientAreaAnimation)
                return;
            var knob = c.Template.FindName("dot", c) as FrameworkElement;
            if (knob == null)
                return;
            var move = new TranslateTransform();
            knob.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.XProperty,
                                new System.Windows.Media.Animation.DoubleAnimation(
                                    c.IsChecked == true ? -16 : 16, 0,
                                    TimeSpan.FromMilliseconds(140)) { DecelerationRatio = 1 });
        };
        c.Checked += animate;
        c.Unchecked += animate;
        if (p != null)
            p.Children.Add(c);
        return c;
    }
    void Companion()
    {
        var p = Panel("陪伴偏好");
        PreferencesTabs(p, 1);
        var attention = Group(p, "主动互动");
        var note = Txt(sceneText == "" ? "离开 5 分钟或专注时暂停" : sceneText, 11, Soft);
        var talk = Toggle(null, "主动碎碎念，离开 5 分钟后暂停", o.Talk);
        Setting(attention, "主动碎碎念", note.Text, talk);
        var minutes = new[] { 0, 5, 15, 30, 60 };
        var freq = new ComboBox { ItemsSource = new[] { "随机 4–10 分钟", "每 5 分钟", "每 15 分钟",
                                                        "每 30 分钟", "每 60 分钟" },
                                  SelectedIndex = Math.Max(0, Array.IndexOf(minutes, o.TalkMinutes)),
                                  Width = 156, Padding = new Thickness(5) };
        Setting(attention, "说话间隔", null, freq);
        Func<int, ComboBox> hour = n =>
            new ComboBox { ItemsSource = Enumerable.Range(0, 24).Select(i => i.ToString("00") + ":00"),
                           SelectedIndex = n, Width = 78, Padding = new Thickness(4) };
        var from = hour(o.QuietFrom);
        var to = hour(o.QuietTo);
        var row = Row(from, Txt("   到   ", 12, Soft), to);
        Setting(attention, "安静时段", "起止时间相同即关闭", row);
        var more = Group(p, "感知、物理与性能");
        var auto = Toggle(null, "壁纸变化时在本机分析色调，不上传图片", o.AutoScene);
        var speech = Toggle(null, "用系统中文语音朗读 AI 回复", o.ReadAloud);
        var eco = Toggle(null, "节能待机，互动时恢复正常帧率", o.Eco);
        var simple = Toggle(null, "纯陪伴模式（关闭心情与饱腹衰减）", o.SimpleMode);
        var gravity = Toggle(null, "拖到高处松手后轻柔落回任务栏", o.Gravity);
        var patrol = Toggle(null, "空闲时偶尔在任务栏左右散步", o.Patrol);
        var winSnap = Toggle(null, "拖到其他窗口标题栏上方时自动坐上去", o.WindowSnap);
        var music = Toggle(null, "检测到系统播放音乐时跟着节奏律动跳舞", o.MusicDance);
        var workBuddy = Toggle(null, "持续活跃输入时偶尔弹出暖心打气（不读取按键）", o.WorkBuddy);
        var sceneControl = Row(auto);
        Setting(more, "感知壁纸变化", "仅在本机分析色调，不上传图片", sceneControl);
        Setting(more, "朗读 AI 回复", "使用系统中文语音", speech);
        Setting(more, "节能待机", "互动时恢复正常帧率", eco);
        Setting(more, "纯陪伴模式", "关闭心情与饱腹衰减，无打卡负担", simple);
        Setting(more, "重力回落", "拖高松手后自动落回任务栏", gravity);
        Setting(more, "自主散步", "非节能空闲时沿任务栏走动", patrol);
        Setting(more, "吸附窗口顶边", "拖到浏览器或应用顶边可稳稳坐上去", winSnap);
        Setting(more, "听歌自动律动", "仅读取系统播放电平，不录音", music);
        Setting(more, "工作陪伴打气", "仅检测活跃节奏，不监听按键内容", workBuddy);
        var save = Btn("保存偏好", () =>
                                   {
                                       o.Talk = talk.IsChecked == true;
                                       o.TalkMinutes = minutes[freq.SelectedIndex];
                                       o.QuietFrom = from.SelectedIndex;
                                       o.QuietTo = to.SelectedIndex;
                                       o.ReadAloud = speech.IsChecked == true;
                                       if (!o.ReadAloud)
                                           StopReading();
                                       o.Eco = eco.IsChecked == true;
                                       cat.Eco = o.Eco;
                                       o.SimpleMode = simple.IsChecked == true;
                                       o.Gravity = gravity.IsChecked == true;
                                       o.Patrol = patrol.IsChecked == true;
                                       if (!o.Patrol)
                                           StopPatrol();
                                       o.WindowSnap = winSnap.IsChecked == true;
                                       if (!o.WindowSnap)
                                           dockedHwnd = IntPtr.Zero;
                                       o.MusicDance = music.IsChecked == true;
                                       o.WorkBuddy = workBuddy.IsChecked == true;
                                       o.AutoScene = auto.IsChecked == true;
                                       if (!o.AutoScene)
                                       {
                                           sceneText = "";
                                           wallpaperStamp = "";
                                       }
                                       nextCheck = ticks + 1;
                                       ScheduleTalk();
                                       SaveQuiet();
                                       dialog.Close();
                                       Say("陪伴偏好已更新。");
                                   });
        var inspect = Btn("看当前壁纸",
                          () =>
                          {
                              dialog.Close();
                              Wallpaper(false);
                          },
                          Mint, Ink);
        sceneControl.Children.Insert(0, inspect);
        Footer(Btn("返回设置", Settings, Mint, Ink), save);
    }
}
