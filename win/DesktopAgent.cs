using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// Multi-step desktop control agent protocol & loop (Kalino action schema + observe-plan-safety-execute loop).
sealed class DesktopStep
{
    static readonly HashSet<string> ValidKinds = new HashSet<string>(StringComparer.Ordinal) {
        "activate_app", "open_url", "press", "click", "move", "drag",
        "type", "set_value", "keys", "scroll", "wait", "seq", "done", "ask"
    };

    static readonly HashSet<string> TargetedKinds = new HashSet<string>(StringComparer.Ordinal) {
        "press", "set_value"
    };

    public string Kind = "";
    public string Target = "";
    public string Label = "";
    public string Window = "";
    public Dictionary<string, object> Args = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public List<DesktopStep> SubSteps = new List<DesktopStep>();

    public string GetString(string key, string fallback = "")
    {
        object v;
        if (Args != null && Args.TryGetValue(key, out v) && v != null)
            return Convert.ToString(v) ?? fallback;
        return fallback;
    }

    public double? GetDouble(string key)
    {
        object v;
        if (Args == null || !Args.TryGetValue(key, out v) || v == null)
            return null;
        try
        {
            return Convert.ToDouble(v);
        }
        catch
        {
            return null;
        }
    }

    public int GetInt(string key, int fallback = 0)
    {
        var d = GetDouble(key);
        return d.HasValue ? (int)Math.Round(d.Value) : fallback;
    }

    public string[] GetStringArray(string key)
    {
        object v;
        if (Args == null || !Args.TryGetValue(key, out v) || v == null)
            return new string[0];
        var list = v as System.Collections.IEnumerable;
        if (list == null || v is string)
        {
            string s = Convert.ToString(v);
            return string.IsNullOrWhiteSpace(s) ? new string[0] : s.Split('+');
        }
        var items = new List<string>();
        foreach (var item in list)
        {
            string s = Convert.ToString(item);
            if (!string.IsNullOrWhiteSpace(s))
                items.Add(s.Trim());
        }
        return items.ToArray();
    }

    public static DesktopStep Parse(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException("模型未返回有效操作 JSON");
        string clean = raw.Trim();
        var fence = Regex.Match(clean, @"```(?:json)?\s*([\s\S]*?)```", RegexOptions.IgnoreCase);
        if (fence.Success)
            clean = fence.Groups[1].Value.Trim();
        int start = clean.IndexOf('{');
        int end = clean.LastIndexOf('}');
        if (start < 0 || end <= start)
            throw new InvalidOperationException("未在模型回复中找到 JSON 对象");
        clean = clean.Substring(start, end - start + 1);
        var ser = new JavaScriptSerializer();
        var dict = ser.Deserialize<Dictionary<string, object>>(clean);
        if (dict == null)
            throw new InvalidOperationException("无法解析操作 JSON");
        var step = FromDict(dict);
        step.Validate();
        return step;
    }

    static DesktopStep FromDict(Dictionary<string, object> dict)
    {
        var s = new DesktopStep {
            Kind = dict.ContainsKey("kind") ? (Convert.ToString(dict["kind"]) ?? "").Trim().ToLowerInvariant() : "",
            Target = dict.ContainsKey("target") ? (Convert.ToString(dict["target"]) ?? "").Trim() : "",
            Label = dict.ContainsKey("label") ? (Convert.ToString(dict["label"]) ?? "").Trim() : "",
            Window = dict.ContainsKey("window") ? (Convert.ToString(dict["window"]) ?? "").Trim() : ""
        };
        if (dict.ContainsKey("args") && dict["args"] is Dictionary<string, object>)
            s.Args = new Dictionary<string, object>((Dictionary<string, object>)dict["args"],
                                                    StringComparer.OrdinalIgnoreCase);
        // Allow flat shorthand keys for convenience when models emit top-level fields.
        foreach (var kv in dict)
        {
            if (kv.Key == "kind" || kv.Key == "target" || kv.Key == "label" || kv.Key == "window" || kv.Key == "args")
                continue;
            if (!s.Args.ContainsKey(kv.Key))
                s.Args[kv.Key] = kv.Value;
        }
        if (s.Kind == "seq" && s.Args.ContainsKey("steps") && s.Args["steps"] is System.Collections.ArrayList)
        {
            foreach (var item in (System.Collections.ArrayList)s.Args["steps"])
                if (item is Dictionary<string, object>)
                    s.SubSteps.Add(FromDict((Dictionary<string, object>)item));
        }
        return s;
    }

