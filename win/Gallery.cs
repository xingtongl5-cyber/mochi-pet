using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

partial class Cat
{
    public static int Duration(int index)
    {
        var c = FindClip(Slots[index]);
        return c == null ? 0 : c.Duration;
    }
    public void Preview(int index)
    {
        Stay(Slots[index]);
    }
}

partial class Pet
{
    static readonly string[] gestures = { "待机", "挥手", "思考", "收信", "欢呼", "吃点心", "打盹", "小跑" };
    static readonly string[] occasions = { "陪你工作时",           "见面或摸头时",
                                           "观察壁纸或等待回复时", "收到好友消息时",
                                           "抓到鼠标或完成游戏时", "喂食或收到小鱼时",
                                           "休息或看见夜景时",     "追逐鼠标时" };
    void Gallery()
    {
        var p = Panel("动作预览");
        var actor = new Cat { LayoutTransform = new ScaleTransform(1.35, 1.35),
                              HorizontalAlignment = HorizontalAlignment.Left,
                              VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid { Height = 246 };
        grid.Children.Add(actor);
        var note = new StackPanel { Margin = new Thickness(250, 0, 8, 0),
                                    VerticalAlignment = VerticalAlignment.Center };
        var count = Txt("", 12, Soft, true);
        var label = Txt("", 27, Ink, true);
        label.Margin = new Thickness(0, 5, 0, 5);
        var when = Txt("", 13, Ink);
        var duration = Txt("", 12, Soft);
        duration.Margin = new Thickness(0, 14, 0, 0);
        note.Children.Add(count);
        note.Children.Add(label);
        note.Children.Add(when);
        note.Children.Add(duration);
        grid.Children.Add(note);
        var card = Box(grid, Apricot, 20);
        p.Children.Add(card);
        var cells = new UniformGrid { Columns = 4, Margin = new Thickness(0, 10, 0, 6) };
        p.Children.Add(cells);
        var cycle = new DispatcherTimer();
        int selected = 0;
        var choices = new Button[8];
        Action<int> select = index =>
        {
            selected = index;
            actor.Preview(index);
            count.Text = "月亮邮局     /     0" + (index + 1);
            label.Text = gestures[index];
            when.Text = occasions[index];
            duration.Text = (Cat.Duration(index) / 1000.0).ToString("0.#") + " 秒   ·   循环播放";
            for (int j = 0; j < 8; j++)
            {
                choices[j].Background = Brush(j == index ? Teal : Mint);
                choices[j].Foreground = j == index ? Brushes.White : Brush(Ink);
            }
            if (cycle.IsEnabled)
                cycle.Interval = TimeSpan.FromMilliseconds(Cat.Duration(index));
        };
        var auto = Btn("依次播放",
                       () =>
                       {},
                       Teal);
        for (int i = 0; i < 8; i++)
        {
            int j = i;
            var tile = Btn(gestures[i],
                           () =>
                           {
                               cycle.Stop();
                               auto.Content = "依次播放";
                               select(j);
                           },
                           Mint, Ink);
            tile.IsEnabled = Cat.Duration(i) > 0;
            if (!tile.IsEnabled)
                tile.Opacity = .36;
            cells.Children.Add(tile);
            choices[i] = tile;
        }
        Func<int, int> next = last =>
        {
            for (int i = 1; i <= 8; i++)
            {
                int n = (last + i) % 8;
                if (Cat.Duration(n) > 0)
                    return n;
            }
            return 0;
        };
        select(next(-1));
        auto.Click += (s, e) =>
        {
            if (cycle.IsEnabled)
            {
                cycle.Stop();
                auto.Content = "依次播放";
                return;
            }
            select(next(-1));
            cycle.Interval = TimeSpan.FromMilliseconds(Cat.Duration(selected));
            cycle.Start();
            auto.Content = "单段循环";
        };
        cycle.Tick += (s, e) => select(next(selected));
        OnLeave(() =>
        {
            cycle.Stop();
            actor.Stop();
        });
        bool dark = Styles.dark;
        p.Children.Add(Row(auto,
                           Btn("切换底色",
                               () =>
                               {
                                   dark = !dark;
                                   card.Background = Brush(dark ? "#222227" : "#F6F6F8");
                                   count.Foreground = Brush(dark ? "#B6BDCC" : "#595963");
                                   label.Foreground = when.Foreground = Brush(dark ? "#FFFFFF" : "#202124");
                                   duration.Foreground = Brush(dark ? "#B6BDCC" : "#595963");
                               },
                               Mint, Ink),
                           Btn("返回小屋", Menu, Mint, Ink)));
    }
}
