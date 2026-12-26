using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Animation;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;
using Microsoft.Win32;
partial class Pet
{
    const string Ink = "@Ink", Soft = "@Soft", Teal = "@Blue", Paper = "@Panel", Mint = "@Button",
                 Apricot = "@Button2";
    static class Styles
    {
        public static bool dark;
        public static bool? ForceTransparency { get; set; }
        public static ResourceDictionary styles;
        public static ControlTemplate template;
        public static bool TransparencyEnabled()
        {
            if (ForceTransparency.HasValue)
                return ForceTransparency.Value;
            if (SystemParameters.HighContrast)
                return false;
            try
            {
                return Convert.ToInt32(Registry.GetValue(
                           @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                           "EnableTransparency", 1)) != 0;
            }
            catch
            {
                return true;
            }
        }
        public static string val(string light, string night)
        {
            return dark ? night : light;
        }
        public static string ColorOf(string key)
        {
            switch (key)
            {
            case Ink:
                return val("#202124", "#F2F2F7");
            case Soft:
                return val("#63636C", "#B9BAC3");
            case Teal:
                return val("#007AFF", "#0A84FF");
            case Paper:
                return val("#C7F6F6F8", "#B81C1C1E");
            case "@Sidebar":
                return val("#94EBEBF0", "#8C141416");
            case "@Group":
                return val("#B8FFFFFF", "#0FFFFFFF");
            case "@Line":
                return val("#0F000000", "#14FFFFFF");
            case "@Gleam":
                return val("#E6FFFFFF", "#29FFFFFF");
            case "@Rail":
                return val("#32454553", "#576B6B74");
            case "@Edge":
                return val("#21000000", "#25FFFFFF");
            case "@Scroll":
                return val("#48000000", "#68FFFFFF");
            case "@Input":
                return val("#BFFFFFFF", "#19FFFFFF");
            case "@Popup":
                return val("#FCFCFD", "#343437");
            case "@Pill":
                return val("#FFFFFF", "#626267");
            case "@Focus":
                return val("#50007AFF", "#660A84FF");
            case "@Tint":
                return val("#24007AFF", "#3A0A84FF");
            case Mint:
            case Apricot:
            case "#F4F2EA":
            case "#F6EEE3":
            case "#F4EEE2":
                return val("#D9FFFFFF", "#21FFFFFF");
            case "#B74E44":
                return ColorOf(Teal);
            default:
                return key;
            }
        }
        public static void Configure(int setting)
        {
            bool night = setting == 2;
            if (setting == 0)
                try
                {
                    night =
                        Convert.ToInt32(Registry.GetValue(
                            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                            "AppsUseLightTheme", 1)) == 0;
                }
                catch
                {
                    night = false;
                }
            if (styles != null && dark == night)
                return;
            dark = night;
            string xaml;
            using (var stream = typeof(Pet).Assembly.GetManifestResourceStream("Sequoia.xaml")) using (
                var reader = new StreamReader(stream)) xaml = reader.ReadToEnd();
            foreach (string key in new[] { Ink, Soft, Teal, "@Edge", "@Rail", "@Input", "@Popup", "@Tint",
                                           "@Scroll", "@Focus" })
                xaml = xaml.Replace(key, ColorOf(key));
            styles = (ResourceDictionary)XamlReader.Parse(xaml);
            template = (ControlTemplate)styles["ButtonSkin"];
        }
    }
    static TextBlock Txt(string s, double size = 13, string color = Ink, bool bold = false)
    {
        return new TextBlock { Text = s,
                               FontSize = size > 14   ? 16
                                          : size > 12 ? 13
                                                      : size,
                               TextWrapping = TextWrapping.Wrap,
                               VerticalAlignment = VerticalAlignment.Center,
                               Foreground = Brush(color),
                               FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
    }
    static Border Box(UIElement child, string color, int r = 12, int pad = 0)
    {
        return new Border { Child = child, Background = Brush(color),
                            CornerRadius = new CornerRadius(Math.Min(12, r)), Padding = new Thickness(pad) };
    }
    // SVG path data in a 16 x 16 viewBox; WPF renders it directly at the display DPI.
    static FrameworkElement LineIcon(string glyph, string color)
    {
        string data;
        switch (glyph)
        {
        case "\uE80F":
            data = "M1.5 7 L8 1.7 14.5 7 M3 6 V14 H6.3 V9.6 H9.7 V14 H13 V6";
            break;
        case "\uE8F2":
            data = "M5 12 L2 14 L2.6 10.7 C-.4 5 3 1.8 8 1.8 C16.7 1.8 16.7 12.5 8 12.5 Z M5 6 H11 M5 8.8 H8";
            break;
        case "\uE715":
            data = "M3 3H13 Q14.5 3 14.5 4.5V11.5 Q14.5 13 13 13 H3 Q1.5 13 1.5 11.5 V4.5 Q1.5 3 3 3 Z M2 " +
                   "4 L8 8.5 14 4";
            break;
        case "\uE7F8":
            data = "M3 2H13Q14.5 2 14.5 3.5V10 Q14.5 11 13 11 H3 Q1.5 11 1.5 10 V3.5 Q1.5 2 3 2Z M8 11V14 " +
                   "M5 14H11";
            break;
        case "\uE713":
            data = "M1.5 4 H5 M9 4 H14.5 M1.5 12 H8 M12 12 H14.5 M5 4 A2 2 0 1 1 9 4 A2 2 0 1 1 5 4 M8 12 " +
                   "A2 2 0 1 1 12 12 A2 2 0 1 1 8 12";
            break;
        case "\uE7B3":
            data = "M1 8Q8 -2.5 15 8 Q8 18.5 1 8Z M6 8 A2 2 0 1 1 10 8 A2 2 0 1 1 6 8";
            break;
        case "\uE8FA":
            data = "M1 14 Q1 10 6 10 Q11 10 11 14 M3 5 A3 3 0 1 1 9 5 A3 3 0 1 1 3 5 M11 7 H15 M13 5V9";
            break;
        case "\uE91B":
            data = "M2 3H14V13H2Z M2 11L6 7L9 10L11 8L14 11 M10 5.5H10.2";
            break;
        case "\uE768":
            data = "M4 2L14 8L4 14Z";
            break;
        case "\uE735":
            data = "M8 1L10.2 5.4L15 6L11.5 9.5L12.4 14L8 11.8L3.6 14L4.5 9.5L1 6L5.8 5.4Z";
            break;
        case "\uE720":
            data = "M5.5 4 A2.5 2.5 0 0 1 10.5 4 V7 A2.5 2.5 0 0 1 5.5 7Z M3 7 A5 5 0 0 0 13 7 M8 12V15";
            break;
        case "fish":
            data = "M1.3 8 Q7 1 12 8 Q7 15 1.3 8 Z M11.5 8 L14.6 5 V11 Z M5 7.4V7.6";
            break;
        case "cursor":
            data = "M2 1.5L13 8L8 9.1L5.5 14.5Z";
            break;
        case "close":
            data = "M4 4L12 12 M12 4L4 12";
            break;
        case "power":
            data = "M8 1V7 M4 3.5 A6 6 0 1 0 12 3.5";
            break;
        case "moon":
            data = "M6 1.5 A6.5 6.5 0 1 0 14.5 10 A6.8 6.8 0 0 1 6 1.5Z";
            break;
        case "sun":
            data = "M5 8 A3 3 0 1 1 11 8 A3 3 0 1 1 5 8 M8 1V2 M8 14V15 M1 8H2 M14 8H15 M3 3L4 4 M12 12L13 " +
                   "13 M3 13L4 12 M13 3L12 4";
            break;
        case "wifi":
            data = "M1 5 Q8 -.5 15 5 M3.5 8 Q8 4 12.5 8 M6 11Q8 9 10 11 M8 14H8.1";
            break;
        case "spark":
            data = "M7 2Q7.8 8 13 8Q7.8 9 7 15Q6 9 1 8Q6 8 7 2Z M13 1V5 M11 3H15";
            break;
        case "update":
            data = "M2.5 8 A5.5 5.5 0 0 1 12.2 4.5 M12.5 2V5H9.5 M13.5 8 A5.5 5.5 0 0 1 3.8 11.5 M3.5 14V11H6.5";
            break;
        default:
            data = "M1.7 8 A6.3 6.3 0 1 1 14.3 8 A6.3 6.3 0 1 1 1.7 8 M8 4V8L11 9.5";
            break;
        }
        return new System.Windows.Shapes.Path { Width = 16,
                                                Height = 16,
                                                VerticalAlignment = VerticalAlignment.Center,
                                                Stroke = Brush(color),
                                                StrokeThickness = 1.5,
                                                StrokeLineJoin = PenLineJoin.Round,
                                                StrokeStartLineCap = PenLineCap.Round,
                                                StrokeEndLineCap = PenLineCap.Round,
                                                Data = Geometry.Parse(data),
                                                Stretch = Stretch.None,
                                                Margin = new Thickness(0, 0, 8, 0) };
    }
    static Button Btn(string title, Action a, string bg = Teal, string fg = "#FFFFFF", string glyph = null)
    {
        var plain = bg == "Transparent";
        var b = new Button { Cursor = Cursors.Hand,
                             Template = Styles.template,
                             Padding = new Thickness(12, 5, 12, 5),
                             Background = Brush(bg),
                             Foreground = Brush(fg),
                             FontWeight = FontWeights.Normal,
                             HorizontalContentAlignment = HorizontalAlignment.Center,
                             BorderBrush = Brush(plain || bg == Teal ? "Transparent" : "@Line"),
                             BorderThickness = new Thickness(1),
                             VerticalContentAlignment = VerticalAlignment.Center,
                             Margin = new Thickness(0, 4, 8, 4),
                             FocusVisualStyle = null };
        b.Content = glyph == null ? (object)title : Row(LineIcon(glyph, fg), Txt(title, 13, fg));
        b.Click += (s, e) => a();
        return b;
    }
    static DropShadowEffect Shadow(double radius, double depth, double alpha)
    {
        return new DropShadowEffect { BlurRadius = radius, ShadowDepth = depth, Opacity = alpha,
                                      Direction = 270, Color = Colors.Black };
    }
    static Border Group(StackPanel p, string name)
    {
        if (name != "")
        {
            var caption = Txt(name, 12, Soft, true);
            caption.Margin = new Thickness(4, p.Children.Count > 0 ? 16 : 0, 0, 6);
            p.Children.Add(caption);
        }
        var box = Box(new StackPanel(), "@Group");
        box.BorderBrush = Brush("@Line");
        box.BorderThickness = new Thickness(1);
        p.Children.Add(box);
        return box;
    }
    static void AddLine(Border group, UIElement line)
    {
        var stack = (StackPanel)group.Child;
        if (stack.Children.Count > 0)
            stack.Children.Add(
                new Border { Height = 1, Margin = new Thickness(16, 0, 16, 0), Background = Brush("@Line") });
        stack.Children.Add(line);
    }
    static void Setting(Border group, string title, string subtitle, FrameworkElement control)
    {
        var line = new DockPanel { MinHeight = 40, Margin = new Thickness(16, 0, 16, 0) };
        control.HorizontalAlignment = HorizontalAlignment.Right;
        control.VerticalAlignment = VerticalAlignment.Center;
        var controls = control as StackPanel;
        var last = controls != null && controls.Children.Count > 0
                       ? controls.Children[controls.Children.Count - 1] as Button
                       : control as Button;
        if (last != null)
            last.Margin = new Thickness(0, 4, 0, 4);
        DockPanel.SetDock(control, Dock.Right);
        line.Children.Add(control);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center,
                                    Margin = new Thickness(0, 4, 8, 4) };
        text.Children.Add(Txt(title));
        if (!string.IsNullOrEmpty(subtitle))
        {
            var sub = Txt(subtitle, 11, Soft);
            sub.Margin = new Thickness(0, 1, 0, 0);
            text.Children.Add(sub);
        }
        line.Children.Add(text);
        AddLine(group, line);
    }
    static TextBox Edit(string value, int length)
    {
        return new TextBox { Text = value, MaxLength = length,
                             VerticalContentAlignment = VerticalAlignment.Center, Foreground = Brush(Ink),
                             CaretBrush = Brush(Teal) };
    }
    static TextBox InputRow(Border group, string name, string sub, string value, int length = 512,
                            int width = 248)
    {
        var t = Edit(value, length);
        t.Width = width;
        Setting(group, name, sub, t);
        return t;
    }
    static Grid Segments(string[] labels, int index, Action<int> changed, int previous = -1)
    {
        var holder = new Grid { Height = 30 };
        holder.Children.Add(Box(null, "@Line", 8));
        var marker = Box(null, "@Pill", 6);
        marker.Effect = Shadow(3, 1, .19);
        marker.HorizontalAlignment = HorizontalAlignment.Left;
        marker.Margin = new Thickness(2);
        var shift = new TranslateTransform();
        marker.RenderTransform = shift;
        holder.Children.Add(marker);
        var strip = new UniformGrid { Columns = labels.Length, Margin = new Thickness(2) };
        holder.Children.Add(strip);
        var choices = new List<Button>();
        Action<int, bool> move = (slot, animate) =>
        {
            double unit = (holder.ActualWidth - 4) / labels.Length;
            if (unit <= 0)
                return;
            marker.Width = unit;
            double from = shift.X;
            shift.BeginAnimation(TranslateTransform.XProperty, null);
            shift.X = unit * slot;
            if (animate && SystemParameters.ClientAreaAnimation)
                shift.BeginAnimation(TranslateTransform.XProperty,
                                     new DoubleAnimation(from, unit * slot, TimeSpan.FromMilliseconds(180)) {
                                         DecelerationRatio = .9, FillBehavior = FillBehavior.Stop
                                     });
            for (int j = 0; j < choices.Count; j++)
                choices[j].FontWeight = j == slot ? FontWeights.SemiBold : FontWeights.Normal;
        };
        for (int i = 0; i < labels.Length; i++)
        {
            int slot = i;
            var choice = Btn(labels[i],
                             () =>
                             {
                                 index = slot;
                                 move(slot, true);
                                 changed(slot);
                             },
                             "Transparent", Ink);
            choice.Padding = new Thickness(2, 0, 2, 0);
            choice.Margin = new Thickness(0);
            choice.FontSize = 12;
            choices.Add(choice);
            strip.Children.Add(choice);
        }
        holder.SizeChanged += (s, e) =>
        {
            if (previous >= 0 && previous != index)
                move(previous, false);
            move(index, previous >= 0 && previous != index);
            previous = -1;
        };
        return holder;
    }
    StackPanel actionsFooter;
    void Footer(params Button[] buttons)
    {
        foreach (var item in buttons)
        {
            item.Margin = new Thickness(8, 0, 0, 0);
            item.MinWidth = 68;
            actionsFooter.Children.Add(item);
        }
        actionsFooter.Visibility = Visibility.Visible;
    }
    void PreferencesTabs(StackPanel p, int index)
    {
        var tabs = Segments(new[] { "模型", "陪伴与节能", "好友与局域网" }, index,
                            i =>
                            {
                                if (i == index)
                                    return;
                                fromTab = index;
                                if (i == 0)
                                    Settings();
                                else if (i == 1)
                                    Companion();
                                else
                                    Config(true);
                            },
                            fromTab);
        fromTab = -1;
        p.Children.Add(tabs);
    }
    void FooterReset(Button reset, Button save)
    {
        actionsFooter.Children.Remove(save);
        Footer(reset, save);
    }
    int fromTab = -1;
}
