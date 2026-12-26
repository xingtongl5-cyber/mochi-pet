using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

// Native Windows desktop control engine ported from anycua/kalino (Apache-2.0):
// - DesktopAccess: UAC secure desktop & UIPI elevation pre-checks
// - DesktopScreen: DPI-aware logical coordinate mapping & cursor-composited snapshots
// - DesktopApps: DWMWA_CLOAKED window enumeration, shell:AppsFolder discovery, AttachThreadInput focus
// - DesktopControls: off-UI-thread UI Automation reader with strict timeout budget
// - DesktopInput: SendInput mouse/wheel/keyboard + KEYEVENTF_UNICODE CJK + EM_REPLACESEL
// - DesktopSafety: 3-tier sensitive action gate (send/delete/pay), dangerous shell command guard, keypad exemption

sealed class WinInfo
{
    public IntPtr Hwnd;
    public uint Pid;
    public string Exe = "";
    public string App = "";
    public string Title = "";
    public int Left, Top, Width, Height;
    public bool Minimized;
}

sealed class AppEntry
{
    public string Name = "";
    public string LaunchTarget = "";
    public string Alias = "";
}

sealed class ControlInfo
{
    public string RefId = "";
    public string Role = "";
    public string Label = "";
    public string Value = "";
    public double X, Y, W, H;
    public bool Enabled;
    public bool HasFrame { get { return W > 0 && H > 0; } }
    public double CenterX { get { return X + W * 0.5; } }
    public double CenterY { get { return Y + H * 0.5; } }
}

sealed class SafetyVerdict
{
    public bool NeedsConfirm;
    public string Category = "";
    public string CategoryLabel = "";
    public string Reason = "";
    public static readonly SafetyVerdict Safe = new SafetyVerdict { NeedsConfirm = false };
}

static class DesktopAccess
{
    const uint DESKTOP_READOBJECTS = 0x0001;
    const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    const uint TOKEN_QUERY = 0x0008;
    const int TokenIntegrityLevel = 25;
    const int ERROR_ACCESS_DENIED = 5;

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool CloseDesktop(IntPtr hDesktop);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(POINT pt);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool GetTokenInformation(IntPtr tokenHandle, int infoClass, IntPtr info,
                                           uint length, out uint returnLength);
    [DllImport("advapi32.dll")]
    static extern IntPtr GetSidSubAuthorityCount(IntPtr pSid);
    [DllImport("advapi32.dll")]
    static extern IntPtr GetSidSubAuthority(IntPtr pSid, uint nSubAuthority);

    static readonly Lazy<uint> ownIntegrity = new Lazy<uint>(() =>
    {
        uint lvl;
        return TryGetProcessIntegrity(GetCurrentProcess(), out lvl) ? lvl : uint.MaxValue;
    });

    public static bool IsSecureDesktop()
    {
        IntPtr desk = OpenInputDesktop(0, false, DESKTOP_READOBJECTS);
        if (desk != IntPtr.Zero)
        {
            CloseDesktop(desk);
            return false;
        }
        return Marshal.GetLastWin32Error() == ERROR_ACCESS_DENIED;
    }

    static bool TryGetProcessIntegrity(IntPtr processHandle, out uint rid)
    {
        rid = 0;
        IntPtr token = IntPtr.Zero;
        if (!OpenProcessToken(processHandle, TOKEN_QUERY, out token))
            return false;
        IntPtr buf = Marshal.AllocHGlobal(256);
        try
        {
            uint retLen;
            if (!GetTokenInformation(token, TokenIntegrityLevel, buf, 256, out retLen))
                return false;
            IntPtr sid = Marshal.ReadIntPtr(buf);
            if (sid == IntPtr.Zero)
                return false;
            IntPtr countPtr = GetSidSubAuthorityCount(sid);
            if (countPtr == IntPtr.Zero)
                return false;
            byte count = Marshal.ReadByte(countPtr);
            if (count == 0)
                return false;
            IntPtr subPtr = GetSidSubAuthority(sid, (uint)(count - 1));
            if (subPtr == IntPtr.Zero)
                return false;
            rid = unchecked((uint)Marshal.ReadInt32(subPtr));
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
            CloseHandle(token);
        }
    }

    public static bool IsWindowElevated(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        uint own = ownIntegrity.Value;
        if (own == uint.MaxValue)
            return false;
        uint pid;
        GetWindowThreadProcessId(hwnd, out pid);
        if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id)
            return false;
        IntPtr proc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc == IntPtr.Zero)
            return Marshal.GetLastWin32Error() == ERROR_ACCESS_DENIED;
        try
        {
            uint theirs;
            return TryGetProcessIntegrity(proc, out theirs) && theirs > own;
        }
        finally
        {
            CloseHandle(proc);
        }
    }

    public static string Check(int? physX = null, int? physY = null)
    {
        if (IsSecureDesktop())
            return "当前正处于 Windows 安全桌面（UAC 授权提示或锁屏），无法读取或操作，请手动处理。";
        IntPtr fg = GetForegroundWindow();
        if (IsWindowElevated(fg))
            return "当前前台窗口由管理员权限运行，普通权限无法向其发送点击或按键，请手动操作或切换窗口。";
        if (physX.HasValue && physY.HasValue)
        {
            IntPtr at = WindowFromPoint(new POINT { X = physX.Value, Y = physY.Value });
            if (IsWindowElevated(at))
                return "目标位置属于管理员权限窗口，系统已拦截输入，请手动完成这一步。";
        }
        return null;
    }
}