    public void Validate()
    {
        if (!ValidKinds.Contains(Kind))
            throw new InvalidOperationException("未知动作类型：" + Kind);
        if (Kind == "seq")
        {
            if (SubSteps.Count == 0 || SubSteps.Count > 8)
                throw new InvalidOperationException("seq 必须包含 1 到 8 个子步骤");
            foreach (var sub in SubSteps)
            {
                if (sub.Kind == "seq" || TargetedKinds.Contains(sub.Kind) || sub.Kind == "done" || sub.Kind == "ask")
                    throw new InvalidOperationException("seq 中不允许包含：" + sub.Kind);
                sub.Validate();
            }
            return;
        }
        if (TargetedKinds.Contains(Kind) && string.IsNullOrWhiteSpace(Target))
            throw new InvalidOperationException(Kind + " 缺少 target（控件编号如 e1）");
        if (Kind == "activate_app" && GetString("app") == "" && Target == "")
            throw new InvalidOperationException("activate_app 缺少 app");
        if (Kind == "open_url")
        {
            string u = GetString("url", Target);
            Uri uri;
            if (!Uri.TryCreate(u, UriKind.Absolute, out uri) ||
                (uri.Scheme != "https" && uri.Scheme != "http"))
                throw new InvalidOperationException("open_url 仅支持 http/https 网址");
        }
        if (Kind == "keys" && GetString("combo") == "")
            throw new InvalidOperationException("keys 缺少 combo");
        if (Kind == "type" && GetString("text") == "")
            throw new InvalidOperationException("type 缺少 text");
        if (Kind == "set_value" && GetString("value") == "")
            throw new InvalidOperationException("set_value 缺少 value");
        if ((Kind == "move" || Kind == "drag") && (!GetDouble("x").HasValue || !GetDouble("y").HasValue))
            throw new InvalidOperationException(Kind + " 缺少 x/y 坐标");
        if (Kind == "scroll" && !GetDouble("amount").HasValue)
            throw new InvalidOperationException("scroll 缺少 amount");
    }

    public string Describe()
    {
        if (!string.IsNullOrWhiteSpace(Label))
            return Label;
        switch (Kind)
        {
        case "activate_app": return "打开/切换应用 " + GetString("app", Target);
        case "open_url": return "打开网址 " + GetString("url", Target);
        case "press": return "点击控件 " + Target;
        case "click": return "点击坐标 (" + GetInt("x") + ", " + GetInt("y") + ")";
        case "type": return "输入文字";
        case "set_value": return "填写控件 " + Target;
        case "keys": return "按下快捷键 " + GetString("combo");
        case "scroll": return "滚动 " + GetInt("amount");
        case "wait": return "等待 " + GetDouble("seconds") + " 秒";
        case "seq": return "连续执行 " + SubSteps.Count + " 步操作";
        case "done": return GetString("summary", "任务已完成");
        case "ask": return GetString("question", "需要你的确认或协助");
        default: return Kind;
        }
    }
}

static class DesktopAgentPrompt
{
    public const string SystemPrompt =
        "你是 Windows 桌面控制规划器（参考 Kalino 协议）。每轮观察当前屏幕逻辑尺寸、已打开窗口、前台窗口的 UI Automation 控件清单（含编号 e1, e2... 和逻辑坐标），仅输出一个合法 JSON 对象表示下一步动作，不要输出任何额外文字或解释。\n" +
        "可用动作 schema：\n" +
        "1. {\"kind\":\"activate_app\",\"label\":\"打开记事本\",\"args\":{\"app\":\"记事本\"}}\n" +
        "2. {\"kind\":\"open_url\",\"label\":\"打开网页\",\"args\":{\"url\":\"https://...\"}}\n" +
        "3. {\"kind\":\"press\",\"target\":\"e3\",\"label\":\"点击保存按钮\"}  (优先使用当前控件清单里的 eN 编号！)\n" +
        "4. {\"kind\":\"click\",\"label\":\"点击输入框\",\"args\":{\"x\":420,\"y\":260,\"button\":\"left\",\"count\":1}}\n" +
        "5. {\"kind\":\"set_value\",\"target\":\"e5\",\"label\":\"输入搜索词\",\"args\":{\"value\":\"今日天气\"}}\n" +
        "6. {\"kind\":\"type\",\"label\":\"输入内容\",\"args\":{\"text\":\"你好\\n\"}}\n" +
        "7. {\"kind\":\"keys\",\"label\":\"全选复制\",\"args\":{\"combo\":\"ctrl+c\"}}\n" +
        "8. {\"kind\":\"scroll\",\"label\":\"向下滚动\",\"args\":{\"amount\":-5,\"x\":600,\"y\":400}}\n" +
        "9. {\"kind\":\"wait\",\"label\":\"等待加载\",\"args\":{\"seconds\":1.0}}\n" +
        "10. {\"kind\":\"seq\",\"label\":\"输入并回车\",\"args\":{\"steps\":[{\"kind\":\"type\",\"args\":{\"text\":\"hello\"}},{\"kind\":\"keys\",\"args\":{\"combo\":\"enter\"}}]}}\n" +
        "11. {\"kind\":\"done\",\"label\":\"完成\",\"args\":{\"summary\":\"已完成任务说明\"}}\n" +
        "12. {\"kind\":\"ask\",\"label\":\"请求用户处理\",\"args\":{\"question\":\"遇到登录/验证码/权限等需要用户协助的问题\"}}\n" +
        "规则：每次只返回一步最小确定动作；坐标必须是逻辑像素 DIP（0..logicalW, 0..logicalH）；遇到登录密码、验证码、UAC 或不确定的意图时返回 ask；任务完成后立刻返回 done。";

