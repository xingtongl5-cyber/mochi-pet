using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Linq;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
partial class Pet
{
    // The composition surface lives underneath the per-pixel-alpha WPF window.
    // Sampling stays inside DWM. The application never captures desktop pixels.
    static class GlassHost
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Insets
        {
            public int l, r, t, b;
        }
        [DllImport("dwmapi.dll")]
        static extern int DwmIsCompositionEnabled(out bool enabled);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr w, int name, ref int value, int length);
        [DllImport("dwmapi.dll")]
        static extern int DwmExtendFrameIntoClientArea(IntPtr w, ref Insets m);
        [DllImport("gdi32.dll")]
        static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")]
        static extern int SetWindowRgn(IntPtr w, IntPtr r, bool paint);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
        public static bool DwmAvailable()
        {
            bool enabled;
            return DwmIsCompositionEnabled(out enabled) == 0 && enabled;
        }
        public struct Bounds
        {
            public int X, Y, Width, Height, Diameter;
        }
        public static Bounds ComputeBounds(Point origin, Point end, double actualWidth)
        {
            int x = (int)Math.Round(origin.X);
            int y = (int)Math.Round(origin.Y);
            int width = (int)Math.Round(end.X - origin.X);
            int height = (int)Math.Round(end.Y - origin.Y);
            int dia = (int)Math.Round(width * 32.0 / Math.Max(1.0, actualWidth));
            return new Bounds { X = x, Y = y, Width = width, Height = height, Diameter = dia };
        }
        static IDisposable Compose(IntPtr handle)
        {
            return Backdrop.Create(handle);
        }
        public static bool Attach(Window w, FrameworkElement panel, out Action<bool> setDark)
        {
            setDark = null;
            if (!Styles.TransparencyEnabled() || !DwmAvailable())
                return false;
            HwndSource host = null;
            IDisposable material = null;
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                var options =
                    new HwndSourceParameters("Mochi material") { WindowStyle = unchecked((int)0x80000000),
                                                                 ExtendedWindowStyle = 0x080000A8, Width = 1,
                                                                 Height = 1, UsesPerPixelOpacity = false };
                host = new HwndSource(options);
                host.CompositionTarget.BackgroundColor = Colors.Transparent;
                var handle = host.Handle;
                var margin = new Insets { l = -1, r = -1, t = -1, b = -1 };
                int acrylic = 3, dark = Styles.dark ? 1 : 0;
                DwmSetWindowAttribute(handle, 20, ref dark, 4);
                int enabled = 1;
                if (DwmSetWindowAttribute(handle, 17, ref enabled, 4) == 0)
                {
                    try
                    {
                        material = Compose(handle);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                    }
                }
                if (material == null && (DwmExtendFrameIntoClientArea(handle, ref margin) != 0 ||
                                         DwmSetWindowAttribute(handle, 38, ref acrylic, 4) != 0))
                {
                    host.Dispose();
                    return false;
                }
                System.Diagnostics.Debug.WriteLine(material == null ? "DWM fallback" : "Composition 28/1.8");
                // Make the panel the owned window. Windows then guarantees that
                // the backdrop cannot cover its controls on activation or page changes.
                var helper = new WindowInteropHelper(w);
                helper.Owner = handle;
                w.Closing += (s, e) => helper.Owner = IntPtr.Zero;
                int lastWidth = 0, lastHeight = 0;
                bool disposed = false;
                setDark = isDark =>
                {
                    if (disposed || host.IsDisposed)
                        return;
                    int val = isDark ? 1 : 0;
                    DwmSetWindowAttribute(handle, 20, ref val, 4);
                };
                Action align = () =>
                {
                    if (disposed || !w.IsVisible || !panel.IsLoaded || host.IsDisposed)
                        return;
                    Point origin = panel.PointToScreen(new Point());
                    Point end = panel.PointToScreen(new Point(panel.ActualWidth, panel.ActualHeight));
                    var b = ComputeBounds(origin, end, panel.ActualWidth);
                    if (b.Width < 1 || b.Height < 1)
                        return;
                    if (lastWidth != b.Width || lastHeight != b.Height)
                    {
                        var region = CreateRoundRectRgn(0, 0, b.Width + 1, b.Height + 1, b.Diameter, b.Diameter);
                        if (SetWindowRgn(handle, region, true) == 0)
                            DeleteObject(region);
                        lastWidth = b.Width;
                        lastHeight = b.Height;
                    }
                    SetWindowPos(handle, h, b.X, b.Y, b.Width, b.Height, 0x0050);
                };
                w.Closed += (s, e) =>
                {
                    if (disposed)
                        return;
                    disposed = true;
                    if (material != null)
                        material.Dispose();
                    host.Dispose();
                };
                w.LocationChanged += (s, e) => align();
                w.Activated += (s, e) => align();
                w.DpiChanged += (s, e) => w.Dispatcher.BeginInvoke(align);
                panel.SizeChanged += (s, e) => align();
                align();
                return true;
            }
            catch
            {
                if (material != null)
                    material.Dispose();
                if (host != null)
                    host.Dispose();
                return false;
            }
        }
    }
    Action leavePage;
    int pageSeq;
    Action<bool> updateGlassTheme;
    bool glassAttached;
    Grid panelHost;
    void OnLeave(Action action)
    {
        leavePage += action;
    }
    void LeaveCurrentPage()
    {
        var leave = leavePage;
        leavePage = null;
        if (leave != null)
            leave();
        openKey = null;
        redrawMail = null;
        badge = null;
        pageSeq++;
    }
    StackPanel Panel(string title)
    {
        LeaveCurrentPage();
        Styles.Configure(o.Theme);
        bool wantGlass = Styles.TransparencyEnabled() && GlassHost.DwmAvailable();
        var old = dialog;
        double x = 0, y = 0;
        bool hasPos = false;
        if (old != null && (!old.IsVisible || (old.IsLoaded && glassAttached != wantGlass)))
        {
            x = old.Left;
            y = old.Top;
            hasPos = true;
            old.Close();
            old = null;
        }
        Window w;
        Grid host;
        bool created = old == null;
        if (created)
        {
            glassAttached = false;
            updateGlassTheme = null;
            w = dialog = new Window { Title = "团子  ·  " + title,
                                      Width = 752,
                                      Height = 532,
                                      MaxWidth = SystemParameters.WorkArea.Width,
                                      MaxHeight = SystemParameters.WorkArea.Height,
                                      Topmost = true,
                                      WindowStartupLocation = hasPos ? WindowStartupLocation.Manual
                                                                     : WindowStartupLocation.CenterScreen,
                                      Background = Brushes.Transparent,
                                      WindowStyle = WindowStyle.None,
                                      AllowsTransparency = true,
                                      ResizeMode = ResizeMode.NoResize,
                                      FontFamily = new FontFamily("Microsoft YaHei UI"),
                                      FontSize = 13,
                                      Foreground = Brush(Ink),
                                      UseLayoutRounding = true };
            w.Resources.MergedDictionaries.Add(Styles.styles);
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            if (hasPos)
            {
                w.Left = x;
                w.Top = y;
            }
            host = panelHost = new Grid { Margin = new Thickness(16) };
            w.Content = host;
            w.Closed += (s, e) =>
            {
                if (dialog == w)
                {
                    LeaveCurrentPage();
                    dialog = null;
                    panelHost = null;
                    updateGlassTheme = null;
                    glassAttached = false;
                }
            };
            w.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && !HasOpenDropDown(w))
                    w.Close();
            };
        }
        else
        {
            w = old;
            host = panelHost;
            w.Title = "团子  ·  " + title;
            w.Foreground = Brush(Ink);
            w.Resources.MergedDictionaries.Clear();
            w.Resources.MergedDictionaries.Add(Styles.styles);
            if (updateGlassTheme != null)
                updateGlassTheme(Styles.dark);
            host.Children.Clear();
        }
        var shade = Box(null, "#41000000");
        shade.CornerRadius = new CornerRadius(16);
        shade.Margin = new Thickness(2);
        shade.Effect = Shadow(16, 4, .85);
        shade.Background = Brush(glassAttached ? "#1C000000" : Styles.val("#FFC9D1DC", "#FF28292F"));
        host.Children.Add(shade);
        var backdrop = Box(null, glassAttached ? "Transparent" : Styles.val("#FFF3F5F8", "#FF242428"));
        backdrop.CornerRadius = new CornerRadius(16);
        host.Children.Add(backdrop);
        var layout = new DockPanel();
        var outer = Box(layout, Paper);
        outer.CornerRadius = new CornerRadius(16);
        outer.BorderThickness = new Thickness(1);
        outer.BorderBrush = Brush(Styles.val("#64000000", "#48FFFFFF"));
        host.Children.Add(outer);
        var gleam = Box(null, "Transparent");
        gleam.IsHitTestVisible = false;
        gleam.CornerRadius = new CornerRadius(15);
        gleam.Margin = new Thickness(1);
        gleam.BorderThickness = new Thickness(0, 1, 0, 0);
        gleam.BorderBrush = Brush("@Gleam");
        host.Children.Add(gleam);
        if (created)
        {
            w.Loaded += (s, e) =>
            {
                Action<bool> setDark;
                if (GlassHost.Attach(w, host, out setDark))
                {
                    glassAttached = true;
                    updateGlassTheme = setDark;
                    if (host.Children.Count >= 2)
                    {
                        ((Border)host.Children[0]).Background = Brush("#1C000000");
                        ((Border)host.Children[1]).Background = Brush("Transparent");
                    }
                }
            };
        }
        var side = new DockPanel { Margin = new Thickness(12, 16, 12, 16) };
        var rail = Box(side, "@Sidebar");
        rail.Width = 190;
        rail.BorderBrush = Brush("@Line");
        rail.BorderThickness = new Thickness(0, 0, 1, 0);
        rail.CornerRadius = new CornerRadius(15, 0, 0, 15);
        DockPanel.SetDock(rail, Dock.Left);
        layout.Children.Add(rail);
        var avatar = Box(Art(0, 40), "@Group");
        avatar.CornerRadius = new CornerRadius(20);
        avatar.Margin = new Thickness(0, 0, 10, 0);
        avatar.Width = avatar.Height = 40;
        var profile = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        profile.Children.Add(Txt("团子", 16, Ink, true));
        profile.Children.Add(
            Txt((IsVisible ? "陪伴中" : "已隐藏") + "   ·   Lv. " + (1 + o.Love / 10), 11, Soft));
        var brand = Row(avatar, profile);
        brand.Margin = new Thickness(6, 3, 0, 12);
        brand.MouseLeftButtonDown += (s, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                w.DragMove();
        };
        DockPanel.SetDock(brand, Dock.Top);
        side.Children.Add(brand);
        var foot = new StackPanel();
        foot.Children.Add(
            new Border { Height = 1, Background = Brush("@Line"), Margin = new Thickness(4, 6, 4, 6) });
        foot.Children.Add(Btn("检查更新  v" + Updater.AppVersion, CheckForUpdates, "Transparent", Ink,
                              "update"));
        foot.Children.Add(Btn(IsVisible ? "隐藏桌宠" : "显示桌宠",
                              () =>
                              {
                                  if (IsVisible)
                                      Hide();
                                  else
                                      Show();
                                  w.Close();
                              },
                              "Transparent", Ink, "\uE7B3"));
        foot.Children.Add(Btn("退出应用", Close, "Transparent", Soft, "power"));
        foreach (Button b in foot.Children.OfType<Button>())
        {
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(0);
            b.Height = 32;
            b.Padding = new Thickness(10, 0, 0, 0);
        }
        DockPanel.SetDock(foot, Dock.Bottom);
        side.Children.Add(foot);
        var nav = new StackPanel();
        side.Children.Add(nav);
        string[] names = { "我的桌宠", "聊天", "好友信箱", "电脑操作", "偏好设置", "陪伴偏好", "快捷任务" };
        string[] icons = { "\uE80F", "\uE8F2", "\uE715", "\uE7F8", "\uE713", "moon", "\uE823" };
        Action[] targets = { Menu, Chat, Inbox, Tools, Settings, Companion, Routines };
        int activeIndex = Array.IndexOf(names, title);
        if (activeIndex < 0)
            activeIndex = title == "接星星" || title == "动作预览" ? 0 : 2;
        for (int i = 0; i < names.Length; i++)
        {
            if (i == 0 || i == 4)
            {
                var cap = Txt(i == 0 ? "桌宠" : "设置", 11, Soft, true);
                cap.Margin = new Thickness(10, i == 0 ? 0 : 16, 0, 5);
                nav.Children.Add(cap);
            }
            bool active = i == activeIndex;
            var item = Btn(names[i], targets[i], active ? "@Tint" : "Transparent",
                           active && !Styles.dark ? Teal : Ink, icons[i]);
            if (i == 2)
            {
                badgeLabel = Txt("", 11, "#FFFFFF", true);
                badge = Box(badgeLabel, Teal, 9, 2);
                badgeLabel.HorizontalAlignment = HorizontalAlignment.Center;
                badge.MinWidth = 18;
                badge.Margin = new Thickness(8, 0, 0, 0);
                ((StackPanel)item.Content).Children.Add(badge);
                UpdateBadge();
            }
            item.BorderBrush = Brush("Transparent");
            item.HorizontalContentAlignment = HorizontalAlignment.Left;
            item.Height = 32;
            item.Margin = new Thickness(0, 1, 0, 1);
            item.Padding = new Thickness(10, 0, 0, 0);
            nav.Children.Add(item);
        }
        var body = new DockPanel { Margin = new Thickness(24, 0, 16, 16) };
        layout.Children.Add(body);
        var header = new DockPanel { Height = 56, Margin = new Thickness(0, 0, 6, 0),
                                     Background = Brushes.Transparent };
        var close = Btn("", w.Close, "@Line", Soft);
        var cross = LineIcon("close", Ink);
        cross.Margin = new Thickness(0);
        close.Content = cross;
        close.ToolTip = "关闭";
        close.Width = close.Height = 24;
        close.Margin = new Thickness(0);
        close.Padding = new Thickness(0);
        close.BorderThickness = new Thickness(0);
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        var heading = Txt(title, 16, Ink, true);
        heading.TextWrapping = TextWrapping.NoWrap;
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        header.Children.Add(heading);
        header.MouseLeftButtonDown += (s, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                w.DragMove();
        };
        DockPanel.SetDock(header, Dock.Top);
        body.Children.Add(header);
        actionsFooter =
            new StackPanel { Orientation = Orientation.Horizontal,
                             HorizontalAlignment = HorizontalAlignment.Right,
                             Margin = new Thickness(0, 12, 8, 0), Visibility = Visibility.Collapsed };
        DockPanel.SetDock(actionsFooter, Dock.Bottom);
        body.Children.Add(actionsFooter);
        var p = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        var scroller = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                          HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        body.Children.Add(scroller);
        if (created)
            w.Show();
        return p;
    }
    static bool HasOpenDropDown(DependencyObject root)
    {
        var combo = root as ComboBox;
        if (combo != null && combo.IsDropDownOpen)
            return true;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (HasOpenDropDown(VisualTreeHelper.GetChild(root, i)))
                return true;
        return false;
    }
}