static class DesktopScreen
{
    const int SM_CXSCREEN = 0;
    const int SM_CYSCREEN = 1;
    const uint MONITOR_DEFAULTTOPRIMARY = 1;
    const int MDT_EFFECTIVE_DPI = 0;
    const int CURSOR_SHOWING = 1;
    const uint DI_NORMAL = 3;

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT ptScreenPos; }
    [StructLayout(LayoutKind.Sequential)]
    struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("shcore.dll")]
    static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")]
    static extern bool GetCursorInfo(ref CURSORINFO pci);
    [DllImport("user32.dll")]
    static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);
    [DllImport("user32.dll")]
    static extern bool DrawIconEx(IntPtr hdc, int xLeft, int yTop, IntPtr hIcon, int cxWidth, int cyHeight,
                                  uint istepIfAniCur, IntPtr hbrFlickerFreeDraw, uint diFlags);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr hObject);

    public static void Pixels(out int width, out int height)
    {
        width = Math.Max(1, GetSystemMetrics(SM_CXSCREEN));
        height = Math.Max(1, GetSystemMetrics(SM_CYSCREEN));
    }

    public static double Scale()
    {
        try
        {
            IntPtr mon = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
            uint dx, dy;
            if (GetDpiForMonitor(mon, MDT_EFFECTIVE_DPI, out dx, out dy) == 0 && dx > 0)
                return dx / 96.0;
        }
        catch
        {
        }
        return 1.0;
    }

    public static void LogicalSize(out int logicalW, out int logicalH)
    {
        int pw, ph;
        Pixels(out pw, out ph);
        double s = Scale();
        logicalW = Math.Max(1, (int)Math.Round(pw / s));
        logicalH = Math.Max(1, (int)Math.Round(ph / s));
    }

    public static int ToPhysical(double logicalCoord)
    {
        return (int)Math.Floor(logicalCoord * Scale());
    }

    public static string CaptureJpegBase64(int maxWidth, out int logicalW, out int logicalH)
    {
        int pw, ph;
        Pixels(out pw, out ph);
        double s = Scale();
        logicalW = Math.Max(1, (int)Math.Round(pw / s));
        logicalH = Math.Max(1, (int)Math.Round(ph / s));
        int outW = Math.Min(logicalW, Math.Max(320, maxWidth));
        int outH = Math.Max(1, (int)Math.Round(ph * (outW / (double)pw)));

        using (var full = new Bitmap(pw, ph, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(full))
            {
                g.CopyFromScreen(0, 0, 0, 0, new Size(pw, ph), CopyPixelOperation.SourceCopy);
                DrawCurrentCursor(g);
            }
            using (var scaled = new Bitmap(outW, outH, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.DrawImage(full, 0, 0, outW, outH);
                }
                using (var ms = new MemoryStream())
                {
                    var codec = ImageCodecInfo.GetImageEncoders()
                                    .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    if (codec != null)
                    {
                        using (var ep = new EncoderParameters(1))
                        {
                            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 76L);
                            scaled.Save(ms, codec, ep);
                        }
                    }
                    else
                        scaled.Save(ms, ImageFormat.Jpeg);
                    return Convert.ToBase64String(ms.ToArray());
                }
            }
        }
    }

    static void DrawCurrentCursor(Graphics g)
    {
        var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
        if (!GetCursorInfo(ref ci) || (ci.flags & CURSOR_SHOWING) == 0 || ci.hCursor == IntPtr.Zero)
            return;
        ICONINFO ii;
        if (!GetIconInfo(ci.hCursor, out ii))
            return;
        try
        {
            IntPtr hdc = g.GetHdc();
            try
            {
                DrawIconEx(hdc, ci.ptScreenPos.X - ii.xHotspot, ci.ptScreenPos.Y - ii.yHotspot,
                           ci.hCursor, 0, 0, 0, IntPtr.Zero, DI_NORMAL);
            }
            finally
            {
                g.ReleaseHdc(hdc);
            }
        }
        finally
        {
            if (ii.hbmColor != IntPtr.Zero)
                DeleteObject(ii.hbmColor);
            if (ii.hbmMask != IntPtr.Zero)
                DeleteObject(ii.hbmMask);
        }
    }
}

static class DesktopApps
{
    const int GWL_EXSTYLE = -20;
    const uint WS_EX_TOOLWINDOW = 0x00000080;
    const uint WS_EX_APPWINDOW = 0x00040000;
    const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    const int DWMWA_CLOAKED = 14;
    const uint GW_OWNER = 4;
    const int SW_RESTORE = 9;
    const int SW_SHOWNORMAL = 1;
    const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    const uint SIGDN_NORMALDISPLAY = 0x00000000;
    const uint SIGDN_PARENTRELATIVEPARSING = 0x80018001;

    static readonly Guid BHID_EnumItems = new Guid("94f60519-2850-4924-aa5a-d15e84868039");
    static readonly Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    static readonly Guid IID_IEnumShellItems = new Guid("70629033-e363-4a28-a567-0db78006e6d7");