    public static string BuildObservationText(string task, int stepNum, int maxSteps, int logicalW, int logicalH,
                                              WinInfo focused, IList<WinInfo> openWindows,
                                              IList<ControlInfo> controls, IList<string> trace)
    {
        var sb = new StringBuilder();
        sb.AppendLine("用户目标：" + task);
        sb.AppendLine("进度：第 " + stepNum + " / " + maxSteps + " 步；主屏逻辑坐标：" + logicalW + " x " + logicalH);
        sb.AppendLine("当前前台窗口：" + (focused == null ? "无" : (focused.App + " | " + focused.Title)));
        if (openWindows != null && openWindows.Count > 0)
        {
            sb.AppendLine("可见窗口（前10）：");
            foreach (var w in openWindows.Take(10))
                sb.AppendLine("  - " + w.App + " | " + w.Title + (w.Minimized ? " [最小化]" : ""));
        }
        if (controls != null && controls.Count > 0)
        {
            sb.AppendLine("前台窗口可交互 UIA 控件（优先用 target:eN）：");
            foreach (var c in controls)
            {
                sb.Append("  [").Append(c.RefId).Append("] ").Append(c.Role);
                if (!string.IsNullOrEmpty(c.Label))
                    sb.Append(" \"").Append(c.Label.Replace("\"", "'")).Append('"');
                if (!string.IsNullOrEmpty(c.Value))
                    sb.Append(" val=\"").Append(c.Value.Replace("\"", "'")).Append('"');
                sb.Append(" @(").Append((int)Math.Round(c.CenterX)).Append(',')
                  .Append((int)Math.Round(c.CenterY)).Append(") [")
                  .Append((int)Math.Round(c.W)).Append('x').Append((int)Math.Round(c.H)).AppendLine("]");
            }
        }
        else
            sb.AppendLine("前台窗口暂未读取到 UIA 控件，可结合坐标或快捷键操作。");
        if (trace != null && trace.Count > 0)
        {
            sb.AppendLine("已执行步骤记录：");
            foreach (var line in trace.Take(10))
                sb.AppendLine("  " + line);
        }
        sb.Append("请输出下一步单一 JSON 对象：");
        return sb.ToString();
    }
}

partial class Pet
{
    bool agentRunning;
    volatile bool agentStop;

    void StopDesktopAgent()
    {
        stop = true;
        agentStop = true;
    }

