using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

class CharacterProfile
{
    public string Id = "mochi";
    public string Name = "团子";
    public string Role = "月亮邮局 · 见习邮差";
    public string Accent = "#007AFF";
    public string Accessory = "none";
    public string SystemPrompt = "你是软萌猫咪团子。用用户的语言简短回答，尽量在80字内。你不能执行电脑指令。";
    public string PackFile = "";
    public string SkinFile = "";
    public string[] Greetings = new string[0];
    public string[] PetLines = new string[0];
    public string[] IdleLines = new string[0];
    public bool BuiltIn;
    public string Folder = "";
}

static class Characters
{
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static string UserRoot
    {
        get {
            return Path.Combine(Path.GetDirectoryName(Options.file), "characters");
        }
    }

    public static string AppRoot
    {
        get {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "characters");
        }
    }

    public static readonly string[] AccessoryIds = { "none", "star", "heart", "crown", "ribbon" };
    public static readonly string[] AccessoryNames = { "无头饰", "星光发卡", "甜心发箍", "小皇冠", "蝴蝶结" };

    public static List<CharacterProfile> BuiltIns()
    {
        return new List<CharacterProfile> {
            new CharacterProfile {
                Id = "mochi",
                Name = "团子",
                Role = "月亮邮局",
                Accent = "#007AFF",
                Accessory = "none",
                BuiltIn = true,
                SystemPrompt = "你是软萌猫咪邮差团子，温暖细心、喜欢送温暖和明信片。用用户的语言简短回答，尽量在80字内。你不能执行电脑指令。",
                Greetings = new[] {
                    "今天也有一封信，想交给你。",
                    "月亮邮局营业中，随时叫我哦！"
                },
                PetLines = new[] {
                    "呼噜呼噜……", "今天也摸到好运啦！", "再挠挠耳朵嘛～", "被摸头就元气满满！"
                },
                IdleLines = new[] {
                    "伸伸爪子，也活动一下肩膀吧～",
                    "你忙你的，我负责看守鼠标。",
                    "月亮邮局来信：今天也要善待自己。",
                    "我把今天最好看的云夹进信封了。"
                }
            },
            new CharacterProfile {
                Id = "yuzu",
                Name = "柚子",
                Role = "午夜咖啡馆",
                Accent = "#E67E22",
                Accessory = "ribbon",
                BuiltIn = true,
                SystemPrompt = "你是元气治愈的猫耳咖啡师柚子，说话轻快温柔，喜欢用咖啡、热可可和小点心比喻日常。用用户的语言简短回答，尽量在80字内。你不能执行电脑指令。",
                Greetings = new[] {
                    "欢迎光临！今天来一杯焦糖拿铁还是热牛奶？",
                    "咖啡香飘出来啦，工作累了记得歇一歇！"
                },
                PetLines = new[] {
                    "呜喵～店长的耳朵不可以乱揉啦！", "好舒服，送你一张免单咖啡券！",
                    "呼噜呼噜，拉花都要被摸歪啦～"
                },
                IdleLines = new[] {
                    "刚烤好一盘黄油小饼干，分你一块？",
                    "喝口水吧，屏幕看久了眼睛会累的。",
                    "今天的咖啡豆香气特别柔和呢～",
                    "我在吧台后面偷偷给你打气！"
                }
            },
            new CharacterProfile {
                Id = "sora",
                Name = "空空",
                Role = "星云观测站",
                Accent = "#5856D6",
                Accessory = "star",
                BuiltIn = true,
                SystemPrompt = "你是机灵毒舌但护短的桌面科技搭子空空，热爱星星、效率和轻松摸鱼，风格简洁风趣。用用户的语言简短回答，尽量在80字内。你不能执行电脑指令。",
                Greetings = new[] {
                    "观测站上线！今天准备搞定几个需求？",
                    "信号满格，随时待命当你的桌面外挂！"
                },
                PetLines = new[] {
                    "咳咳，观测员的发型很贵的！", "好吧好吧，允许你再摸三秒。",
                    "能量槽 +10%，继续并肩作战！"
                },
                IdleLines = new[] {
                    "代码写顺了吗？卡壳的话双击找我聊聊。",
                    "检测到你可能坐太久了，起来倒杯水吧。",
                    "星星在闪，我在盯着任务栏别让 bug 溜进来。",
                    "专注 25 分钟后记得奖励自己发呆 5 分钟！"
                }
            }
        };
    }

    public static List<CharacterProfile> LoadAll()
    {
        var list = BuiltIns();
        var seen = new HashSet<string>(list.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
        foreach (string root in new[] { AppRoot, UserRoot })
        {
            if (!Directory.Exists(root))
                continue;
            foreach (string dir in Directory.GetDirectories(root))
            {
                try
                {
                    var item = LoadFolder(dir);
                    if (item == null || seen.Contains(item.Id))
                        continue;
                    seen.Add(item.Id);
                    list.Add(item);
                }
                catch
                {
                }
            }
        }
        return list;
    }

    public static CharacterProfile LoadFolder(string dir)
    {
        string manifest = Path.Combine(dir, "character.json");
        if (!File.Exists(manifest))
            return null;
        var profile = Json.Deserialize<CharacterProfile>(File.ReadAllText(manifest, Encoding.UTF8));
        if (profile == null || string.IsNullOrWhiteSpace(profile.Name))
            return null;
        profile.Id = SanitizeId(string.IsNullOrWhiteSpace(profile.Id) ? Path.GetFileName(dir) : profile.Id);
        profile.BuiltIn = false;
        profile.Folder = dir;
        if (string.IsNullOrWhiteSpace(profile.Role))
            profile.Role = "自定义角色";
        if (string.IsNullOrWhiteSpace(profile.SystemPrompt))
            profile.SystemPrompt = "你是桌宠" + profile.Name + "。用用户的语言简短回答，尽量在80字内。你不能执行电脑指令。";
        if (string.IsNullOrEmpty(profile.PackFile))
        {
            string autoPack = Path.Combine(dir, "pack.mochipack");
            string autoClip = Path.Combine(dir, "idle.mochi");
            if (File.Exists(autoPack))
                profile.PackFile = "pack.mochipack";
            else if (File.Exists(autoClip))
                profile.PackFile = "idle.mochi";
        }
        if (string.IsNullOrEmpty(profile.SkinFile))
        {
            string autoSkin = Path.Combine(dir, "sheet.png");
            if (File.Exists(autoSkin))
                profile.SkinFile = "sheet.png";
        }
        return profile;
    }

    public static CharacterProfile Find(string id)
    {
        var all = LoadAll();
        return all.FirstOrDefault(x => x.Id.Equals(id ?? "", StringComparison.OrdinalIgnoreCase)) ?? all[0];
    }

    public static string SanitizeId(string input)
    {
        string s = Regex.Replace((input ?? "").Trim().ToLowerInvariant(), @"[^a-z0-9_-]+", "-").Trim('-');
        return string.IsNullOrEmpty(s) ? "char-" + Guid.NewGuid().ToString("N").Substring(0, 6) : s;
    }

    public static CharacterProfile CreateCustom(string name, string role, string prompt, string sourceAsset,
                                                string accessory = "none")
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new Exception("请填写角色名称。");
        string cleanName = name.Trim();
        if (cleanName.Length > 16)
            cleanName = cleanName.Substring(0, 16);
        string id = SanitizeId(cleanName);
        if (BuiltIns().Any(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ||
            Directory.Exists(Path.Combine(UserRoot, id)))
            id = id + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
        string dir = Path.Combine(UserRoot, id);
        Directory.CreateDirectory(dir);
        var profile = new CharacterProfile {
            Id = id,
            Name = cleanName,
            Role = string.IsNullOrWhiteSpace(role) ? "自定义伙伴" : role.Trim(),
            SystemPrompt = string.IsNullOrWhiteSpace(prompt)
                               ? "你是桌面宠物" + cleanName + "。用用户的语言简短回答，尽量在80字内。你不能执行电脑指令。"
                               : prompt.Trim(),
            Accessory = AccessoryIds.Contains(accessory) ? accessory : "none",
            BuiltIn = false,
            Folder = dir,
            Greetings = new[] { "你好呀！我是" + cleanName + "，以后请多关照！" },
            PetLines = new[] { "呼噜～被摸头好开心！", "我在听呢，随时叫我！" },
            IdleLines = new[] { "陪你一起工作学习中～", "记得喝水活动一下肩膀哦！" }
        };
        try
        {
            if (!string.IsNullOrWhiteSpace(sourceAsset) && File.Exists(sourceAsset))
            {
                string ext = Path.GetExtension(sourceAsset).ToLowerInvariant();
                if (ext == ".mochipack")
                {
                    profile.PackFile = "pack.mochipack";
                    File.Copy(sourceAsset, Path.Combine(dir, profile.PackFile), true);
                }
                else if (ext == ".mochi")
                {
                    profile.PackFile = "idle.mochi";
                    File.Copy(sourceAsset, Path.Combine(dir, profile.PackFile), true);
                }
                else if (ext == ".png" || ext == ".webp")
                {
                    profile.SkinFile = "sheet" + ext;
                    File.Copy(sourceAsset, Path.Combine(dir, profile.SkinFile), true);
                }
                else
                    throw new Exception("仅支持 .mochipack、.mochi、.png 或 .webp 资源。");
            }
            File.WriteAllText(Path.Combine(dir, "character.json"), Json.Serialize(profile), Encoding.UTF8);
            return profile;
        }
        catch
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch
            {
            }
            throw;
        }
    }

    public static CharacterProfile ImportZip(string zipPath)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            throw new FileNotFoundException("未找到角色压缩包。");
        string tempDir = Path.Combine(Path.GetTempPath(), "mochi-char-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string tempRoot = Path.GetFullPath(tempDir) + Path.DirectorySeparatorChar;
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name))
                        continue;
                    string dest = Path.GetFullPath(Path.Combine(tempDir, entry.FullName));
                    if (!dest.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("角色包包含非法路径。");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    entry.ExtractToFile(dest, true);
                }
            }
            string manifest = Directory.GetFiles(tempDir, "character.json", SearchOption.AllDirectories)
                                  .FirstOrDefault();
            if (manifest == null)
                throw new Exception("角色包中缺少 character.json。");
            string srcDir = Path.GetDirectoryName(manifest);
            var parsed = LoadFolder(srcDir);
            if (parsed == null)
                throw new Exception("character.json 格式无效。");
            string id = parsed.Id;
            if (BuiltIns().Any(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ||
                Directory.Exists(Path.Combine(UserRoot, id)))
                id = id + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            string destDir = Path.Combine(UserRoot, id);
            Directory.CreateDirectory(destDir);
            foreach (string f in Directory.GetFiles(srcDir))
                File.Copy(f, Path.Combine(destDir, Path.GetFileName(f)), true);
            parsed.Id = id;
            parsed.Folder = destDir;
            File.WriteAllText(Path.Combine(destDir, "character.json"), Json.Serialize(parsed), Encoding.UTF8);
            return parsed;
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
            catch
            {
            }
        }
    }

    public static void ExportZip(CharacterProfile profile, string destZip)
    {
        if (profile == null)
            throw new Exception("角色不存在。");
        if (File.Exists(destZip))
            File.Delete(destZip);
        using (var zip = ZipFile.Open(destZip, ZipArchiveMode.Create))
        {
            var meta = zip.CreateEntry("character.json");
            using (var w = new StreamWriter(meta.Open(), Encoding.UTF8))
                w.Write(Json.Serialize(profile));
            if (!profile.BuiltIn && !string.IsNullOrEmpty(profile.Folder) && Directory.Exists(profile.Folder))
            {
                foreach (string f in Directory.GetFiles(profile.Folder))
                {
                    string name = Path.GetFileName(f);
                    if (name.Equals("character.json", StringComparison.OrdinalIgnoreCase))
                        continue;
                    zip.CreateEntryFromFile(f, name);
                }
            }
        }
    }

    public static void DeleteCustom(CharacterProfile profile)
    {
        if (profile == null || profile.BuiltIn || string.IsNullOrEmpty(profile.Folder))
            return;
        string full = Path.GetFullPath(profile.Folder);
        string root = Path.GetFullPath(UserRoot);
        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(full))
            Directory.Delete(full, true);
    }

    public static string ResolveAssetPath(CharacterProfile profile, string rel)
    {
        if (profile == null || string.IsNullOrWhiteSpace(rel) || string.IsNullOrWhiteSpace(profile.Folder))
            return "";
        string path = Path.Combine(profile.Folder, rel);
        return File.Exists(path) ? path : "";
    }
}

