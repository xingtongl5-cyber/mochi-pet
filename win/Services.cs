using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

class Options
{
    public string Name = "团子", Url = "https://api.openai.com/v1", Model = "gpt-4o-mini", Key = "",
                  Room = "";
    public string Relay = "https://ntfy.sh", Private = "", Contacts = "", UpdateRepo = "";
    public string Clip = "", Skin = "", LastCheckIn = "", CharacterId = "mochi", Accessory = "";
    public int Size = 100;
    public int Theme = 0;
    public int Love = 0, Mood = 85, Hunger = 80, Fish = 10;
    public int PetCount = 0, BallCatches = 0, JobsDone = 0, RpsWins = 0;
    public bool Eco = true, AutoScene, SimpleMode, Gravity = true, Patrol = true, LanDiscover = true;
    public bool WindowSnap = true, MusicDance = true, WorkBuddy = true;
    public bool ControlVision = true, ControlConfirmEveryStep = false;
    public List<string> SavedModels = new List<string>();
    public int TalkMinutes = 0, QuietFrom = 23, QuietTo = 7;
    public bool Talk = true;
    public string LanId = global::Room.Token();
    public bool KeepMail, MuteMail, ReadAloud;
    public Dictionary<string, string> Shortcuts = new Dictionary<string, string>();
    public List<Alarm> Alarms = new List<Alarm>();
    public static string file = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MochiPet", "settings");
    public static Options Load()
    {
        if (!File.Exists(file))
            return new Options { Private = Friends.Create() };
        return new JavaScriptSerializer().Deserialize<Options>(Encoding.UTF8.GetString(
            ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser)));
    }
    public void Save()
    {
        Write(file, this);
    }
    public static void Write(string file, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp, ProtectedData.Protect(
                                         Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(value)),
                                         null, DataProtectionScope.CurrentUser));
            if (File.Exists(file))
                File.Replace(temp, file, null);
            else
                File.Move(temp, file);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
    public Uri Endpoint()
    {
        Uri u = new Uri(Url.TrimEnd('/') +
                        (Url.TrimEnd('/').EndsWith("/chat/completions") ? "" : "/chat/completions"));
        if ((u.Scheme != "https" && !(u.IsLoopback && u.Scheme == "http")) || u.Query != "" ||
            u.Fragment != "" || u.UserInfo != "")
            throw new Exception("请填写 HTTPS 地址或本机 HTTP 地址");
        return u;
    }
}
static class Network
{
    public static HttpClient Open(int limit)
    {
        ServicePointManager.DefaultConnectionLimit = 32;
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) {
            Timeout = TimeSpan.FromSeconds(50), MaxResponseContentBufferSize = limit
        };
    }
}
class Brain
{
    static readonly Lazy<HttpClient> http = new Lazy<HttpClient>(() => Network.Open(1048576));
    List<object> memory = new List<object>();
    public async Task<string> Ask(Options o, string q, string jpg = null, string systemPrompt = null)
    {
        var json = new JavaScriptSerializer();
        string sys = string.IsNullOrWhiteSpace(systemPrompt)
                         ? "你是软萌猫咪团子。用用户的语言简短回答，尽量在80字内。你不能执行电脑指令。"
                         : systemPrompt;
        var msgs = new List<object> {
            new { role = "system", content = sys }
        };
        if (jpg == null)
            msgs.AddRange(memory);
        object input = q;
        if (jpg != null)
            input = new object[] { new { type = "text", text = q },
                                   new { type = "image_url",
                                         image_url = new { url = "data:image/jpeg;base64," + jpg } } };
        var user = new { role = "user", content = input };
        msgs.Add(user);
        using (var req = new HttpRequestMessage(HttpMethod.Post, o.Endpoint()))
        {
            if (o.Key != "")
                req.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", o.Key);
            req.Content =
                new StringContent(json.Serialize(new { model = o.Model, messages = msgs, stream = false }),
                                  Encoding.UTF8, "application/json");
            using (var res = await http.Value.SendAsync(req))
            {
                if (!res.IsSuccessStatusCode)
                    return "接口返回 " + (int)res.StatusCode + "，请检查模型、密钥和权限。";
                dynamic data = json.DeserializeObject(await res.Content.ReadAsStringAsync());
                string a = data["choices"][0]["message"]["content"];
                if (String.IsNullOrWhiteSpace(a))
                    return "没有收到文字回复。";
                if (a.Length > 2000)
                    a = a.Substring(0, 2000);
                if (jpg == null)
                {
                    memory.Add(user);
                    memory.Add(new { role = "assistant", content = a });
                    if (memory.Count > 12)
                        memory.RemoveRange(0, 2);
                }
                return a;
            }
        }
    }
    public async Task<string> AskStateless(Options o, List<object> msgs)
    {
        var json = new JavaScriptSerializer();
        using (var req = new HttpRequestMessage(HttpMethod.Post, o.Endpoint()))
        {
            if (o.Key != "")
                req.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", o.Key);
            req.Content =
                new StringContent(json.Serialize(new { model = o.Model, messages = msgs, stream = false }),
                                  Encoding.UTF8, "application/json");
            using (var res = await http.Value.SendAsync(req))
            {
                if (!res.IsSuccessStatusCode)
                    throw new InvalidOperationException("接口返回 HTTP " + (int)res.StatusCode);
                dynamic data = json.DeserializeObject(await res.Content.ReadAsStringAsync());
                string a = data["choices"][0]["message"]["content"];
                if (String.IsNullOrWhiteSpace(a))
                    throw new InvalidOperationException("模型返回空内容");
                return a.Length > 4000 ? a.Substring(0, 4000) : a;
            }
        }
    }
}
class Scene
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool SystemParametersInfo(int action, int size, StringBuilder path, int flags);
    static string WallpaperPath()
    {
        var path = new StringBuilder(1024);
        SystemParametersInfo(115, 1024, path, 0);
        string p = path.ToString();
        if (!File.Exists(p))
            p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                             @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return p;
    }
    public static string Stamp()
    {
        var path = WallpaperPath();
        return path + "#" + File.GetLastWriteTimeUtc(path).Ticks;
    }
    public static string Read(bool upload)
    {
        string p = WallpaperPath();
        using (var src = Image.FromFile(p)) using (
            var b = new Bitmap(src, 480, Math.Max(1, Math.Min(640, 480 * src.Height / src.Width))))
        {
            if (upload)
                using (var ms = new MemoryStream())
                {
                    b.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
                    return Convert.ToBase64String(ms.ToArray());
                }
            return Describe(b);
        }
    }
    public static string Describe(Bitmap b)
    {
        int r = 0, g = 0, l = 0, n = 0, sky = 0, earth = 0, warm = 0, white = 0;
        for (int y = 0; y < b.Height; y += 8)
            for (int x = 0; x < b.Width; x += 8)
            {
                var c = b.GetPixel(x, y);
                r += c.R;
                g += c.G;
                l += c.B;
                if (y < b.Height / 2 && c.B > c.R + 28 && c.B > c.G && c.B > 135)
                    sky++;
                if (y >= b.Height / 2 && c.G > c.R + 10 && c.G > c.B + 8)
                    earth++;
                if (y < b.Height / 2 && c.R > c.B + 65 && c.R > c.G + 18)
                    warm++;
                if (c.R > 220 && c.G > 220 && c.B > 220)
                    white++;
                n++;
            }
        if (sky > n * .14 && earth > n * .13)
            return "上蓝下绿，像一片晴空下的草地！去追风吧。";
        if (warm > n * .20)
            return "上面一片橘红，像晚霞寄来的明信片。";
        if (white > n * .65)
            return "白茫茫的，像刚下过雪。要不要踩个爪印？";
        return r + g + l < 215 * n     ? "天色暗暗的，陪我数星星吧。"
               : g > r * 1.08 && g > l ? "绿油油的！好想钻进草丛扑蝴蝶。"
               : l > r * 1.1           ? "蓝色一大片，来和我一起钓云朵吧！"
               : r > l * 1.12          ? "暖乎乎的颜色，像刚出炉的栗子！"
                                       : "今天的背景好柔和，适合伸个懒腰～";
    }
}