    async void StartDesktopAgent(string rawTask)
    {
        string task = (rawTask ?? "").Trim();
        if (task == "")
        {
            Say("请先输入想让团子帮忙执行的电脑任务～");
            return;
        }
        if (agentRunning || running || busy)
        {
            Say("当前已有任务正在执行，按 Esc 可立即中止。");
            return;
        }
        if (o.Key == "" && o.Endpoint().Host == "api.openai.com")
        {
            Settings();
            Say("请先在「偏好设置」填好 AI 接口和模型，再启用 AI 自主操控。");
            return;
        }
        string modeDesc = o.ControlVision
                              ? "发送当前桌面缩略图与前台控件名称到 " + o.Endpoint().Host
                              : "仅发送窗口标题与前台 UIA 控件名称（不发送屏幕截图）到 " + o.Endpoint().Host;
        if (!Allow("启用 AI 自主电脑操控执行以下任务？\n\n任务：" + task + "\n\n模式：" + modeDesc +
                   "\n安全闸门：遇到发送、删除、支付或危险命令将强制弹窗二次确认。\n执行过程中随时按 Esc 立即停止。"))
            return;

        if (dialog != null)
            dialog.Close();
        agentRunning = true;
        agentStop = false;
        cat.Stay(3);
        Say("开始执行任务，随时按 Esc 立即停止～");
        GetAsyncKeyState(27); // clear prior Esc state

        const int maxSteps = 12;
        var trace = new List<string>();
        try
        {
            for (int stepNum = 1; stepNum <= maxSteps; stepNum++)
            {
                if (agentStop || (GetAsyncKeyState(27) & 0x8001) != 0)
                {
                    Say("已按 Esc 停止 AI 操控。");
                    return;
                }
                string block = await Task.Run(() => DesktopAccess.Check());
                if (block != null)
                {
                    Say(block);
                    return;
                }
                int lw = 1920, lh = 1080;
                WinInfo focused = null;
                List<WinInfo> openWins = null;
                List<ControlInfo> controls = null;
                string jpg = null;
                await Task.Run(() =>
                {
                    DesktopScreen.LogicalSize(out lw, out lh);
                    focused = DesktopApps.FocusWindow();
                    openWins = DesktopApps.ListWindows(true, 12);
                    controls = DesktopControls.SnapshotForegroundControls(48, 450);
                    if (o.ControlVision)
                        jpg = DesktopScreen.CaptureJpegBase64(1280, out lw, out lh);
                });
                if (agentStop || (GetAsyncKeyState(27) & 0x8001) != 0)
                {
                    Say("已按 Esc 停止 AI 操控。");
                    return;
                }
                string obsText = DesktopAgentPrompt.BuildObservationText(
                    task, stepNum, maxSteps, lw, lh, focused, openWins, controls, trace);
                var msgs = new List<object> {
                    new { role = "system", content = DesktopAgentPrompt.SystemPrompt }
                };
                if (jpg != null)
                    msgs.Add(new {
                        role = "user",
                        content = new object[] {
                            new { type = "text", text = obsText },
                            new { type = "image_url", image_url = new { url = "data:image/jpeg;base64," + jpg } }
                        }
                    });
                else
                    msgs.Add(new { role = "user", content = obsText });

                string reply;
                try
                {
                    reply = await brain.AskStateless(o, msgs);
                }
                catch (Exception ex)
                {
                    Say("AI 规划请求失败：" + ex.Message);
                    return;
                }
                if (agentStop || (GetAsyncKeyState(27) & 0x8001) != 0)
                {
                    Say("已按 Esc 停止 AI 操控。");
                    return;
                }
                DesktopStep step;
                try
                {
                    step = DesktopStep.Parse(reply);
                }
                catch (Exception ex)
                {
                    trace.Add("第" + stepNum + "步解析失败：" + ex.Message);
                    if (trace.Count(t => t.Contains("解析失败")) >= 2)
                    {
                        Say("模型未能输出有效操作指令，已停止。");
                        return;
                    }
                    continue;
                }
                if (step.Kind == "done")
                {
                    cat.Play(2);
                    SpawnEffect("任务完成!", false);
                    Say(step.GetString("summary", "任务已经完成啦！"));
                    return;
                }
                if (step.Kind == "ask")
                {
                    cat.Play(1);
                    Say("需要你协助：" + step.GetString("question", "请手动完成当前步骤"));
                    return;
                }

                // Resolve UIA control under target ref or click point for Kalino safety gate.
                ControlInfo under = null;
                if (!string.IsNullOrEmpty(step.Target) && controls != null)
                    under = controls.FirstOrDefault(c => c.RefId.Equals(step.Target, StringComparison.OrdinalIgnoreCase));
                if (under == null && step.Kind == "click" && step.GetDouble("x").HasValue && step.GetDouble("y").HasValue)
                {
                    double cx = step.GetDouble("x").Value, cy = step.GetDouble("y").Value;
                    under = await Task.Run(() => DesktopControls.ElementAt(cx, cy, 400));
                }
                var verdict = DesktopSafety.Evaluate(step, under, controls, under == null);
                if (verdict.NeedsConfirm)
                {
                    if (!Allow("敏感操作确认（" + verdict.CategoryLabel + "）\n\n原因：" + verdict.Reason +
                               "\n动作：" + step.Describe() + "\n\n确认执行这一步吗？"))
                    {
                        Say("已按你的选择取消敏感操作。");
                        return;
                    }
                }
                else if (o.ControlConfirmEveryStep)
                {
                    if (!Allow("第 " + stepNum + " 步操作确认\n\n动作：" + step.Describe() + "\n\n确认继续执行？"))
                    {
                        Say("已取消后续操控。");
                        return;
                    }
                }

                Say("第 " + stepNum + " 步：" + step.Describe());
                cat.Play(4);
                try
                {
                    string outcome = await Task.Run(() => ExecuteDesktopStep(step, controls));
                    trace.Add(stepNum + ". " + step.Describe() + " -> " + outcome);
                }
                catch (Exception ex)
                {
                    trace.Add(stepNum + ". " + step.Describe() + " -> 失败: " + ex.Message);
                    Say("步骤受阻：" + ex.Message);
                    if (ex.Message.Contains("安全桌面") || ex.Message.Contains("管理员权限"))
                        return;
                }

                // Brief settle wait while polling Esc every 50ms.
                for (int w = 0; w < 8; w++)
                {
                    await Task.Delay(50);
                    if (agentStop || (GetAsyncKeyState(27) & 0x8001) != 0)
                    {
                        Say("已按 Esc 停止 AI 操控。");
                        return;
                    }
                }
            }
            Say("已达到单次任务 12 步上限，你可以查看结果或继续补充指令。");
        }
        finally
        {
            agentRunning = false;
            agentStop = false;
            cat.Stay(0);
        }
    }

