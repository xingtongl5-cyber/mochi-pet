using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net.Http;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;

class Friends : IDisposable
{
    public const string DefaultRelay = "https://ntfy.sh";

    public static bool IsNtfy(Uri uri)
    {
        if (uri == null)
            return false;
        return uri.Host.Equals("ntfy.sh", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith(".ntfy.sh", StringComparison.OrdinalIgnoreCase) ||
               uri.AbsolutePath.IndexOf("/ntfy", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static string Create()
    {
        using (var k = new ECDiffieHellmanCng(256)) return Convert.ToBase64String(
            k.Key.Export(CngKeyBlobFormat.EccPrivateBlob));
    }

    public static ECDiffieHellmanCng Key(Options o)
    {
        if (string.IsNullOrEmpty(o.Private))
            o.Private = Create();
        return new ECDiffieHellmanCng(
            CngKey.Import(Convert.FromBase64String(o.Private), CngKeyBlobFormat.EccPrivateBlob));
    }

    public static string Code(Options o)
    {
        using (var k = Key(o)) return Convert.ToBase64String(k.PublicKey.ToByteArray());
    }

    public static string Hash(string s)
    {
        using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s)))
            .Replace("-", "");
    }

    public Dictionary<string, Room> channels = new Dictionary<string, Room>();
    Dictionary<string, string> inbox = new Dictionary<string, string>(),
                               outbox = new Dictionary<string, string>();
    HttpClient client;
    HttpClient streamClient;
    bool useNtfy;
    CancellationTokenSource stop = new CancellationTokenSource();
    public Action<string, string> Receipt;

    public string KeyFor(string name)
    {
        return "friend/" + Hash(inbox[name]);
    }

    public Friends(Options o)
    {
        string relayText = string.IsNullOrWhiteSpace(o.Relay)
                               ? (string.IsNullOrWhiteSpace(o.Contacts) ? "" : DefaultRelay)
                               : o.Relay.Trim();
        if (relayText == "")
            return;
        var uri = new Uri(relayText.TrimEnd('/') + "/");
        if (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback))
            throw new Exception("公网中继需要 HTTPS");
        useNtfy = IsNtfy(uri);

