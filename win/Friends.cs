using System;
using System.Linq;
using System.Text;
using System.Net.Http;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading;
class Friends : IDisposable
{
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
    CancellationTokenSource stop = new CancellationTokenSource();
    public Action<string, string> Receipt;
    public string KeyFor(string name)
    {
        return "friend/" + Hash(inbox[name]);
    }
    public Friends(Options o)
    {

        if (o.Relay == "")
            return;
        var uri = new Uri(o.Relay.TrimEnd('/') + "/");
        if (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback))
            throw new Exception("公网中继需要 HTTPS");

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
                    if (channels.ContainsKey(name) || inbox.ContainsValue(Hash(secret + me)))
                        throw new Exception("重复的好友码或备注。");
                    channels.Add(name, new Room(new Options { Room = secret }, false));
                    inbox[name] = Hash(secret + me);
                    outbox[name] = Hash(secret + parts[1]);
                }
            }
        }
        client = Network.Open(8192);
        client.BaseAddress = uri;
    }
    public async Task Send(string name, string msg, string seq = null, string ack = "")
    {
        var p = new Packet { msg = msg, ack = ack, seq = seq ?? Room.Token(), time = DateTime.UtcNow.Ticks };
        using (var res = await client.PostAsync(outbox[name], new ByteArrayContent(channels[name].Encode(p))))
            res.EnsureSuccessStatusCode();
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
                using (var res = await client.GetAsync(inbox[name], stop.Token))
                {
                    res.EnsureSuccessStatusCode();
                    if (failed)
                        error("中继已恢复");
                    failed = false;
                    if ((int)res.StatusCode == 204)
                        continue;
                    var p = channels[name].Decode(await res.Content.ReadAsByteArrayAsync());
                    if (p != null && p.msg.Length <= 240 &&
                        Math.Abs((double)p.time - DateTime.UtcNow.Ticks) < TimeSpan.TicksPerMinute * 10 &&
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
            }
            catch
            {
                if (!failed && !stop.IsCancellationRequested)
                    error("中继连接失败，正在重试");
                failed = true;
                delay = 15000;
            }
            if (delay > 0)
                await Task.Delay(delay);
        }
    }
    public void Dispose()
    {
        stop.Cancel();
        if (client != null)
            client.Dispose();
    }
}