    static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.Ordinal) {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow",
        "TopLevelWindowForOverflowXamlIsland"
    };

    static readonly Dictionary<string, string[]> AppAliases =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase) {
            { "微信", new[] { "wechat", "weixin", "微信" } },
            { "wechat", new[] { "wechat", "weixin", "微信" } },
            { "飞书", new[] { "feishu", "lark", "飞书" } },
            { "钉钉", new[] { "dingtalk", "钉钉" } },
            { "浏览器", new[] { "microsoft edge", "google chrome", "edge", "chrome", "firefox" } },
            { "edge", new[] { "microsoft edge", "msedge", "edge" } },
            { "chrome", new[] { "google chrome", "chrome" } },
            { "记事本", new[] { "notepad", "记事本" } },
            { "notepad", new[] { "notepad", "记事本" } },
            { "计算器", new[] { "calculator", "calc", "计算器" } },
            { "calculator", new[] { "calculator", "calc", "计算器" } },
            { "画图", new[] { "paint", "mspaint", "画图" } },
            { "终端", new[] { "windows terminal", "terminal", "终端" } },
            { "设置", new[] { "settings", "设置" } },
            { "资源管理器", new[] { "file explorer", "explorer", "文件资源管理器", "资源管理器" } },
            { "vscode", new[] { "visual studio code", "code" } },
            { "vs code", new[] { "visual studio code", "code" } },
            { "网易云音乐", new[] { "cloudmusic", "网易云音乐" } },
            { "qq音乐", new[] { "qqmusic", "qq音乐" } },
            { "word", new[] { "microsoft word", "winword", "word" } },
            { "excel", new[] { "microsoft excel", "excel" } },
            { "ppt", new[] { "microsoft powerpoint", "powerpoint", "powerpnt" } }
        };

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid,
                           [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdnName, out IntPtr ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint celt, [MarshalAs(UnmanagedType.Interface)] out IShellItem rgelt, out uint pceltFetched);
        void Skip(uint celt);
        void Reset();
        void Clone(out IEnumShellItems ppenum);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc,
                                                  [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
                                                  out IShellItem ppv);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr ShellExecuteW(IntPtr hwnd, string lpOperation, string lpFile, string lpParameters,
                                       string lpDirectory, int nShowCmd);
    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hwnd, int nIndex);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextW(IntPtr hwnd, StringBuilder buf, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassNameW(IntPtr hwnd, StringBuilder buf, int maxCount);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr hwnd, uint uCmd);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hwnd, int nCmdShow);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName,
                                                  ref int lpdwSize);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int pvAttribute, int cbAttribute);
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT pvAttribute, int cbAttribute);

    static readonly object cacheLock = new object();
    static readonly Dictionary<string, string> descCache =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static List<AppEntry> startAppsCache;
    static DateTime startAppsTime = DateTime.MinValue;

    static string WindowText(IntPtr hwnd)
    {
        var sb = new StringBuilder(512);
        int n = GetWindowTextW(hwnd, sb, sb.Capacity);
        return n > 0 ? sb.ToString() : "";
    }

    static string WindowClass(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        int n = GetClassNameW(hwnd, sb, sb.Capacity);
        return n > 0 ? sb.ToString() : "";
    }

    static string ProcessPath(uint pid)
    {
        IntPtr p = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (p == IntPtr.Zero)
            return "";
        try
        {
            var sb = new StringBuilder(1024);
            int cap = sb.Capacity;
            return QueryFullProcessImageNameW(p, 0, sb, ref cap) ? sb.ToString() : "";
        }
        finally
        {
            CloseHandle(p);
        }
    }

    static string AppNameFor(string path, string title)
    {
        string stem = string.IsNullOrEmpty(path) ? "" : Path.GetFileNameWithoutExtension(path);
        if (stem.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(title))
            return title;
        if (string.IsNullOrEmpty(path))
            return stem;
        lock (cacheLock)
        {
            string cached;
            if (descCache.TryGetValue(path, out cached))
                return cached;
        }
        string name = stem;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            if (!string.IsNullOrWhiteSpace(info.FileDescription))
                name = info.FileDescription.Trim();
        }
        catch
        {
        }
        lock (cacheLock)
        {
            descCache[path] = name;
        }
        return name;
    }

    static WinInfo Describe(IntPtr hwnd)
    {
        uint pid;
        GetWindowThreadProcessId(hwnd, out pid);
        string path = ProcessPath(pid);
        string title = WindowText(hwnd);
        string exe = string.IsNullOrEmpty(path) ? "" : Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        RECT rect;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf(typeof(RECT))) != 0)
            GetWindowRect(hwnd, out rect);
        return new WinInfo {
            Hwnd = hwnd,
            Pid = pid,
            Exe = exe,
            App = AppNameFor(path, title),
            Title = title,
            Left = rect.Left,
            Top = rect.Top,
            Width = Math.Max(0, rect.Right - rect.Left),
            Height = Math.Max(0, rect.Bottom - rect.Top),
            Minimized = IsIconic(hwnd)
        };
    }

    public static List<WinInfo> ListWindows(bool includeMinimized = false, int maxCount = 40)
    {
        uint selfPid = (uint)Process.GetCurrentProcess().Id;
        var raw = new List<IntPtr>();
        EnumWindows((h, l) =>
        {
            raw.Add(h);
            return true;
        }, IntPtr.Zero);

        var result = new List<WinInfo>();
        foreach (IntPtr h in raw)
        {
            if (!IsWindowVisible(h))
                continue;
            bool min = IsIconic(h);
            if (!includeMinimized && min)
                continue;
            uint ex = unchecked((uint)GetWindowLong(h, GWL_EXSTYLE));
            if ((ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0)
                continue;
            int cloaked;
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0)
                continue;
            if (ShellClasses.Contains(WindowClass(h)))
                continue;
            var w = Describe(h);
            if (w.Pid == selfPid)
                continue;
            if ((w.Width < 8 || w.Height < 8) && !w.Minimized)
                continue;
            if (string.IsNullOrWhiteSpace(w.Title) && string.IsNullOrWhiteSpace(w.App))
                continue;
            result.Add(w);
            if (result.Count >= maxCount)
                break;
        }
        return result;
    }

    public static WinInfo FocusWindow()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero)
            return null;
        return Describe(fg);
    }

    public static List<IntPtr> Popups(IntPtr owner)
    {
        var result = new List<IntPtr>();
        if (owner == IntPtr.Zero)
            return result;
        uint ownerPid;
        uint ownerThread = GetWindowThreadProcessId(owner, out ownerPid);
        var raw = new List<IntPtr>();
        EnumWindows((h, l) =>
        {
            raw.Add(h);
            return true;
        }, IntPtr.Zero);
        foreach (IntPtr h in raw)
        {
            if (h == owner || !IsWindowVisible(h))
                continue;
            uint pid;
            uint tid = GetWindowThreadProcessId(h, out pid);
            string cls = WindowClass(h);
            bool owned = GetWindow(h, GW_OWNER) == owner;
            bool mine = (cls == "#32768" && tid == ownerThread) || owned ||
                        (cls == "tooltips_class32" && pid == ownerPid);
            if (!mine)
                continue;
            int cloaked;
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0)
                continue;
            RECT r;
            if (!GetWindowRect(h, out r) || r.Right <= r.Left || r.Bottom <= r.Top)
                continue;
            result.Add(h);
            if (result.Count >= 8)
                break;
        }
        return result;
    }

    public static List<AppEntry> ListStartMenuApps(bool forceRefresh = false)
    {
        lock (cacheLock)
        {
            if (!forceRefresh && startAppsCache != null &&
                (DateTime.UtcNow - startAppsTime).TotalSeconds < 60)
                return startAppsCache;
        }
        var found = new List<AppEntry>();
        var thread = new Thread(() =>
        {
            IShellItem folder = null;
            IEnumShellItems enumerator = null;
            try
            {
                if (SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, IID_IShellItem, out folder) != 0 ||
                    folder == null)
                    return;
                IntPtr enumPtr;
                folder.BindToHandler(IntPtr.Zero, BHID_EnumItems, IID_IEnumShellItems, out enumPtr);
                if (enumPtr == IntPtr.Zero)
                    return;
                enumerator = (IEnumShellItems)Marshal.GetObjectForIUnknown(enumPtr);
                Marshal.Release(enumPtr);
                while (true)
                {
                    IShellItem item;
                    uint fetched;
                    if (enumerator.Next(1, out item, out fetched) != 0 || fetched == 0 || item == null)
                        break;
                    try
                    {
                        string name = ReadDisplayName(item, SIGDN_NORMALDISPLAY);
                        string id = ReadDisplayName(item, SIGDN_PARENTRELATIVEPARSING);
                        if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(id))
                            found.Add(new AppEntry {
                                Name = name.Trim(),
                                LaunchTarget = "shell:AppsFolder\\" + id.Trim()
                            });
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(item);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (enumerator != null)
                    Marshal.ReleaseComObject(enumerator);
                if (folder != null)
                    Marshal.ReleaseComObject(folder);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join(2500);
        lock (cacheLock)
        {
            startAppsCache = found;
            startAppsTime = DateTime.UtcNow;
        }
        return found;
    }

    static string ReadDisplayName(IShellItem item, uint sigdn)
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            item.GetDisplayName(sigdn, out ptr);
            return ptr == IntPtr.Zero ? "" : Marshal.PtrToStringUni(ptr);
        }
        catch
        {
            return "";
        }
        finally
        {
            if (ptr != IntPtr.Zero)
                Marshal.FreeCoTaskMem(ptr);
        }
    }

    static IEnumerable<string> ExpandTerms(string query)
    {
        string q = (query ?? "").Trim();
        if (q == "")
            yield break;
        yield return q;
        string[] aliases;
        if (AppAliases.TryGetValue(q, out aliases))
            foreach (var a in aliases)
                yield return a;
    }

    static int ScoreText(string candidate, IEnumerable<string> terms)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return 0;
        string c = candidate.Trim().ToLowerInvariant();
        int best = 0;
        foreach (string raw in terms)
        {
            string t = raw.Trim().ToLowerInvariant();
            if (t == "")
                continue;
            if (c == t)
                best = Math.Max(best, 100);
            else if (c.StartsWith(t + " ", StringComparison.Ordinal) || c.StartsWith(t, StringComparison.Ordinal))
                best = Math.Max(best, 75);
            else if (c.Contains(t))
                best = Math.Max(best, 50);
        }
        return best;
    }

    public static WinInfo MatchWindow(string query, IList<WinInfo> windows)
    {
        if (string.IsNullOrWhiteSpace(query) || windows == null)
            return null;
        var terms = ExpandTerms(query).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        WinInfo bestWin = null;
        int bestScore = 0;
        foreach (var w in windows)
        {
            int s = Math.Max(ScoreText(w.App, terms), ScoreText(w.Exe, terms));
            int titleScore = ScoreText(w.Title, terms);
            if (titleScore > 0)
                s = Math.Max(s, Math.Min(titleScore, 65));
            if (s > bestScore)
            {
                bestScore = s;
                bestWin = w;
            }
        }
        return bestScore >= 50 ? bestWin : null;
    }

    public static AppEntry MatchStartApp(string query, IList<AppEntry> installed)
    {
        if (string.IsNullOrWhiteSpace(query) || installed == null)
            return null;
        string trimmed = query.Trim();
        // Reject raw file paths or arbitrary executable extensions for safety.
        if (trimmed.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0 ||
            Regex.IsMatch(trimmed, @"\.(exe|bat|cmd|ps1|vbs|msi|scr|com)$", RegexOptions.IgnoreCase))
            return null;
        var terms = ExpandTerms(trimmed).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        AppEntry best = null;
        int bestScore = 0;
        foreach (var app in installed)
        {
            int s = ScoreText(app.Name, terms);
            if (s > bestScore)
            {
                bestScore = s;
                best = app;
            }
        }
        return bestScore >= 50 ? best : null;
    }

    static bool CameToFront(IntPtr hwnd)
    {
        for (int i = 0; i < 25; i++)
        {
            if (i > 0)
                Thread.Sleep(10);
            if (GetForegroundWindow() == hwnd)
                return true;
        }
        return false;
    }

    public static void BringToFront(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            throw new InvalidOperationException("无效的窗口句柄");
        if (IsIconic(hwnd))
            ShowWindow(hwnd, SW_RESTORE);
        if (SetForegroundWindow(hwnd) && CameToFront(hwnd))
            return;
        IntPtr fg = GetForegroundWindow();
        uint unused;
        uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out unused) : 0;
        uint myThread = GetCurrentThreadId();
        if (fgThread != 0 && fgThread != myThread)
        {
            AttachThreadInput(myThread, fgThread, true);
            try
            {
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            finally
            {
                AttachThreadInput(myThread, fgThread, false);
            }
            if (CameToFront(hwnd))
                return;
        }
        // Kalino fallback: neutral Alt tap unlocks foreground lock cleanly.
        DesktopInput.TapNeutralAlt();
        SetForegroundWindow(hwnd);
        if (CameToFront(hwnd))
            return;
        string block = DesktopAccess.Check();
        throw new InvalidOperationException(block ?? "系统暂时未允许切换该窗口到前台");
    }

    public static string ActivateApp(string target)
    {
        string q = (target ?? "").Trim();
        if (q == "")
            throw new InvalidOperationException("未指定应用名称");
        var open = ListWindows(true, 80);
        var existing = MatchWindow(q, open);
        if (existing != null)
        {
            BringToFront(existing.Hwnd);
            return "已切换到 " + (string.IsNullOrEmpty(existing.App) ? existing.Title : existing.App);
        }
        var app = MatchStartApp(q, ListStartMenuApps());
        if (app == null)
            throw new InvalidOperationException("未在已打开窗口或开始菜单中找到应用：" + q);
        IntPtr rc = ShellExecuteW(IntPtr.Zero, "open", app.LaunchTarget, null, null, SW_SHOWNORMAL);
        long code = rc.ToInt64();
        if (code == 5)
            throw new InvalidOperationException("系统或用户拒绝了启动应用：" + app.Name);
        if (code <= 32)
            throw new InvalidOperationException("无法启动应用：" + app.Name);
        for (int i = 0; i < 30; i++)
        {
            Thread.Sleep(120);
            var win = MatchWindow(app.Name, ListWindows(true, 60)) ?? MatchWindow(q, ListWindows(true, 60));
            if (win != null)
            {
                try
                {
                    BringToFront(win.Hwnd);
                }
                catch
                {
                }
                Thread.Sleep(200);
                break;
            }
        }
        return "已启动 " + app.Name;
    }
}

