using System;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

// 100 ms PCM buffers. No capture device is opened before the local recognizer is ready.
sealed class Recorder : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format
    {
        public ushort type, channels;
        public uint rate, bytes;
        public ushort align, bits, extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public IntPtr data;
        public uint length, recorded;
        public UIntPtr user;
        public uint flags, loops;
        public IntPtr next, reserved;
    }
    [DllImport("winmm.dll")]
    static extern int waveInOpen(out IntPtr h, uint device, ref Format f, IntPtr cb, IntPtr user, uint flags);
    [DllImport("winmm.dll")]
    static extern int waveInPrepareHeader(IntPtr h, IntPtr p, int size);
    [DllImport("winmm.dll")]
    static extern int waveInUnprepareHeader(IntPtr h, IntPtr p, int size);
    [DllImport("winmm.dll")]
    static extern int waveInAddBuffer(IntPtr h, IntPtr p, int size);
    [DllImport("winmm.dll")]
    static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")]
    static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")]
    static extern int waveInClose(IntPtr h);
    IntPtr handle;
    readonly List<IntPtr> buffers = new List<IntPtr>();
    int index;
    static int size = Marshal.SizeOf(typeof(Header));
    static void Check(int code)
    {
        if (code != 0)
            throw new Exception("麦克风不可用，错误 " + code);
    }
    public Recorder()
    {
        var f = new Format { type = 1, channels = 1, rate = 16000, bytes = 32000, align = 2, bits = 16 };
        Check(waveInOpen(out handle, uint.MaxValue, ref f, IntPtr.Zero, IntPtr.Zero, 0));
        try
        {
            for (int i = 0; i < 8; i++)
            {
                var p = Marshal.AllocHGlobal(size + 3200);
                Marshal.StructureToPtr(new Header { data = IntPtr.Add(p, size), length = 3200 }, p, false);
                int result = waveInPrepareHeader(handle, p, size);
                if (result != 0)
                {
                    Marshal.FreeHGlobal(p);
                    Check(result);
                }
                buffers.Add(p);
                Check(waveInAddBuffer(handle, p, size));
            }
            Check(waveInStart(handle));
        }
        catch
        {
            Dispose();
            throw;
        }
    }
    public byte[] Read()
    {
        var p = buffers[index];
        var hdr = (Header)Marshal.PtrToStructure(p, typeof(Header));
        if ((hdr.flags & 1) == 0)
            return null;
        byte[] data = new byte[hdr.recorded];
        Marshal.Copy(hdr.data, data, 0, data.Length);
        Check(waveInAddBuffer(handle, p, size));
        index = (index + 1) % buffers.Count;
        return data;
    }
    public void Dispose()
    {
        if (handle == IntPtr.Zero)
            return;
        waveInReset(handle);
        foreach (var p in buffers)
            if (waveInUnprepareHeader(handle, p, size) == 0)
                Marshal.FreeHGlobal(p);
        waveInClose(handle);
        handle = IntPtr.Zero;
    }
}
class Gateway
{
    static async Task<Dictionary<string, string>> Receive(ClientWebSocket ws, CancellationToken ct)
    {
        var buf = new byte[32768];
        int pos = 0;
        while (pos < buf.Length)
        {
            var part = await ws.ReceiveAsync(new ArraySegment<byte>(buf, pos, buf.Length - pos), ct);
            if (part.MessageType != WebSocketMessageType.Text)
                break;
            pos += part.Count;
            if (part.EndOfMessage)
            {
                var raw = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                    Encoding.UTF8.GetString(buf, 0, pos));
                return new Dictionary<string, string> {
                    { "type", Convert.ToString(raw["type"]) },
                    { "text", raw.ContainsKey("text") ? Convert.ToString(raw["text"]) : "" }
                };
            }
        }
        throw new Exception("语音网关响应异常");
    }
    public static async Task<string> Listen(Action<string> show, CancellationToken ct,
                                            Func<byte[]> sample = null, int port = 8895)
    {
        using (var ws = new ClientWebSocket())
        {
            ws.Options.Proxy = null;
            await ws.ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/ws"), ct);
            var start = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(
                new { type = "start", language = "Chinese", turns = true, context = "团子 记事本 计算器" }));
            await ws.SendAsync(new ArraySegment<byte>(start), WebSocketMessageType.Text, true, ct);
            if ((await Receive(ws, ct))["type"] != "ready")
                throw new Exception("网关未就绪");
            using (var mic = sample == null ? new Recorder() : null)
            {
                show("");
                var next = Receive(ws, ct);
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    if (next.IsCompleted)
                    {
                        var m = await next;
                        if (m["type"] == "final")
                            return m["text"];
                        if (m["type"] == "error")
                            throw new Exception("识别失败");
                        if (m["type"] == "partial")
                            show(m["text"]);
                        next = Receive(ws, ct);
                    }
                    var audio = sample == null ? mic.Read() : sample();
                    if (audio != null)
                        await ws.SendAsync(new ArraySegment<byte>(audio), WebSocketMessageType.Binary, true,
                                           ct);
                    await Task.Delay(16, ct);
                }
            }
        }
    }
}
partial class Pet
{
    void Kalino(Panel panel, TextBox input, TextBlock status)
    {
        CancellationTokenSource cancel = null;
        var button = Btn("Kalino 语音",
                         () =>
                         {},
                         Mint, Ink);
        panel.Children.Add(button);
        OnLeave(() =>
        {
            if (cancel != null)
                cancel.Cancel();
        });
        button.Click += async (s, e) =>
        {
            if (cancel != null)
            {
                cancel.Cancel();
                return;
            }
            cancel = new CancellationTokenSource(25000);
            button.Content = "停止录音";
            status.Text = "正在连接本机 Kalino…";
            try
            {
                string result = await Gateway.Listen(
                    part =>
                    {
                        status.Text = "正在听 · 最长 25 秒";
                        input.Text = part;
                    },
                    cancel.Token);
                if (!cancel.IsCancellationRequested)
                {
                    input.Text = result;
                    status.Text = "识别结束。确认文字后发送，或请 AI 拆解任务。";
                }
            }
            catch
            {
                status.Text = cancel.IsCancellationRequested
                                  ? "录音已停止"
                                  : "请检查麦克风和本地 kalino-hear 服务（端口 8895）";
            }
            finally
            {
                cancel.Dispose();
                cancel = null;
                button.Content = "Kalino 语音";
            }
        };
    }
}
