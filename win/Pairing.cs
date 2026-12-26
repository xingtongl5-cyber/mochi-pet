using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

sealed class PairResult
{
    public string Alias, PublicKey;
}

static class Pairing
{
    const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    public static string GenerateCode()
    {
        var bytes = new byte[8];
        using (var rng = RandomNumberGenerator.Create())
            rng.GetBytes(bytes);
        var chars = new char[8];
        for (int i = 0; i < 8; i++)
            chars[i] = Alphabet[bytes[i] % Alphabet.Length];
        return "MOCHI-" + new string(chars, 0, 4) + "-" + new string(chars, 4, 4);
    }

    public static string NormalizeCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "";
        string s = raw.Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "");
        if (s.StartsWith("MOCHI"))
            s = s.Substring(5);
        if (s.Length != 8 || s.Any(c => Alphabet.IndexOf(c) < 0))
            return "";
        return s;
    }

    public static string TopicFor(string normCode)
    {
        return "mochi-p-" + Friends.Hash("pair-topic-v1:" + normCode).Substring(0, 28).ToLowerInvariant();
    }

    static Room CipherFor(string normCode)
    {
        return new Room(new Options { Room = "pair-key-v1:" + normCode }, false);
    }

    public static string RelayFor(Options o)
    {
        string r = o == null || string.IsNullOrWhiteSpace(o.Relay) ? Friends.DefaultRelay : o.Relay.Trim();
        try
        {
            var u = new Uri(r.TrimEnd('/') + "/");
            return Friends.IsNtfy(u) ? u.AbsoluteUri.TrimEnd('/') : Friends.DefaultRelay;
        }
        catch
        {
            return Friends.DefaultRelay;
        }
    }

    public static string SanitizeAlias(string name, string fallback = "好友")
    {
        string clean = Regex.Replace(name ?? "", @"\s+", "").Trim();
        if (clean.Length > 16)
            clean = clean.Substring(0, 16);
        return clean == "" ? fallback : clean;
    }

    static bool ValidPublicKey(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length != 96)
            return false;
        try
        {
            byte[] raw = Convert.FromBase64String(key);
            if (Convert.ToBase64String(raw) != key)
                return false;
            using (var pub = ECDiffieHellmanCngPublicKey.FromByteArray(raw, CngKeyBlobFormat.EccPublicBlob))
                return pub != null;
        }
        catch
        {
            return false;
        }
    }

    static async Task PublishAsync(HttpClient http, string topic, Room cipher, Packet p, CancellationToken ct)
    {
        string body = Convert.ToBase64String(cipher.Encode(p));
        using (var content = new StringContent(body, Encoding.UTF8, "text/plain"))
        using (var res = await http.PostAsync(topic, content, ct))
            res.EnsureSuccessStatusCode();
    }

    static async Task<Packet> WaitPacketAsync(HttpClient streamHttp, string topic, Room cipher,
                                              Func<Packet, bool> match, CancellationToken ct)
    {
        var json = new JavaScriptSerializer();
        using (var req = new HttpRequestMessage(HttpMethod.Get, topic + "/json?since=2m"))
        using (var res = await streamHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            res.EnsureSuccessStatusCode();
            using (var stream = await res.Content.ReadAsStreamAsync())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                while (!ct.IsCancellationRequested)
                {
                    var lineTask = reader.ReadLineAsync();
                    var done = await Task.WhenAny(lineTask, Task.Delay(Timeout.Infinite, ct));
                    if (done != lineTask)
                        ct.ThrowIfCancellationRequested();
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
                        var p = cipher.Decode(raw);
                        if (p != null &&
                            Math.Abs((double)p.time - DateTime.UtcNow.Ticks) < TimeSpan.TicksPerMinute * 5 &&
                            match(p))
                            return p;
                    }
                    catch
                    {
                    }
                }
            }
        }
        throw new TimeoutException("邀请码已过期或无人加入。");
    }

    public static async Task<PairResult> HostAsync(Options o, string rawCode, CancellationToken ct,
                                                   string relayOverride = null)
    {
        string norm = NormalizeCode(rawCode);
        if (norm == "")
            throw new Exception("邀请码格式不正确。");
        string myKey = Friends.Code(o);
        string myName = SanitizeAlias(o.Name, "团子");
        string topic = TopicFor(norm);
        string baseUrl = (relayOverride ?? RelayFor(o)).TrimEnd('/') + "/";
        using (var cipher = CipherFor(norm))
        using (var http = Network.Open(65536))
        using (var streamHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) {
            Timeout = Timeout.InfiniteTimeSpan,
            BaseAddress = new Uri(baseUrl)
        })
        {
            http.BaseAddress = new Uri(baseUrl);
            var join = await WaitPacketAsync(
                streamHttp, topic, cipher,
                p => p.id == "join" && p.msg != myKey && ValidPublicKey(p.msg), ct);
            var reply = new Packet {
                id = "accept",
                name = myName,
                msg = myKey,
                to = join.seq,
                seq = Room.Token(),
                time = DateTime.UtcNow.Ticks
            };
            await PublishAsync(http, topic, cipher, reply, ct);
            return new PairResult { Alias = SanitizeAlias(join.name), PublicKey = join.msg };
        }
    }

    public static async Task<PairResult> JoinAsync(Options o, string rawCode, CancellationToken ct,
                                                   string relayOverride = null)
    {
        string norm = NormalizeCode(rawCode);
        if (norm == "")
            throw new Exception("邀请码格式不正确（应为 8 位，如 MOCHI-XXXX-XXXX）。");
        string myKey = Friends.Code(o);
        string myName = SanitizeAlias(o.Name, "团子");
        string topic = TopicFor(norm);
        string baseUrl = (relayOverride ?? RelayFor(o)).TrimEnd('/') + "/";
        string joinSeq = Room.Token();
        using (var cipher = CipherFor(norm))
        using (var http = Network.Open(65536))
        using (var streamHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) {
            Timeout = Timeout.InfiniteTimeSpan,
            BaseAddress = new Uri(baseUrl)
        })
        {
            http.BaseAddress = new Uri(baseUrl);
            var waitTask = WaitPacketAsync(
                streamHttp, topic, cipher,
                p => p.id == "accept" && p.to == joinSeq && p.msg != myKey && ValidPublicKey(p.msg), ct);
            var req = new Packet {
                id = "join",
                name = myName,
                msg = myKey,
                seq = joinSeq,
                time = DateTime.UtcNow.Ticks
            };
            await PublishAsync(http, topic, cipher, req, ct);
            var accept = await waitTask;
            return new PairResult { Alias = SanitizeAlias(accept.name), PublicKey = accept.msg };
        }
    }
}