static class DesktopControls
{
    static int busyFlag;

    static string MapRole(ControlType ct)
    {
        if (ct == null)
            return "panel";
        if (ct == ControlType.Button || ct == ControlType.SplitButton)
            return "push button";
        if (ct == ControlType.MenuItem)
            return "menu item";
        if (ct == ControlType.Hyperlink)
            return "link";
        if (ct == ControlType.Menu)
            return "menu";
        if (ct == ControlType.Window)
            return "window";
        if (ct == ControlType.Document)
            return "page";
        if (ct == ControlType.CheckBox)
            return "check box";
        if (ct == ControlType.RadioButton)
            return "radio button";
        if (ct == ControlType.ComboBox)
            return "combo box";
        if (ct == ControlType.Edit)
            return "entry";
        if (ct == ControlType.ListItem)
            return "list item";
        if (ct == ControlType.TabItem)
            return "page tab";
        if (ct == ControlType.TreeItem)
            return "tree item";
        if (ct == ControlType.DataItem)
            return "table cell";
        if (ct == ControlType.Text)
            return "label";
        if (ct == ControlType.Image)
            return "image";
        if (ct == ControlType.Slider)
            return "slider";
        if (ct == ControlType.Spinner)
            return "spin button";
        if (ct == ControlType.ProgressBar)
            return "progress bar";
        if (ct == ControlType.ToolTip)
            return "tool tip";
        if (ct == ControlType.MenuBar)
            return "menu bar";
        if (ct == ControlType.ToolBar)
            return "tool bar";
        if (ct == ControlType.StatusBar)
            return "status bar";
        if (ct == ControlType.List)
            return "list";
        if (ct == ControlType.Tree)
            return "tree";
        if (ct == ControlType.Table || ct == ControlType.DataGrid)
            return "table";
        if (ct == ControlType.Tab)
            return "page tab list";
        if (ct == ControlType.ScrollBar)
            return "scroll bar";
        if (ct == ControlType.Separator)
            return "separator";
        return "panel";
    }

    static bool IsInterestingRole(string role)
    {
        return role == "push button" || role == "menu item" || role == "link" || role == "menu" ||
               role == "entry" || role == "combo box" || role == "check box" || role == "radio button" ||
               role == "page tab" || role == "list item" || role == "tree item" || role == "slider";
    }

    static CacheRequest CreateCache()
    {
        var req = new CacheRequest();
        req.Add(AutomationElement.NameProperty);
        req.Add(AutomationElement.ControlTypeProperty);
        req.Add(AutomationElement.BoundingRectangleProperty);
        req.Add(AutomationElement.IsEnabledProperty);
        req.Add(AutomationElement.IsOffscreenProperty);
        req.TreeScope = TreeScope.Element;
        return req;
    }

