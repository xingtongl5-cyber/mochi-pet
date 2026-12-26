using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

sealed class ReleaseInfo
{
    public string Tag, Version, HtmlUrl, Notes, AssetUrl, AssetName;
    public long AssetSize;
    public bool HasUpdate;
}

static class Updater
{
    public const string AppVersion = "0.3.0";
    public const string DefaultRepo = "xingtongl5-cyber/mochi-pet";
    const long MaxPackageBytes = 200L * 1024 * 1024;
    static readonly string[] AllowedHosts = {
        "github.com",
        "api.github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
        "codeload.github.com"
    };

    public static string NormalizeRepo(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return "";
        string s = input.Trim().TrimEnd('/');
        if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            s = s.Substring(0, s.Length - 4);
        var m = Regex.Match(s, @"^(?:https?://github\.com/)?([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)$",
                            RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "";
    }

    public static string ResolveRepo(Options o)
    {
        string configured = NormalizeRepo(o == null ? "" : o.UpdateRepo);
        return configured != "" ? configured : NormalizeRepo(DefaultRepo);
    }

    public static string ReleasesPageUrl(string repo)
    {
        string norm = NormalizeRepo(repo);
        return norm == "" ? "" : "https://github.com/" + norm + "/releases";
    }

    public static int[] ParseVersion(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new[] { 0, 0, 0 };
        var m = Regex.Match(text.Trim(), @"(\d+)\.(\d+)(?:\.(\d+))?");
        if (!m.Success)
            return new[] { 0, 0, 0 };
        return new[] {
            int.Parse(m.Groups[1].Value),
            int.Parse(m.Groups[2].Value),
            m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0
        };
    }

    public static bool IsNewer(string candidate, string current = AppVersion)
    {
        int[] a = ParseVersion(candidate), b = ParseVersion(current);
        for (int i = 0; i < 3; i++)
            if (a[i] != b[i])
                return a[i] > b[i];
        return false;
    }

    static bool IsAllowedUri(Uri u)
    {
        if (u == null)
            return false;
        if (u.IsLoopback && (u.Scheme == "http" || u.Scheme == "https"))
            return true;
        if (u.Scheme != "https")
            return false;
        return AllowedHosts.Any(h => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase) ||
                                     u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
    }

    static HttpClient CreateClient()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) {
            Timeout = TimeSpan.FromSeconds(120)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MochiPet/" + AppVersion);
        return client;
    }

    static async Task<HttpResponseMessage> GetSafeAsync(HttpClient client, Uri uri, string accept = null)
    {
        Uri current = uri;
        for (int hop = 0; hop < 6; hop++)
        {
            if (!IsAllowedUri(current))
                throw new InvalidOperationException("不允许的更新地址：" + current.Host);
            var req = new HttpRequestMessage(HttpMethod.Get, current);
            if (!string.IsNullOrEmpty(accept))
                req.Headers.Accept.ParseAdd(accept);
            var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            int code = (int)res.StatusCode;
            if (code >= 300 && code < 400 && res.Headers.Location != null)
            {
                Uri next = res.Headers.Location.IsAbsoluteUri
                               ? res.Headers.Location
                               : new Uri(current, res.Headers.Location);
                res.Dispose();
                current = next;
                continue;
            }
            return res;
        }
        throw new InvalidOperationException("更新重定向次数过多");
    }

    public static async Task<ReleaseInfo> CheckAsync(string repo, string apiBase = "https://api.github.com",
                                                     string webBase = "https://github.com")
    {
        string norm = NormalizeRepo(repo);
        if (norm == "")
            throw new InvalidOperationException("请先在「偏好设置 → 应用更新」填写 GitHub 仓库（格式：用户名/仓库名）。");
        Uri endpoint = new Uri(apiBase.TrimEnd('/') + "/repos/" + norm + "/releases/latest");
        using (var client = CreateClient())
        {
            using (var res = await GetSafeAsync(client, endpoint, "application/vnd.github+json"))
            {
                if (res.StatusCode == HttpStatusCode.NotFound)
                    throw new InvalidOperationException("该仓库尚未发布 GitHub Release，或仓库名不正确。");
                if (res.StatusCode == HttpStatusCode.Forbidden || (int)res.StatusCode == 429)
                    return await CheckViaRedirectAsync(client, norm, webBase);
                res.EnsureSuccessStatusCode();
                string raw = await res.Content.ReadAsStringAsync();
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(raw);
                string tag = data.ContainsKey("tag_name") ? Convert.ToString(data["tag_name"]) : "";
                string html =
                    data.ContainsKey("html_url") ? Convert.ToString(data["html_url"]) : ReleasesPageUrl(norm);
                string body =
                    data.ContainsKey("body") && data["body"] != null ? Convert.ToString(data["body"]) : "";
                string assetUrl = "", assetName = "";
                long assetSize = 0;
                if (data.ContainsKey("assets") && data["assets"] is System.Collections.ArrayList)
                {
                    foreach (Dictionary<string, object> item in (System.Collections.ArrayList)data["assets"])
                    {
                        string name = item.ContainsKey("name") ? Convert.ToString(item["name"]) : "";
                        if (name.Equals("Mochi-Windows.zip", StringComparison.OrdinalIgnoreCase) ||
                            (assetUrl == "" && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                             !name.Contains("Muse")))
                        {
                            assetName = name;
                            assetUrl = item.ContainsKey("browser_download_url")
                                           ? Convert.ToString(item["browser_download_url"])
                                           : "";
                            assetSize = item.ContainsKey("size") ? Convert.ToInt64(item["size"]) : 0;
                        }
                    }
                }
                var parts = ParseVersion(tag);
                return new ReleaseInfo {
                    Tag = tag,
                    Version = parts[0] + "." + parts[1] + "." + parts[2],
                    HtmlUrl = html,
                    Notes = body.Trim(),
                    AssetUrl = assetUrl,
                    AssetName = assetName,
                    AssetSize = assetSize,
                    HasUpdate = IsNewer(tag)
                };
            }
        }
    }