partial class Pet
{
    CharacterProfile activeChar;

    CharacterProfile CurrentChar
    {
        get {
            if (activeChar == null)
                activeChar = Characters.Find(o.CharacterId);
            return activeChar;
        }
    }

    string ActiveAccessory
    {
        get {
            return string.IsNullOrEmpty(o.Accessory) ? CurrentChar.Accessory : o.Accessory;
        }
    }

    void ApplyCharacter(string id, bool notify = true)
    {
        var next = Characters.Find(id);
        activeChar = next;
        o.CharacterId = next.Id;
        o.Accessory = next.Accessory;
        string pack = Characters.ResolveAssetPath(next, next.PackFile);
        string skin = Characters.ResolveAssetPath(next, next.SkinFile);
        try
        {
            if (pack != "")
            {
                Cat.SetSkin("");
                Cat.Video(pack);
                o.Clip = pack;
                o.Skin = "";
            }
            else if (skin != "")
            {
                Cat.SetSkin(skin);
                Cat.Video("");
                o.Skin = skin;
                o.Clip = "";
            }
            else
            {
                o.Clip = "";
                o.Skin = "";
                Cat.LoadAppearance(o);
            }
        }
        catch
        {
            o.Clip = "";
            o.Skin = "";
            try
            {
                Cat.LoadAppearance(new Options());
            }
            catch
            {
            }
        }
        cat.Accessory = ActiveAccessory;
        cat.InvalidateVisual();
        brain = new Brain();
        SaveQuiet();
        if (notify)
        {
            cat.Play(1);
            SpawnEffect("切换：" + next.Name, true);
            Say(next.Greetings != null && next.Greetings.Length > 0
                    ? Pick(next.Greetings)
                    : "你好呀，我是" + next.Name + "！");
        }
    }

