using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class ProviderPreset
{
    public string Id, Name, BaseUrl;
    public string[] Models;
}

static class ModelCatalog
{
    static readonly Lazy<HttpClient> http = new Lazy<HttpClient>(() => Network.Open(2 * 1024 * 1024));

    public static readonly ProviderPreset[] Presets = {
        new ProviderPreset {
            Id = "openai", Name = "OpenAI", BaseUrl = "https://api.openai.com/v1",
            Models = new[] { "gpt-4o-mini", "gpt-4o", "gpt-4.1-mini", "gpt-4.1", "o4-mini" }
        },
        new ProviderPreset {
            Id = "deepseek", Name = "DeepSeek", BaseUrl = "https://api.deepseek.com/v1",
            Models = new[] { "deepseek-chat", "deepseek-reasoner" }
        },
        new ProviderPreset {
            Id = "dashscope", Name = "通义千问 (DashScope)",
            BaseUrl = "https://dashscope.aliyuncs.com/compatible-mode/v1",
            Models = new[] { "qwen-plus", "qwen-max", "qwen-turbo", "qwen-vl-max", "qwen2.5-vl-72b-instruct" }
        },
        new ProviderPreset {
            Id = "zhipu", Name = "智谱 GLM", BaseUrl = "https://open.bigmodel.cn/api/paas/v4",
            Models = new[] { "glm-4-flash", "glm-4-plus", "glm-4v-flash", "glm-4v-plus" }
        },
        new ProviderPreset {
            Id = "moonshot", Name = "Moonshot Kimi", BaseUrl = "https://api.moonshot.cn/v1",
            Models = new[] { "moonshot-v1-8k", "moonshot-v1-32k", "kimi-latest" }
        },
        new ProviderPreset {
            Id = "siliconflow", Name = "硅基流动 (SiliconFlow)", BaseUrl = "https://api.siliconflow.cn/v1",
            Models = new[] { "Qwen/Qwen2.5-72B-Instruct", "deepseek-ai/DeepSeek-V3", "Qwen/Qwen2.5-VL-72B-Instruct" }
        },
        new ProviderPreset {
            Id = "gemini", Name = "Gemini (OpenAI 兼容)",
            BaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai",
            Models = new[] { "gemini-2.5-flash", "gemini-2.5-pro", "gemini-2.0-flash" }
        },
        new ProviderPreset {
            Id = "ollama", Name = "本地 Ollama", BaseUrl = "http://127.0.0.1:11434/v1",
            Models = new[] { "qwen2.5:7b", "qwen2.5vl:7b", "llama3.2-vision", "deepseek-r1:8b" }
        },
        new ProviderPreset {
            Id = "lmstudio", Name = "本地 LM Studio", BaseUrl = "http://127.0.0.1:1234/v1",
            Models = new[] { "local-model" }
        },
        new ProviderPreset {
            Id = "custom", Name = "自定义兼容接口", BaseUrl = "",
            Models = new string[0]
        }
    };

    public static int DetectPresetIndex(string url)
    {
        string u = (url ?? "").Trim().TrimEnd('/').ToLowerInvariant();
        if (u.EndsWith("/chat/completions"))
            u = u.Substring(0, u.Length - "/chat/completions".Length).TrimEnd('/');
        for (int i = 0; i < Presets.Length - 1; i++)
        {
            string baseU = Presets[i].BaseUrl.TrimEnd('/').ToLowerInvariant();
            if (u == baseU || u.StartsWith(baseU + "/", StringComparison.Ordinal))
                return i;
            try
            {
                var a = new Uri(u);
                var b = new Uri(baseU);
                if (a.Host.Equals(b.Host, StringComparison.OrdinalIgnoreCase) && a.Port == b.Port)
                    return i;
            }
            catch
            {
            }
        }
        return Presets.Length - 1;
    }

    public static List<string> CandidateModels(int presetIndex, Options o, IEnumerable<string> extra = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        Action<string> add = m =>
        {
            string t = (m ?? "").Trim();
            if (t != "" && seen.Add(t))
                list.Add(t);
        };
        if (o != null)
            add(o.Model);
        if (extra != null)
            foreach (var m in extra)
                add(m);
        if (o != null && o.SavedModels != null)
            foreach (var m in o.SavedModels)
                add(m);
        if (presetIndex >= 0 && presetIndex < Presets.Length)
            foreach (var m in Presets[presetIndex].Models)
                add(m);
        return list;
    }

    public static Uri ModelsEndpoint(string baseUrl)
    {
        string raw = (baseUrl ?? "").Trim().TrimEnd('/');
        if (raw.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            raw = raw.Substring(0, raw.Length - "/chat/completions".Length).TrimEnd('/');
        if (raw.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
            raw = raw.Substring(0, raw.Length - "/models".Length).TrimEnd('/');
        var u = new Uri(raw + "/models");
        if ((u.Scheme != "https" && !(u.IsLoopback && u.Scheme == "http")) || u.Query != "" ||
            u.Fragment != "" || u.UserInfo != "")
            throw new InvalidOperationException("请填写 HTTPS 地址或本机 HTTP 地址");
        return u;
    }

    public static List<string> ParseModelIds(string jsonText)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ser = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        var root = ser.DeserializeObject(jsonText) as Dictionary<string, object>;
        if (root == null)
            return list;
        object arrObj = null;
        if (root.ContainsKey("data"))
            arrObj = root["data"];
        else if (root.ContainsKey("models"))
            arrObj = root["models"];
        var arr = arrObj as object[];
        if (arr == null)
            return list;
        foreach (var item in arr)
        {
            var d = item as Dictionary<string, object>;
            if (d == null)
                continue;
            string id = "";
            if (d.ContainsKey("id") && d["id"] != null)
                id = Convert.ToString(d["id"]).Trim();
            else if (d.ContainsKey("name") && d["name"] != null)
                id = Convert.ToString(d["name"]).Trim();
            if (id.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
                id = id.Substring(7);
            if (id != "" && seen.Add(id))
                list.Add(id);
        }
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    public static async Task<List<string>> FetchRemoteModelsAsync(string baseUrl, string apiKey)
    {
        Uri u = ModelsEndpoint(baseUrl);
        using (var req = new HttpRequestMessage(HttpMethod.Get, u))
        {
            if (!string.IsNullOrWhiteSpace(apiKey))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            using (var res = await http.Value.SendAsync(req))
            {
                if (!res.IsSuccessStatusCode)
                    throw new InvalidOperationException("拉取模型列表失败（HTTP " + (int)res.StatusCode + "）");
                string body = await res.Content.ReadAsStringAsync();
                var parsed = ParseModelIds(body);
                if (parsed.Count == 0)
                    throw new InvalidOperationException("接口未返回可用模型列表，可直接在下拉框手动输入模型名。");
                return parsed;
            }
        }
    }

    public static async Task<long> TestConnectionAsync(Options o)
    {
        var sw = Stopwatch.StartNew();
        await new Brain().AskStateless(o, new List<object> {
            new { role = "user", content = "Reply with OK" }
        });
        sw.Stop();
        return sw.ElapsedMilliseconds;
    }
}