    static async Task<ReleaseInfo> CheckViaRedirectAsync(HttpClient client, string norm, string webBase)
    {
        string baseUrl = webBase.TrimEnd('/');
        Uri latest = new Uri(baseUrl + "/" + norm + "/releases/latest");
        if (!IsAllowedUri(latest))
            throw new InvalidOperationException("不允许的更新地址：" + latest.Host);
        using (var req = new HttpRequestMessage(HttpMethod.Head, latest))
        using (var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead))
        {
            int code = (int)res.StatusCode;
            if (code < 300 || code >= 400 || res.Headers.Location == null)
                throw new InvalidOperationException("该仓库尚未发布 GitHub Release，或网络受限。");
            Uri target = res.Headers.Location.IsAbsoluteUri
                             ? res.Headers.Location
                             : new Uri(latest, res.Headers.Location);
            var m = Regex.Match(target.AbsolutePath, @"/releases/tag/([^/]+)$", RegexOptions.IgnoreCase);
            if (!m.Success)
                throw new InvalidOperationException("未检测到已发布的版本号。");
            string tag = Uri.UnescapeDataString(m.Groups[1].Value);
            var parts = ParseVersion(tag);
            string assetUrl = baseUrl + "/" + norm + "/releases/download/" + Uri.EscapeDataString(tag) +
                              "/Mochi-Windows.zip";
            return new ReleaseInfo {
                Tag = tag,
                Version = parts[0] + "." + parts[1] + "." + parts[2],
                HtmlUrl = target.AbsoluteUri,
                Notes = "发现新版本 " + tag + "（当前网络 API 配额已满，已自动切换直连检测）。",
                AssetUrl = assetUrl,
                AssetName = "Mochi-Windows.zip",
                AssetSize = 0,
                HasUpdate = IsNewer(tag)
            };
        }
    }

    public static async Task<string> DownloadAndApplyAsync(ReleaseInfo info, string appDir,
                                                           Action onBeforeReplace = null)
    {
        if (info == null || string.IsNullOrEmpty(info.AssetUrl))
            throw new InvalidOperationException("该版本未附带 Mochi-Windows.zip 安装包。");
        string fullAppDir = Path.GetFullPath(appDir);
        string workDir = Path.Combine(fullAppDir, ".update");
        string zipPath = Path.Combine(workDir, "Mochi-Windows.zip");
        string stageDir = Path.Combine(workDir, "staging");
        if (Directory.Exists(workDir))
            Directory.Delete(workDir, true);
        Directory.CreateDirectory(stageDir);

        using (var client = CreateClient())
        using (var res = await GetSafeAsync(client, new Uri(info.AssetUrl)))
        {
            res.EnsureSuccessStatusCode();
            if (res.Content.Headers.ContentLength.HasValue &&
                res.Content.Headers.ContentLength.Value > MaxPackageBytes)
                throw new InvalidOperationException("更新包超过大小限制。");
            using (var input = await res.Content.ReadAsStreamAsync())
            using (var output = File.Create(zipPath))
            {
                byte[] buf = new byte[81920];
                long total = 0;
                int read;
                while ((read = await input.ReadAsync(buf, 0, buf.Length)) > 0)
                {
                    total += read;
                    if (total > MaxPackageBytes)
                        throw new InvalidOperationException("更新包超过大小限制。");
                    output.Write(buf, 0, read);
                }
            }
        }

        string stageRoot = Path.GetFullPath(stageDir);
        if (!stageRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
            stageRoot += Path.DirectorySeparatorChar;
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            foreach (var entry in zip.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                    continue;
                string dest = Path.GetFullPath(Path.Combine(stageDir, entry.FullName));
                if (!dest.StartsWith(stageRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("更新包包含非法路径。");
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                entry.ExtractToFile(dest, true);
            }
        }

        string payloadDir = stageDir;
        if (!File.Exists(Path.Combine(payloadDir, "Mochi.exe")))
        {
            var found = Directory.GetFiles(stageDir, "Mochi.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (found == null)
                throw new InvalidOperationException("更新包中未找到 Mochi.exe。");
            payloadDir = Path.GetDirectoryName(found);
        }

        if (onBeforeReplace != null)
            onBeforeReplace();

        string currentExe = Path.Combine(fullAppDir, "Mochi.exe");
        string backupExe = Path.Combine(fullAppDir, "Mochi.exe.old");
        bool movedExe = false;
        try
        {
            if (File.Exists(backupExe))
                File.Delete(backupExe);
            if (File.Exists(currentExe))
            {
                File.Move(currentExe, backupExe);
                movedExe = true;
            }
            foreach (string src in Directory.GetFiles(payloadDir))
            {
                string name = Path.GetFileName(src);
                string dst = Path.Combine(fullAppDir, name);
                File.Copy(src, dst, true);
            }
        }
        catch
        {
            if (movedExe && !File.Exists(currentExe) && File.Exists(backupExe))
                File.Move(backupExe, currentExe);
            throw;
        }
        return currentExe;
    }

    public static void CleanupPrevious(string appDir)
    {
        try
        {
            string oldExe = Path.Combine(appDir, "Mochi.exe.old");
            if (File.Exists(oldExe))
                File.Delete(oldExe);
            string workDir = Path.Combine(appDir, ".update");
            if (Directory.Exists(workDir))
                Directory.Delete(workDir, true);
        }
        catch
        {
        }
    }
}

partial class Pet
{
    bool checkingUpdate;
    async void CheckForUpdates()
    {
        if (checkingUpdate)
            return;
        string repo = Updater.ResolveRepo(o);
        if (repo == "")
        {
            Settings();
            Say("请先在「应用更新」填写 GitHub 仓库（用户名/仓库名）并保存。");
            return;
        }
        checkingUpdate = true;
        var owner = dialog;
        try
        {
            Say("正在检查新版本…");
            var info = await Updater.CheckAsync(repo);
            if (!info.HasUpdate)
            {
                string msg = "当前已是最新版本 v" + Updater.AppVersion + "。";
                if (dialog != null)
                    MessageBox.Show(dialog, msg, "团子 · 检查更新", MessageBoxButton.OK,
                                    MessageBoxImage.Information);
                else
                    Say(msg);
                return;
            }
            string summary = string.IsNullOrWhiteSpace(info.Notes)
                                 ? "包含最新功能与修复。"
                                 : (info.Notes.Length > 260 ? info.Notes.Substring(0, 260) + "…" : info.Notes);
            string prompt = "发现新版本 " + info.Tag + "（当前 v" + Updater.AppVersion + "）\n\n" +
                            summary + "\n\n" +
                            (string.IsNullOrEmpty(info.AssetUrl)
                                 ? "点击「是」打开发布页手动下载？"
                                 : "点击「是」直接下载更新并自动重启团子？");
            var answer = dialog != null
                             ? MessageBox.Show(dialog, prompt, "团子 · 发现更新", MessageBoxButton.YesNo,
                                               MessageBoxImage.Question, MessageBoxResult.Yes)
                             : MessageBox.Show(prompt, "团子 · 发现更新", MessageBoxButton.YesNo,
                                               MessageBoxImage.Question, MessageBoxResult.Yes);
            if (answer != MessageBoxResult.Yes)
                return;
            if (string.IsNullOrEmpty(info.AssetUrl))
            {
                Shell(info.HtmlUrl);
                return;
            }
            Say("正在下载并安装 " + info.Tag + "…");
            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            string newExe = await Updater.DownloadAndApplyAsync(info, appDir, () => Cat.Video(""));
            Process.Start(new ProcessStartInfo(newExe) { UseShellExecute = false, WorkingDirectory = appDir });
            Close();
        }
        catch (Exception ex)
        {
            try
            {
                Cat.LoadAppearance(o);
            }
            catch
            {
            }
            string err = "检查或安装更新失败：" + ex.Message;
            if (dialog != null && dialog == owner)
                MessageBox.Show(dialog, err, "团子 · 更新提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            else
                Say(err);
        }
        finally
        {
            checkingUpdate = false;
        }
    }
}