    static ControlInfo ReadCached(AutomationElement el, double scale)
    {
        if (el == null)
            return null;
        try
        {
            var cur = el.Cached;
            if (!cur.IsEnabled || cur.IsOffscreen)
                return null;
            var rect = cur.BoundingRectangle;
            if (rect.IsEmpty || double.IsInfinity(rect.Width) || rect.Width <= 1 || rect.Height <= 1)
                return null;
            string name = (cur.Name ?? "").Trim();
            if (name.Length > 120)
                name = name.Substring(0, 120);
            return new ControlInfo {
                Role = MapRole(cur.ControlType),
                Label = name,
                Value = "",
                X = Math.Round(rect.Left / scale, 1),
                Y = Math.Round(rect.Top / scale, 1),
                W = Math.Round(rect.Width / scale, 1),
                H = Math.Round(rect.Height / scale, 1),
                Enabled = cur.IsEnabled
            };
        }
        catch
        {
            return null;
        }
    }

    static T RunBounded<T>(Func<T> work, int timeoutMs, T fallback)
    {
        if (Interlocked.CompareExchange(ref busyFlag, 1, 0) != 0)
            return fallback;
        T result = fallback;
        var done = new ManualResetEventSlim(false);
        var t = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch
            {
            }
            finally
            {
                Interlocked.Exchange(ref busyFlag, 0);
                done.Set();
            }
        });
        t.SetApartmentState(ApartmentState.MTA);
        t.IsBackground = true;
        t.Start();
        if (!done.Wait(timeoutMs))
            return fallback;
        return result;
    }

    public static ControlInfo ElementAt(double logicalX, double logicalY, int timeoutMs = 450)
    {
        double s = DesktopScreen.Scale();
        double px = logicalX * s, py = logicalY * s;
        return RunBounded(() =>
        {
            var cache = CreateCache();
            using (cache.Activate())
            {
                var el = AutomationElement.FromPoint(new System.Windows.Point(px, py));
                return ReadCached(el, s);
            }
        }, timeoutMs, null);
    }

    public static List<ControlInfo> SnapshotForegroundControls(int maxItems = 48, int budgetMs = 450)
    {
        var fg = DesktopApps.FocusWindow();
        if (fg == null || fg.Hwnd == IntPtr.Zero)
            return new List<ControlInfo>();
        return SnapshotWindowControls(fg.Hwnd, maxItems, budgetMs);
    }

    public static List<ControlInfo> SnapshotWindowControls(IntPtr hwnd, int maxItems = 48, int budgetMs = 450)
    {
        if (hwnd == IntPtr.Zero)
            return new List<ControlInfo>();
        double s = DesktopScreen.Scale();
        var roots = new List<IntPtr> { hwnd };
        roots.AddRange(DesktopApps.Popups(hwnd));
        return RunBounded(() =>
        {
            var sw = Stopwatch.StartNew();
            var list = new List<ControlInfo>();
            var cache = CreateCache();
            using (cache.Activate())
            {
                var queue = new Queue<AutomationElement>();
                foreach (IntPtr h in roots)
                {
                    try
                    {
                        var root = AutomationElement.FromHandle(h);
                        if (root != null)
                            queue.Enqueue(root);
                    }
                    catch
                    {
                    }
                }
                int visited = 0;
                while (queue.Count > 0 && list.Count < maxItems && visited < 650 &&
                       sw.ElapsedMilliseconds < budgetMs)
                {
                    var node = queue.Dequeue();
                    visited++;
                    var info = ReadCached(node, s);
                    if (info != null && IsInterestingRole(info.Role) &&
                        (!string.IsNullOrEmpty(info.Label) || info.Role == "entry"))
                    {
                        info.RefId = "e" + (list.Count + 1);
                        list.Add(info);
                    }
                    if (sw.ElapsedMilliseconds >= budgetMs)
                        break;
                    try
                    {
                        var children = node.FindAll(TreeScope.Children, Automation.ControlViewCondition);
                        int cap = Math.Min(children.Count, 80);
                        for (int i = 0; i < cap; i++)
                            queue.Enqueue(children[i]);
                    }
                    catch
                    {
                    }
                }
            }
            return list;
        }, budgetMs + 250, new List<ControlInfo>());
    }
}