        using (var k = Key(o))
        {
            var me = Code(o);
            foreach (string line in o.Contacts.Split(new[] { '\r', '\n' },
                                                     StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2 || parts[0].Length > 18 || parts[1] == me || channels.Count >= 12)
                    throw new Exception("每行填写 备注 空格 好友码，最多12人，不能添加自己");
                if (parts[1].Length != 96 ||
                    Convert.ToBase64String(Convert.FromBase64String(parts[1])) != parts[1])
                    throw new Exception("好友码格式不正确，请完整复制对方的好友码。");
                using (var pub = ECDiffieHellmanCngPublicKey.FromByteArray(Convert.FromBase64String(parts[1]),
                                                                           CngKeyBlobFormat.EccPublicBlob))
                {
                    string secret = Convert.ToBase64String(k.DeriveKeyMaterial(pub));
                    string name = "好友 · " + parts[0];
                    string inId = Hash(secret + me);
                    string outId = Hash(secret + parts[1]);
                    if (channels.ContainsKey(name) || inbox.ContainsValue(inId))
                        throw new Exception("重复的好友码或备注。");
                    channels.Add(name, new Room(new Options { Room = secret }, false));
                    inbox[name] = inId;
                    outbox[name] = outId;
                }
            }
        }
        client = Network.Open(65536);
        client.BaseAddress = uri;
        if (useNtfy)
        {
            streamClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) {
                Timeout = Timeout.InfiniteTimeSpan,
                BaseAddress = uri
            };
        }
    }

    string TopicFor(string id)
    {
        return useNtfy ? "mochi-" + id.Substring(0, 32).ToLowerInvariant() : id;
    }

    public async Task Send(string name, string msg, string seq = null, string ack = "")
    {
        var p = new Packet { msg = msg, ack = ack, seq = seq ?? Room.Token(), time = DateTime.UtcNow.Ticks };
        byte[] raw = channels[name].Encode(p);
        HttpContent content = useNtfy
                                  ? (HttpContent)new StringContent(Convert.ToBase64String(raw), Encoding.UTF8,
                                                                   "text/plain")
                                  : new ByteArrayContent(raw);
        using (content)
        using (var res = await client.PostAsync(TopicFor(outbox[name]), content))
            res.EnsureSuccessStatusCode();
    }

    async Task HandleDecoded(string name, byte[] raw, HashSet<string> seen,
                             Action<string, string, string, string> receive)
    {
        var p = channels[name].Decode(raw);
        if (p != null && p.msg.Length <= 240 &&
            Math.Abs((double)p.time - DateTime.UtcNow.Ticks) < TimeSpan.TicksPerMinute * 15 &&
            seen.Add(p.seq) && !stop.IsCancellationRequested)
        {
            if (!string.IsNullOrEmpty(p.ack))
            {
                if (Receipt != null)
                    Receipt(KeyFor(name), p.ack);
            }
            else if (!string.IsNullOrWhiteSpace(p.msg))
            {
                receive(KeyFor(name), name, p.msg, p.seq);
                if (!string.IsNullOrEmpty(p.seq))
                    await Send(name, "", null, p.seq);
            }
        }
        if (seen.Count > 1024)
            seen.Clear();
    }

    public async Task Watch(string name, Action<string, string, string, string> receive, Action<string> error)
    {
        var seen = new HashSet<string>();
        bool failed = false;
        while (!stop.IsCancellationRequested)
        {
            int delay = 0;
            try
            {
                if (useNtfy)
                {
                    string path = TopicFor(inbox[name]) + "/json?since=10m";
                    using (var req = new HttpRequestMessage(HttpMethod.Get, path))
                    using (var res = await streamClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead,
                                                                  stop.Token))
                    {
                        res.EnsureSuccessStatusCode();
                        if (failed)
                            error("好友连接已恢复");
                        failed = false;
                        var json = new JavaScriptSerializer();
                        using (var stream = await res.Content.ReadAsStreamAsync())
                        using (var reader = new StreamReader(stream, Encoding.UTF8))
                        {
                            while (!stop.IsCancellationRequested)
                            {
                                var lineTask = reader.ReadLineAsync();
                                var done = await Task.WhenAny(lineTask, Task.Delay(Timeout.Infinite, stop.Token));
                                if (done != lineTask)
                                    break;
                                string line = await lineTask;
                                if (line == null)
                                    break;
                                if (string.IsNullOrWhiteSpace(line))
                                    continue;
                                var obj = json.Deserialize<Dictionary<string, object>>(line);
                                if (obj == null || !obj.ContainsKey("event") ||
                                    Convert.ToString(obj["event"]) != "message" || !obj.ContainsKey("message"))
                                    continue;
                                try
                                {
                                    byte[] raw = Convert.FromBase64String(Convert.ToString(obj["message"]).Trim());
                                    await HandleDecoded(name, raw, seen, receive);
                                }
                                catch
                                {
                                }
                            }
                        }
                    }
                    delay = 2000;
                }
                else
                {
                    using (var res = await client.GetAsync(inbox[name], stop.Token))
                    {
                        res.EnsureSuccessStatusCode();
                        if (failed)
                            error("中继已恢复");
                        failed = false;
                        if ((int)res.StatusCode == 204)
                            continue;
                        await HandleDecoded(name, await res.Content.ReadAsByteArrayAsync(), seen, receive);
                    }
                }
            }
            catch
            {
                if (!failed && !stop.IsCancellationRequested)
                    error("好友连接暂时中断，正在自动重连");
                failed = true;
                delay = 12000;
            }
            if (delay > 0 && !stop.IsCancellationRequested)
                try
                {
                    await Task.Delay(delay, stop.Token);
                }
                catch
                {
                    break;
                }
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        if (client != null)
            client.Dispose();
        if (streamClient != null)
            streamClient.Dispose();
    }
}
