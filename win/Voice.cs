using System;
using System.Net.Http;
using System.Net.Http.Headers;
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
static class VoiceWav
{
    public static byte[] WrapPcm16(byte[] pcm, int sampleRate = 16000)
    {
        int len = pcm == null ? 0 : pcm.Length;
        using (var ms = new System.IO.MemoryStream(44 + len))
        using (var bw = new System.IO.BinaryWriter(ms))
        {
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + len);
            bw.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(sampleRate);
            bw.Write(sampleRate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(len);
            if (len > 0)
                bw.Write(pcm);
            return ms.ToArray();
        }
    }

    public static Uri TranscribeEndpoint(Options o)
    {
        string raw = (o == null ? "" : o.Url ?? "").Trim().TrimEnd('/');
        if (raw.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            raw = raw.Substring(0, raw.Length - "/chat/completions".Length).TrimEnd('/');
        var u = new Uri(raw + "/audio/transcriptions");
        if ((u.Scheme != "https" && !(u.IsLoopback && u.Scheme == "http")) || u.Query != "" ||
            u.Fragment != "" || u.UserInfo != "")
            throw new InvalidOperationException("请先在偏好设置填写有效的语音转写接口地址");
        return u;
    }

    public static async Task<string> TranscribeAsync(Options o, byte[] wavBytes, string model = "whisper-1")
    {
        using (var http = Network.Open(1024 * 1024))
        using (var form = new MultipartFormDataContent())
        using (var req = new HttpRequestMessage(HttpMethod.Post, TranscribeEndpoint(o)))
        {
            if (!string.IsNullOrWhiteSpace(o.Key))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.Key.Trim());
            var file = new ByteArrayContent(wavBytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "speech.wav");
            form.Add(new StringContent(model), "model");
            form.Add(new StringContent("zh"), "language");
            req.Content = form;
            using (var res = await http.SendAsync(req))
            {
                if (!res.IsSuccessStatusCode)
                    throw new InvalidOperationException("语音转写接口返回 HTTP " + (int)res.StatusCode);
                string body = await res.Content.ReadAsStringAsync();
                var dict = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(body);
                if (dict != null && dict.ContainsKey("text") && dict["text"] != null)
                    return Convert.ToString(dict["text"]).Trim();
                return "";
            }
        }
    }
}

partial class Pet
{
    void WhisperVoice(Panel panel, TextBox input, TextBlock status)
    {
        CancellationTokenSource cancel = null;
        var button = Btn("云端语音", () => {}, Mint, Ink);
        button.ToolTip = "录制麦克风并发送到已配置的兼容 Whisper 接口，或本机 Kalino(8895)";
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
            if (string.IsNullOrWhiteSpace(o.Key) && o.Endpoint().Host == "api.openai.com")
            {
                // Try local Kalino gateway if user has no cloud API key configured.
                cancel = new CancellationTokenSource(20000);
                button.Content = "停止收音";
                status.Text = "未配置云端 API Key，正在尝试本机 Kalino(8895)…";
                try
                {
                    string result = await Gateway.Listen(
                        part => { status.Text = "本机 Kalino 正在听…"; input.Text = part; }, cancel.Token);
                    if (!cancel.IsCancellationRequested)
                    {
                        input.Text = result;
                        status.Text = "识别完成，确认后发送或点 AI 控电脑。";
                    }
                }
                catch
                {
                    status.Text = "请直接使用左侧「本地语音」或「系统听写」，或在偏好设置填入 API Key 后用云端语音。";
                }
                finally
                {
                    cancel.Dispose();
                    cancel = null;
                    button.Content = "云端语音";
                }
                return;
            }
            cancel = new CancellationTokenSource(15000);
            button.Content = "完成并转写";
            status.Text = "正在录音（最长 15 秒），说完后点击「完成并转写」…";
            var pcm = new System.IO.MemoryStream();
            try
            {
                using (var mic = new Recorder())
                {
                    while (!cancel.IsCancellationRequested)
                    {
                        byte[] chunk = mic.Read();
                        if (chunk != null && chunk.Length > 0)
                            pcm.Write(chunk, 0, chunk.Length);
                        await Task.Delay(25);
                    }
                }
                if (pcm.Length < 1600)
                {
                    status.Text = "录音时间太短，请再试一次。";
                    return;
                }
                status.Text = "正在调用 " + o.Endpoint().Host + " 转写语音…";
                string text = await VoiceWav.TranscribeAsync(o, VoiceWav.WrapPcm16(pcm.ToArray()));
                if (!string.IsNullOrWhiteSpace(text))
                {
                    input.Text = text;
                    status.Text = "转写完成：" + text;
                }
                else
                    status.Text = "未识别到清晰人声，请重试。";
            }
            catch (Exception ex)
            {
                status.Text = "云端语音失败：" + ex.Message + "（可直接用左侧「本地语音」）";
            }
            finally
            {
                pcm.Dispose();
                if (cancel != null)
                {
                    cancel.Dispose();
                    cancel = null;
                }
                button.Content = "云端语音";
            }
        };
    }
}
