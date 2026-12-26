using System;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
class Packet
{
    public string id, name, to, msg, seq, ack;
    public long time;
}
class Room : IDisposable
{
    const int port = 38787;
    static IPAddress group = IPAddress.Parse("239.255.87.87");
    UdpClient udp;
    byte[] enc, mac;
    string id = Token(), name;
    volatile bool closed;
    public Action<Packet> Received;
    public static string Token()
    {
        return Guid.NewGuid().ToString("N");
    }
    public Room(Options o, bool local = true)
    {
        name = o.Name;
        id = o.LanId;
        using (var sha = SHA512.Create())
        {
            var k = sha.ComputeHash(Encoding.UTF8.GetBytes(o.Room));
            enc = k.Take(32).ToArray();
            mac = k.Skip(32).ToArray();
        }
        try
        {
            if (!local)
                return;
            udp = new UdpClient();
            udp.ExclusiveAddressUse = false;
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            udp.JoinMulticastGroup(group, 1);
        }
        catch
        {
            Dispose();
            throw;
        }
    }
    public void Dispose()
    {
        closed = true;
        if (udp != null)
            udp.Close();
    }
    public void Send(string to = "", string msg = "", string seq = null, string ack = "")
    {
        var p = new Packet { id = id,
                             name = name,
                             to = to,
                             msg = msg,
                             seq = seq ?? Token(),
                             ack = ack,
                             time = DateTime.UtcNow.Ticks };
        var all = Encode(p);
        udp.Send(all, all.Length, new IPEndPoint(group, port));
    }
    public byte[] Encode(Packet p)
    {
        byte[] b = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(p));
        using (var a = Aes.Create()) using (var h = new HMACSHA256(mac))
        {
            a.Key = enc;
            using (var t = a.CreateEncryptor())
            {
                var body = a.IV.Concat(t.TransformFinalBlock(b, 0, b.Length)).ToArray();
                return body.Concat(h.ComputeHash(body)).ToArray();
            }
        }
    }
    public Packet Decode(byte[] b)
    {
        if (b.Length < 64 || b.Length > 4096)
            return null;
        int n = b.Length - 32;
        using (var h = new HMACSHA256(mac)) using (var a = Aes.Create())
        {
            var tag = h.ComputeHash(b, 0, n);
            int diff = 0;
            for (int i = 0; i < 32; i++)
                diff |= tag[i] ^ b[n + i];
            if (diff != 0)
                return null;
            using (var t = a.CreateDecryptor(enc, b.Take(16).ToArray()))
            {
                return new JavaScriptSerializer().Deserialize<Packet>(
                    Encoding.UTF8.GetString(t.TransformFinalBlock(b, 16, n - 16)));
            }
        }
    }
    public async Task Listen()
    {
        var seen = new Dictionary<string, DateTime>();
        while (!closed)
        {
            try
            {
                var d = await udp.ReceiveAsync();
                var p = Decode(d.Buffer);
                if (p == null || p.id == id || p.id.Length != 32 || p.name.Length > 16 ||
                    p.msg.Length > 240 || p.seq.Length != 32 ||
                    Math.Abs((double)p.time - DateTime.UtcNow.Ticks) > TimeSpan.TicksPerMinute)
                    continue;
                if (p.ack == null || p.to == null || p.name.Any(char.IsControl) || (p.to != "" && p.to != id))
                    continue;
                if (p.msg != "" && p.to == id)
                    Send(p.id, "", null, p.seq);
                if (seen.ContainsKey(p.seq))
                    continue;
                if (seen.Count > 256)
                    foreach (var k in seen.Where(x => x.Value < DateTime.UtcNow.AddMinutes(-2))
                                 .Select(x => x.Key)
                                 .ToArray())
                        seen.Remove(k);
                if (seen.Count >= 2048)
                    continue;
                seen[p.seq] = DateTime.UtcNow;
                if (!closed && Received != null)
                    Received(p);
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                if (closed)
                    break;
            }
            catch (Exception)
            {
            }
        }
    }
}