static class DesktopInput
{
    public const ulong MARK = 0x05D0A6EUL;
    const uint INPUT_MOUSE = 0;
    const uint INPUT_KEYBOARD = 1;
    const uint MOUSEEVENTF_MOVE = 0x0001;
    const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    const uint MOUSEEVENTF_LEFTUP = 0x0004;
    const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    const uint MOUSEEVENTF_WHEEL = 0x0800;
    const uint MOUSEEVENTF_HWHEEL = 0x01000;
    const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
    const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    const uint KEYEVENTF_KEYUP = 0x0002;
    const uint KEYEVENTF_UNICODE = 0x0004;
    const uint EM_REPLACESEL = 0x00C2;
    const uint SMTO_ABORTIFHUNG = 0x0002;
    const int WHEEL_DELTA = 120;
    public const int MOST_NOTCHES = 50;

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public UIntPtr dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public UIntPtr dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL, wParamH;
    }
    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT
    {
        public uint type;
        public InputUnion u;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public int left, top, right, bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")]
    static extern uint MapVirtualKeyW(uint uCode, uint uMapType);
    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassNameW(IntPtr hwnd, StringBuilder buf, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint msg, UIntPtr wParam, string lParam,
                                             uint flags, uint timeoutMs, out UIntPtr result);

    public static int NativeInputSize { get { return Marshal.SizeOf(typeof(INPUT)); } }

    static readonly Dictionary<string, ushort> KeyMap =
        new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase) {
            { "ctrl", 0x11 }, { "control", 0x11 }, { "shift", 0x10 }, { "alt", 0x12 }, { "option", 0x12 },
            { "win", 0x5B }, { "cmd", 0x5B }, { "super", 0x5B }, { "meta", 0x5B },
            { "enter", 0x0D }, { "return", 0x0D }, { "tab", 0x09 }, { "space", 0x20 },
            { "backspace", 0x08 }, { "bksp", 0x08 }, { "delete", 0x2E }, { "del", 0x2E },
            { "esc", 0x1B }, { "escape", 0x1B }, { "insert", 0x2D }, { "ins", 0x2D },
            { "home", 0x24 }, { "end", 0x23 }, { "pageup", 0x21 }, { "pgup", 0x21 },
            { "pagedown", 0x22 }, { "pgdn", 0x22 },
            { "left", 0x25 }, { "up", 0x26 }, { "right", 0x27 }, { "down", 0x28 },
            { "f1", 0x70 }, { "f2", 0x71 }, { "f3", 0x72 }, { "f4", 0x73 }, { "f5", 0x74 }, { "f6", 0x75 },
            { "f7", 0x76 }, { "f8", 0x77 }, { "f9", 0x78 }, { "f10", 0x79 }, { "f11", 0x7A }, { "f12", 0x7B },
            { "-", 0xBD }, { "=", 0xBB }, { "[", 0xDB }, { "]", 0xDD }, { "\\", 0xDC },
            { ";", 0xBA }, { "'", 0xDE }, { ",", 0xBC }, { ".", 0xBE }, { "/", 0xBF }, { "`", 0xC0 }
        };

    static readonly HashSet<ushort> ExtendedKeys = new HashSet<ushort> {
        0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x5B, 0x5C, 0xA3, 0xA5
    };

    static INPUT MouseEv(uint flags, int dx = 0, int dy = 0, int data = 0)
    {
        return new INPUT {
            type = INPUT_MOUSE,
            u = new InputUnion {
                mi = new MOUSEINPUT {
                    dx = dx, dy = dy, mouseData = unchecked((uint)data), dwFlags = flags,
                    time = 0, dwExtraInfo = new UIntPtr(MARK)
                }
            }
        };
    }

    static INPUT KeyEv(ushort vk, bool down)
    {
        uint flags = down ? 0u : KEYEVENTF_KEYUP;
        if (ExtendedKeys.Contains(vk))
            flags |= KEYEVENTF_EXTENDEDKEY;
        ushort scan = (ushort)MapVirtualKeyW(vk, 0);
        return new INPUT {
            type = INPUT_KEYBOARD,
            u = new InputUnion {
                ki = new KEYBDINPUT {
                    wVk = vk, wScan = scan, dwFlags = flags, time = 0, dwExtraInfo = new UIntPtr(MARK)
                }
            }
        };
    }

    static INPUT UnicodeEv(ushort unit, bool down)
    {
        return new INPUT {
            type = INPUT_KEYBOARD,
            u = new InputUnion {
                ki = new KEYBDINPUT {
                    wVk = 0, wScan = unit,
                    dwFlags = down ? KEYEVENTF_UNICODE : (KEYEVENTF_UNICODE | KEYEVENTF_KEYUP),
                    time = 0, dwExtraInfo = new UIntPtr(MARK)
                }
            }
        };
    }

    static INPUT MoveToLogical(double lx, double ly)
    {
        int pw, ph;
        DesktopScreen.Pixels(out pw, out ph);
        int px = DesktopScreen.ToPhysical(lx);
        int py = DesktopScreen.ToPhysical(ly);
        int ax = Math.Max(0, Math.Min(65535, (int)Math.Round((px + 0.5) * 65536.0 / pw)));
        int ay = Math.Max(0, Math.Min(65535, (int)Math.Round((py + 0.5) * 65536.0 / ph)));
        return MouseEv(MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE, ax, ay, 0);
    }

    static void SendBatch(INPUT[] inputs)
    {
        if (inputs == null || inputs.Length == 0)
            return;
        uint sent = SendInput((uint)inputs.Length, inputs, NativeInputSize);
        if (sent != inputs.Length)
        {
            string reason = DesktopAccess.Check();
            throw new InvalidOperationException(reason ?? "系统拦截了模拟输入，请检查权限或焦点窗口");
        }
    }

    static void EnsureReady(double? lx = null, double? ly = null)
    {
        var sw = Stopwatch.StartNew();
        int[] mods = { 0x10, 0x11, 0x12, 0x5B, 0x5C };
        while (mods.Any(vk => (GetAsyncKeyState(vk) & 0x8000) != 0))
        {
            if (sw.ElapsedMilliseconds > 3500)
                throw new InvalidOperationException("检测到键盘修饰键处于按下状态，已取消本步输入");
            Thread.Sleep(15);
        }
        int? px = lx.HasValue ? (int?)DesktopScreen.ToPhysical(lx.Value) : null;
        int? py = ly.HasValue ? (int?)DesktopScreen.ToPhysical(ly.Value) : null;
        string block = DesktopAccess.Check(px, py);
        if (block != null)
            throw new InvalidOperationException(block);
    }

    public static void TapNeutralAlt()
    {
        SendBatch(new[] { KeyEv(0x12, true), KeyEv(0x12, false), KeyEv(0x12, true), KeyEv(0x12, false) });
    }

    public static void PointerLogical(out double lx, out double ly)
    {
        POINT p;
        GetCursorPos(out p);
        double s = DesktopScreen.Scale();
        lx = p.X / s;
        ly = p.Y / s;
    }

    public static ushort ParseVk(string token)
    {
        string k = (token ?? "").Trim();
        if (k == "")
            throw new ArgumentException("空键名");
        ushort vk;
        if (KeyMap.TryGetValue(k, out vk))
            return vk;
        if (k.Length == 1)
        {
            char c = char.ToUpperInvariant(k[0]);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                return (ushort)c;
        }
        throw new ArgumentException("不支持的按键名：" + token);
    }

    public static void Click(double lx, double ly, string button = "left", int count = 1, string[] hold = null)
    {
        EnsureReady(lx, ly);
        uint down = MOUSEEVENTF_LEFTDOWN, up = MOUSEEVENTF_LEFTUP;
        if (string.Equals(button, "right", StringComparison.OrdinalIgnoreCase))
        {
            down = MOUSEEVENTF_RIGHTDOWN;
            up = MOUSEEVENTF_RIGHTUP;
        }
        else if (string.Equals(button, "middle", StringComparison.OrdinalIgnoreCase))
        {
            down = MOUSEEVENTF_MIDDLEDOWN;
            up = MOUSEEVENTF_MIDDLEUP;
        }
        var holdVks = (hold ?? new string[0]).Where(x => !string.IsNullOrWhiteSpace(x))
                          .Select(ParseVk).ToArray();
        var pre = new List<INPUT>();
        foreach (ushort vk in holdVks)
            pre.Add(KeyEv(vk, true));
        pre.Add(MoveToLogical(lx, ly));
        SendBatch(pre.ToArray());
        int times = Math.Max(1, Math.Min(3, count));
        for (int i = 0; i < times; i++)
        {
            if (i > 0)
                Thread.Sleep(25);
            SendBatch(new[] { MouseEv(down), MouseEv(up) });
        }
        if (holdVks.Length > 0)
            SendBatch(holdVks.Reverse().Select(vk => KeyEv(vk, false)).ToArray());
    }

    public static void Move(double lx, double ly, double durationSec = 0.12)
    {
        EnsureReady();
        double sx, sy;
        PointerLogical(out sx, out sy);
        int steps = Math.Max(1, Math.Min(30, (int)Math.Round(durationSec / 0.016)));
        for (int i = 1; i <= steps; i++)
        {
            double t = i / (double)steps;
            SendBatch(new[] { MoveToLogical(sx + (lx - sx) * t, sy + (ly - sy) * t) });
            if (i < steps)
                Thread.Sleep(16);
        }
    }

    public static void Drag(double fromX, double fromY, double toX, double toY, double durationSec = 0.24)
    {
        EnsureReady(fromX, fromY);
        SendBatch(new[] { MoveToLogical(fromX, fromY), MouseEv(MOUSEEVENTF_LEFTDOWN) });
        int steps = Math.Max(5, Math.Min(40, (int)Math.Round(durationSec / 0.016)));
        for (int i = 1; i <= steps; i++)
        {
            Thread.Sleep(16);
            double t = i / (double)steps;
            SendBatch(new[] { MoveToLogical(fromX + (toX - fromX) * t, fromY + (toY - fromY) * t) });
        }
        SendBatch(new[] { MoveToLogical(toX, toY), MouseEv(MOUSEEVENTF_LEFTUP) });
    }

    public static void Scroll(double? lx, double? ly, int amount, bool horizontal = false)
    {
        double tx, ty;
        if (lx.HasValue && ly.HasValue)
        {
            tx = lx.Value;
            ty = ly.Value;
        }
        else
            PointerLogical(out tx, out ty);
        EnsureReady(tx, ty);
        int clamped = Math.Max(-MOST_NOTCHES, Math.Min(MOST_NOTCHES, amount));
        if (clamped == 0)
            return;
        var batch = new List<INPUT>();
        if (lx.HasValue && ly.HasValue)
            batch.Add(MoveToLogical(tx, ty));
        uint flag = horizontal ? MOUSEEVENTF_HWHEEL : MOUSEEVENTF_WHEEL;
        int step = clamped > 0 ? WHEEL_DELTA : -WHEEL_DELTA;
        for (int i = 0; i < Math.Abs(clamped); i++)
            batch.Add(MouseEv(flag, 0, 0, step));
        SendBatch(batch.ToArray());
    }

    public static void Combo(string combo)
    {
        EnsureReady();
        var parts = (combo ?? "").Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(p => p.Trim()).Where(p => p != "").ToArray();
        if (parts.Length == 0)
            throw new ArgumentException("空组合键");
        var vks = parts.Select(ParseVk).ToArray();
        var batch = new List<INPUT>(vks.Length * 2);
        foreach (ushort vk in vks)
            batch.Add(KeyEv(vk, true));
        for (int i = vks.Length - 1; i >= 0; i--)
            batch.Add(KeyEv(vks[i], false));
        SendBatch(batch.ToArray());
    }

    static bool TryReplaceClassicEdit(string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length < 24)
            return false;
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero)
            return false;
        uint pid;
        uint tid = GetWindowThreadProcessId(fg, out pid);
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
        if (!GetGUIThreadInfo(tid, ref info) || info.hwndFocus == IntPtr.Zero)
            return false;
        var sb = new StringBuilder(128);
        GetClassNameW(info.hwndFocus, sb, sb.Capacity);
        string cls = sb.ToString();
        if (!cls.Equals("Edit", StringComparison.OrdinalIgnoreCase) &&
            !cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase))
            return false;
        string normalized = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
        UIntPtr res;
        return SendMessageTimeoutW(info.hwndFocus, EM_REPLACESEL, new UIntPtr(1), normalized,
                                   SMTO_ABORTIFHUNG, 3000, out res) != IntPtr.Zero;
    }

    public static void TypeText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;
        EnsureReady();
        if (TryReplaceClassicEdit(text))
            return;
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var buf = new List<INPUT>(64);
        Action flush = () =>
        {
            if (buf.Count == 0)
                return;
            SendBatch(buf.ToArray());
            buf.Clear();
        };
        foreach (char ch in normalized)
        {
            if (ch == '\n')
            {
                flush();
                SendBatch(new[] { KeyEv(0x0D, true), KeyEv(0x0D, false) });
                Thread.Sleep(8);
                continue;
            }
            if (ch == '\t')
            {
                flush();
                SendBatch(new[] { KeyEv(0x09, true), KeyEv(0x09, false) });
                Thread.Sleep(6);
                continue;
            }
            buf.Add(UnicodeEv((ushort)ch, true));
            buf.Add(UnicodeEv((ushort)ch, false));
            if (buf.Count >= 64)
            {
                flush();
                Thread.Sleep(2);
            }
        }
        flush();
    }
}