partial class Pet
{
    string AddPairedFriend(string preferredAlias, string pubKey)
    {
        var lines = o.Contacts.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var line in lines)
        {
            var parts = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1] == pubKey)
                return "好友 · " + parts[0];
        }
        string alias = Pairing.SanitizeAlias(preferredAlias);
        var used = new HashSet<string>(
            lines.Select(l => l.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)[0]));
        if (used.Contains(alias))
            alias = alias.Substring(0, Math.Min(12, alias.Length)) + "_" + pubKey.Substring(0, 4);
        lines.Add(alias + " " + pubKey);
        o.Contacts = string.Join("\n", lines);
        if (string.IsNullOrWhiteSpace(o.Relay))
            o.Relay = Friends.DefaultRelay;
        o.Save();
        Connect();
        return "好友 · " + alias;
    }

    void InviteFriend()
    {
        var p = Panel("邀请好友");
        int token = pageSeq;
        string code = Pairing.GenerateCode();
        var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        OnLeave(() => cancel.Cancel());

        var cardBox = Group(p, "免服务器一键配对（默认经加密盲中继）");
        var codeText = Txt(code, 22, Teal, true);
        codeText.FontFamily = new System.Windows.Media.FontFamily("Consolas");
        Setting(cardBox, "我的邀请码", "发给好友输入即可自动互加，2 分钟内有效", codeText);
        var status = Txt("已复制到剪贴板，正在等待好友输入邀请码…", 12, Soft);
        Setting(cardBox, "配对状态", null, status);
        try
        {
            Clipboard.SetText(code);
        }
        catch
        {
            status.Text = "请手动复制上方邀请码发给好友，正在等待加入…";
        }
        Footer(Btn("复制邀请码",
                   () =>
                   {
                       try
                       {
                           Clipboard.SetText(code);
                           Say("邀请码已复制！");
                       }
                       catch
                       {
                       }
                   },
                   Mint, Ink),
               Btn("换一个码", InviteFriend, Mint, Ink),
               Btn("返回信箱", Inbox, Apricot, Ink));

        Action listen = async () =>
        {
            try
            {
                var peer = await Pairing.HostAsync(o, code, cancel.Token);
                if (pageSeq != token)
                    return;
                string friendName = AddPairedFriend(peer.Alias, peer.PublicKey);
                cat.Play(2);
                SpawnEffect("新好友 +1", true);
                Say("和「" + peer.Alias + "」配对成功啦！");
                Conversation(friends.KeyFor(friendName));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (pageSeq == token)
                    status.Text = "配对未完成：" + ex.Message;
            }
        };
        listen();
    }

    void JoinFriend()
    {
        var p = Panel("输入邀请码");
        int token = pageSeq;
        CancellationTokenSource cancel = null;
        OnLeave(() =>
        {
            if (cancel != null)
                cancel.Cancel();
        });

        var box = Group(p, "输入好友发来的 8 位邀请码");
        var codeIn = InputRow(box, "邀请码", "例如 MOCHI-7K4P-92MX", "", 24, 240);
        var aliasIn = InputRow(box, "好友备注", "留空则自动使用对方昵称", "", 16, 240);
        var status = Txt("配对过程全程端到端加密，无需配置服务器。", 12, Soft);
        Setting(box, "连接状态", null, status);
        codeIn.Focus();

        Button joinBtn = null;
        joinBtn = Btn("立即配对", async () =>
        {
            if (cancel != null)
                return;
            string typed = codeIn.Text.Trim();
            if (Pairing.NormalizeCode(typed) == "")
            {
                status.Text = "请输入有效的 8 位邀请码。";
                return;
            }
            cancel = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            joinBtn.IsEnabled = false;
            status.Text = "正在安全交换密钥，请稍候…";
            try
            {
                var peer = await Pairing.JoinAsync(o, typed, cancel.Token);
                if (pageSeq != token)
                    return;
                string alias = string.IsNullOrWhiteSpace(aliasIn.Text) ? peer.Alias : aliasIn.Text.Trim();
                string friendName = AddPairedFriend(alias, peer.PublicKey);
                cat.Play(2);
                SpawnEffect("配对成功!", true);
                Say("和「" + alias + "」互加好友成功！");
                Conversation(friends.KeyFor(friendName));
            }
            catch (OperationCanceledException)
            {
                if (pageSeq == token)
                    status.Text = "配对超时，请确认好友已打开「邀请好友」页面。";
            }
            catch (Exception ex)
            {
                if (pageSeq == token)
                    status.Text = "配对失败：" + ex.Message;
            }
            finally
            {
                if (cancel != null)
                {
                    cancel.Dispose();
                    cancel = null;
                }
                if (pageSeq == token)
                    joinBtn.IsEnabled = true;
            }
        });
        joinBtn.IsDefault = true;
        Footer(Btn("返回信箱", Inbox, Mint, Ink), joinBtn);
    }
}