    static string ExecuteDesktopStep(DesktopStep step, IList<ControlInfo> controls)
    {
        if (step.Kind == "seq")
        {
            var notes = new List<string>();
            foreach (var sub in step.SubSteps)
                notes.Add(ExecuteDesktopStep(sub, controls));
            return string.Join("; ", notes);
        }
        switch (step.Kind)
        {
        case "activate_app":
            return DesktopApps.ActivateApp(step.GetString("app", step.Target));
        case "open_url":
            Shell(step.GetString("url", step.Target));
            return "已打开网页";
        case "press":
        {
            var target = controls == null ? null
                         : controls.FirstOrDefault(c => c.RefId.Equals(step.Target, StringComparison.OrdinalIgnoreCase));
            if (target == null)
                throw new InvalidOperationException("找不到控件 " + step.Target);
            DesktopInput.Click(target.CenterX, target.CenterY, "left", 1);
            return "已点击控件 " + target.RefId + " (" + target.Label + ")";
        }
        case "set_value":
        {
            var target = controls == null ? null
                         : controls.FirstOrDefault(c => c.RefId.Equals(step.Target, StringComparison.OrdinalIgnoreCase));
            if (target == null)
                throw new InvalidOperationException("找不到控件 " + step.Target);
            DesktopInput.Click(target.CenterX, target.CenterY, "left", 1);
            Thread.Sleep(60);
            DesktopInput.Combo("ctrl+a");
            Thread.Sleep(40);
            DesktopInput.TypeText(step.GetString("value"));
            return "已填充控件 " + target.RefId;
        }
        case "click":
        {
            double x = step.GetDouble("x") ?? 0;
            double y = step.GetDouble("y") ?? 0;
            DesktopInput.Click(x, y, step.GetString("button", "left"), step.GetInt("count", 1),
                               step.GetStringArray("hold"));
            return "已点击 (" + (int)Math.Round(x) + "," + (int)Math.Round(y) + ")";
        }
        case "move":
            DesktopInput.Move(step.GetDouble("x").Value, step.GetDouble("y").Value,
                              step.GetDouble("duration") ?? 0.12);
            return "已移动鼠标";
        case "drag":
        {
            double sx, sy;
            if (step.GetDouble("from_x").HasValue && step.GetDouble("from_y").HasValue)
            {
                sx = step.GetDouble("from_x").Value;
                sy = step.GetDouble("from_y").Value;
            }
            else
                DesktopInput.PointerLogical(out sx, out sy);
            DesktopInput.Drag(sx, sy, step.GetDouble("x").Value, step.GetDouble("y").Value,
                              step.GetDouble("duration") ?? 0.24);
            return "已完成拖拽";
        }
        case "type":
            DesktopInput.TypeText(step.GetString("text"));
            return "已输入文字";
        case "keys":
            DesktopInput.Combo(step.GetString("combo"));
            return "已发送快捷键 " + step.GetString("combo");
        case "scroll":
            DesktopInput.Scroll(step.GetDouble("x"), step.GetDouble("y"), step.GetInt("amount"),
                                step.GetString("direction").Equals("horizontal", StringComparison.OrdinalIgnoreCase));
            return "已滚动";
        case "wait":
        {
            int ms = Math.Max(50, Math.Min(5000, (int)Math.Round((step.GetDouble("seconds") ?? 0.5) * 1000)));
            Thread.Sleep(ms);
            return "已等待 " + ms + "ms";
        }
        default:
            throw new InvalidOperationException("未处理的动作：" + step.Kind);
        }
    }
}