static class DesktopSafety
{
    static readonly HashSet<string> ControlRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "AXButton", "AXMenuItem", "AXMenuButton", "AXPopUpButton", "AXLink", "AXMenuBarItem",
        "push button", "toggle button", "menu item", "check menu item", "radio menu item", "link", "menu"
    };

    static readonly HashSet<string> KeyRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "AXButton", "push button"
    };

    // Word patterns adapted from Kalino safety.rs:
    // English uses whole-word boundaries (+ re- prefix) so "Eraser tool", "payload", "sender", "Deleted Items"
    // do not false-positive; Chinese matches action verbs directly.
    static readonly Regex SendPattern = new Regex(
        @"(?:\b(?:re)?(?:send|sends|sending|sent|submit|submits|submitting|submitted|publish|publishes|publishing|published|post|posts|posting|posted|reply|replies|replying|replied)\b|(?:发送|提交|发布|寄出|群发|确认发送|立即发送|回复并发送))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex DeletePattern = new Regex(
        @"(?:\b(?:delete|deletes|deleting|remove|removes|removing|removed|erase|erases|erasing|erased|purge|purges|purging|purged|destroy|destroys|destroying|destroyed|uninstall|uninstalls|uninstalling|uninstalled|trash|empty\s+trash|wipe|format)\b|(?:删除|彻底删除|永久删除|清空|销毁|注销|卸载|移除|格式化))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex PayPattern = new Regex(
        @"(?:\b(?:re)?(?:pay|pays|paying|paid|purchase|purchases|purchasing|purchased|buy|buys|buying|bought|checkout|transfer|transfers|transferring|place\s+order|confirm\s+order)\b|(?:支付|付款|立即付款|确认付款|购买|立即购买|下单|提交订单|结算|去结算|转账|汇款|打款|充值))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex EraseCommandPattern = new Regex(
        @"(?:^|[;&|(`]|\bsudo\b)[ \t$>#%]*(" +
        @"(?:rm|rmdir|shred|unlink)[ \t]+[^\s;&|]+(?:[ \t]+[^\s;&|]+)*" +
        @"|git[ \t]+(?:clean[ \t]+-\w*f|reset[ \t]+--hard)[^\n;&|]*" +
        @"|find[ \t][^\n;|]*-delete" +
        @"|dd[ \t][^\n;|]*\bof=\S+" +
        @"|mkfs\S*[^\n;&|]*" +
        @"|diskutil[ \t]+erase\w*[^\n;&|]*" +
        @"|(?:del|erase|rd)[ \t]+[^\n;&|]*" +
        @"|format[ \t]+[a-z]:" +
        @"|(?:Remove-Item|ri)[ \t][^\n;|]*" +
        @")",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

    public static string CategoryTitle(string cat)
    {
        if (cat == "send")
            return "发送/提交";
        if (cat == "delete")
            return "删除/清空";
        if (cat == "pay")
            return "支付/下单";
        return "敏感操作";
    }

    public static string FindErasingCommand(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        var m = EraseCommandPattern.Match(text);
        return m.Success ? m.Groups[1].Value.Trim() : "";
    }

    public static string NormalizeCombo(string combo)
    {
        if (string.IsNullOrWhiteSpace(combo))
            return "";
        var parts = combo.ToLowerInvariant()
                        .Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(p =>
                        {
                            string s = p.Trim();
                            if (s == "control")
                                return "ctrl";
                            if (s == "return")
                                return "enter";
                            if (s == "del")
                                return "delete";
                            if (s == "command" || s == "meta" || s == "win")
                                return "cmd";
                            return s;
                        })
                        .Where(p => p != "")
                        .ToArray();
        return string.Join("+", parts);
    }

    public static string ActOfCombo(string combo)
    {
        string norm = NormalizeCombo(combo);
        if (norm == "")
            return "";
        var parts = norm.Split('+');
        string key = parts[parts.Length - 1];
        var held = new HashSet<string>(parts.Take(parts.Length - 1));
        bool cmd = held.Contains("cmd") || held.Contains("super");
        if ((key == "enter" && (cmd || held.Contains("ctrl"))) ||
            (key == "d" && cmd && held.Contains("shift")))
            return "send";
        if (((key == "backspace" || key == "delete") && cmd) ||
            (key == "delete" && held.Contains("shift")))
            return "delete";
        return "";
    }

    static bool OnlyDeletingText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var matches = DeletePattern.Matches(text);
        if (matches.Count != 1)
            return false;
        var m = matches[0];
        for (int i = 0; i < text.Length; i++)
        {
            if (i >= m.Index && i < m.Index + m.Length)
                continue;
            if (char.IsLetterOrDigit(text[i]))
                return false;
        }
        return true;
    }

    static int CountAxisLines(List<double> coords, double gap)
    {
        if (coords.Count == 0)
            return 0;
        coords.Sort();
        int count = 1;
        double threshold = Math.Max(1.0, gap * 0.5);
        for (int i = 1; i < coords.Count; i++)
            if (coords[i] - coords[i - 1] >= threshold)
                count++;
        return count;
    }

    static double Median(List<double> vals)
    {
        if (vals.Count == 0)
            return 0;
        vals.Sort();
        return vals[vals.Count / 2];
    }

    public static bool IsKeypadDelete(ControlInfo control, IList<ControlInfo> near)
    {
        if (control == null || near == null || !KeyRoles.Contains(control.Role))
            return false;
        var words = new[] { control.Label, control.Value }.Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
        if (words.Length == 0 || !words.All(OnlyDeletingText))
            return false;
        var seenDigits = new HashSet<char>();
        var xs = new List<double>();
        var ys = new List<double>();
        var ws = new List<double>();
        var hs = new List<double>();
        foreach (var e in near)
        {
            if (e == null || !e.HasFrame || !KeyRoles.Contains(e.Role))
                continue;
            string lbl = (e.Label ?? "").Trim();
            if (lbl.Length == 1 && char.IsDigit(lbl[0]) && seenDigits.Add(lbl[0]))
            {
                xs.Add(e.CenterX);
                ys.Add(e.CenterY);
                ws.Add(e.W);
                hs.Add(e.H);
            }
        }
        if (seenDigits.Count < 10)
            return false;
        double mw = Median(ws), mh = Median(hs);
        return CountAxisLines(ys, mh) >= 3 && CountAxisLines(xs, mw) >= 3;
    }

    static bool MatchSensitiveWords(string text, out string category, out string matched)
    {
        category = "";
        matched = "";
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var mp = PayPattern.Match(text);
        if (mp.Success)
        {
            category = "pay";
            matched = mp.Value;
            return true;
        }
        var md = DeletePattern.Match(text);
        if (md.Success)
        {
            category = "delete";
            matched = md.Value;
            return true;
        }
        var ms = SendPattern.Match(text);
        if (ms.Success)
        {
            category = "send";
            matched = ms.Value;
            return true;
        }
        return false;
    }

    public static SafetyVerdict Evaluate(DesktopStep step, ControlInfo elementUnderPoint,
                                         IList<ControlInfo> nearControls, bool trustModelWords)
    {
        if (step == null)
            return SafetyVerdict.Safe;
        if (step.Kind == "seq")
        {
            var reasons = new List<string>();
            string firstCat = "";
            foreach (var sub in step.SubSteps)
            {
                var v = Evaluate(sub, elementUnderPoint, nearControls, trustModelWords);
                if (v.NeedsConfirm)
                {
                    if (firstCat == "")
                        firstCat = v.Category;
                    if (!reasons.Contains(v.Reason))
                        reasons.Add(v.Reason);
                }
            }
            if (reasons.Count == 0)
                return SafetyVerdict.Safe;
            return new SafetyVerdict {
                NeedsConfirm = true,
                Category = firstCat,
                CategoryLabel = CategoryTitle(firstCat),
                Reason = string.Join("、", reasons)
            };
        }
        if (step.Kind == "keys")
        {
            string combo = step.GetString("combo");
            string act = ActOfCombo(combo);
            if (act != "")
                return new SafetyVerdict {
                    NeedsConfirm = true,
                    Category = act,
                    CategoryLabel = CategoryTitle(act),
                    Reason = "快捷键 " + NormalizeCombo(combo)
                };
            return SafetyVerdict.Safe;
        }
        if (step.Kind == "type" || step.Kind == "set_value")
        {
            string text = step.Kind == "type" ? step.GetString("text") : step.GetString("value");
            string cmd = FindErasingCommand(text);
            if (cmd != "")
                return new SafetyVerdict {
                    NeedsConfirm = true,
                    Category = "delete",
                    CategoryLabel = CategoryTitle("delete"),
                    Reason = "危险命令「" + cmd + "」"
                };
            return SafetyVerdict.Safe;
        }
        if (step.Kind == "press" || step.Kind == "click")
        {
            var texts = new List<string>();
            if (elementUnderPoint != null && ControlRoles.Contains(elementUnderPoint.Role))
            {
                if (!string.IsNullOrWhiteSpace(elementUnderPoint.Label))
                    texts.Add(elementUnderPoint.Label);
                if (!string.IsNullOrWhiteSpace(elementUnderPoint.Value))
                    texts.Add(elementUnderPoint.Value);
            }
            if (trustModelWords || texts.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(step.Label))
                    texts.Add(step.Label);
                string argName = step.GetString("name");
                if (!string.IsNullOrWhiteSpace(argName))
                    texts.Add(argName);
            }
            foreach (string t in texts)
            {
                string cat, hit;
                if (MatchSensitiveWords(t, out cat, out hit))
                {
                    if (cat == "delete" && elementUnderPoint != null &&
                        IsKeypadDelete(elementUnderPoint, nearControls))
                        return SafetyVerdict.Safe;
                    return new SafetyVerdict {
                        NeedsConfirm = true,
                        Category = cat,
                        CategoryLabel = CategoryTitle(cat),
                        Reason = "触发控件「" + hit + "」"
                    };
                }
            }
        }
        return SafetyVerdict.Safe;
    }
}