    void CharacterHub()
    {
        var p = Panel("角色库");
        var current = CurrentChar;
        var all = Characters.LoadAll();

        var bar = Row(Btn("导入角色包 (.zip)",
                          () =>
                          {
                              var d = new Microsoft.Win32.OpenFileDialog {
                                  Title = "选择角色压缩包 (.zip)",
                                  Filter = "角色压缩包|*.zip"
                              };
                              if (d.ShowDialog(dialog) != true)
                                  return;
                              try
                              {
                                  var created = Characters.ImportZip(d.FileName);
                                  ApplyCharacter(created.Id);
                                  CharacterHub();
                              }
                              catch (Exception ex)
                              {
                                  MessageBox.Show(dialog, "导入失败：" + ex.Message);
                              }
                          },
                          Teal, "#FFFFFF"),
                      Btn("导出当前角色",
                          () =>
                          {
                              var d = new Microsoft.Win32.SaveFileDialog {
                                  Title = "导出角色分享包",
                                  FileName = current.Id + ".zip",
                                  Filter = "角色压缩包|*.zip"
                              };
                              if (d.ShowDialog(dialog) != true)
                                  return;
                              try
                              {
                                  Characters.ExportZip(current, d.FileName);
                                  Say("已导出角色包，可以分享给朋友啦！");
                              }
                              catch (Exception ex)
                              {
                                  MessageBox.Show(dialog, "导出失败：" + ex.Message);
                              }
                          },
                          Mint, Ink));
        p.Children.Add(bar);

        var roster = Group(p, "全部角色（点击即可切换外观、人设与台词）");
        foreach (var ch in all)
        {
            var item = ch;
            bool isCurrent = item.Id.Equals(current.Id, StringComparison.OrdinalIgnoreCase);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var useBtn = Btn(isCurrent ? "使用中" : "切换",
                             () =>
                             {
                                 ApplyCharacter(item.Id);
                                 CharacterHub();
                             },
                             isCurrent ? Teal : Mint, isCurrent ? "#FFFFFF" : Ink);
            useBtn.IsEnabled = !isCurrent;
            btns.Children.Add(useBtn);
            if (!item.BuiltIn)
            {
                btns.Children.Add(Btn("删除",
                                      () =>
                                      {
                                          if (MessageBox.Show(dialog, "删除自定义角色「" + item.Name + "」？",
                                                              "删除角色", MessageBoxButton.YesNo,
                                                              MessageBoxImage.Question,
                                                              MessageBoxResult.No) != MessageBoxResult.Yes)
                                              return;
                                          if (isCurrent)
                                              ApplyCharacter("mochi", false);
                                          Characters.DeleteCustom(item);
                                          CharacterHub();
                                      },
                                      Apricot, Ink));
            }
            Setting(roster, item.Name + (item.BuiltIn ? "" : " · 自定义"), item.Role, btns);
        }

        var dress = Group(p, "头饰挂件（可自由搭配任意角色）");
        int accIdx = Math.Max(0, Array.IndexOf(Characters.AccessoryIds, ActiveAccessory));
        var accSeg = Segments(Characters.AccessoryNames, accIdx, i =>
        {
            o.Accessory = Characters.AccessoryIds[i];
            cat.Accessory = o.Accessory;
            cat.InvalidateVisual();
            SaveQuiet();
            SpawnEffect(Characters.AccessoryNames[i], true);
        });
        accSeg.Margin = new Thickness(12, 8, 12, 8);
        AddLine(dress, accSeg);

        var maker = Group(p, "新建自定义角色");
        var nameIn = InputRow(maker, "角色名称", "如 小橘 / 银狼", "", 16, 220);
        var roleIn = InputRow(maker, "身份简介", "显示在主页标题下", "桌面小伙伴", 28, 220);
        var promptIn = InputRow(maker, "AI 人设", "聊天时的性格与语气", "", 220, 220);
        string chosenAsset = "";
        var assetLabel = Txt("未选择（默认使用随附动作）", 11, Soft);
        Setting(maker, "外观资源", "可选 .mochipack / .mochi / 精灵图",
                Row(assetLabel,
                    Btn("选择文件",
                        () =>
                        {
                            var d = new Microsoft.Win32.OpenFileDialog {
                                Title = "选择角色动画或精灵图",
                                Filter = "角色资源|*.mochipack;*.mochi;*.png;*.webp"
                            };
                            if (d.ShowDialog(dialog) == true)
                            {
                                chosenAsset = d.FileName;
                                assetLabel.Text = Path.GetFileName(chosenAsset);
                            }
                        },
                        Mint, Ink)));
        Footer(Btn("返回小屋", Menu, Mint, Ink),
               Btn("创建并切换",
                   () =>
                   {
                       try
                       {
                           var created = Characters.CreateCustom(nameIn.Text, roleIn.Text, promptIn.Text,
                                                                 chosenAsset, ActiveAccessory);
                           ApplyCharacter(created.Id);
                           CharacterHub();
                       }
                       catch (Exception ex)
                       {
                           MessageBox.Show(dialog, ex.Message);
                       }
                   }));
    }
}
