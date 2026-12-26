using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
partial class Pet
{
    static Image Art(int n, int size)
    {
        var i = new Image { Source = Cat.Frame(n), Width = size, Height = size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
        return i;
    }
    static StackPanel Row(params UIElement[] elements)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var e in elements)
            row.Children.Add(e);
        return row;
    }
    void Label(StackPanel p, string title)
    {
        var v = Txt(title, 12, Soft);
        v.Margin = new Thickness(0, 10, 0, 6);
        p.Children.Add(v);
    }
    TextBox Field(StackPanel p, string title, string value, int limit = 512)
    {
        if (title != "")
            Label(p, title);
        var t = Edit(value, limit);
        p.Children.Add(t);
        return t;
    }
    void ButtonFor(StackPanel p, string title, Action a, bool enter = false)
    {
        var b = Btn(title, a, enter ? Teal : Mint, enter ? "#FFFFFF" : Ink);
        b.IsDefault = enter;
        p.Children.Add(b);
    }
    void Menu()
    {
        var p = Panel("我的桌宠");
        var hero = new Grid { Height = 138 };
        var back = Group(p, "");
        var star = LineIcon("spark", Soft);
        star.HorizontalAlignment = HorizontalAlignment.Right;
        star.Margin = new Thickness(0, 16, 16, 0);
        star.VerticalAlignment = VerticalAlignment.Top;
        hero.Children.Add(star);
        AddLine(back, hero);
        var preview = new Cat { LayoutTransform = new ScaleTransform(.78, .78), Accessory = ActiveAccessory };
        preview.Play(1);
        preview.HorizontalAlignment = HorizontalAlignment.Left;
        preview.Margin = new Thickness(24, 0, 0, 0);
        hero.Children.Add(preview);
        var info = Bond.Evaluate(o.Love);
        var ch = CurrentChar;
        var words = new StackPanel { Margin = new Thickness(184, 0, 16, 0),
                                     VerticalAlignment = VerticalAlignment.Center };
        hero.Children.Add(words);
        words.Children.Add(Txt(ch.Role + "    /    " + info.Title, 11, Soft, true));
        var name = Txt(ch.Name, 28, Ink, true);
        name.Margin = new Thickness(0, 4, 0, 4);
        words.Children.Add(name);
        words.Children.Add(Txt(Focusing     ? "专注中，我替你守着时间。"
                               : Unread > 0 ? "有 " + Unread + " 封来信等你拆开。"
                               : o.SimpleMode ? "小鱼干 " + o.Fish + " 条  ·  " + Bond.MoodText(o)
                                              : "心情 " + o.Mood + "  ·  饱腹 " + o.Hunger + "  ·  小鱼干 " + o.Fish,
                               13, Soft));
        var love = Txt("亲密度  " + o.Love + "     ·     Lv. " + info.Level + "   (" + info.Current + "/" +
                       info.Need + ")", 12, Ink, true);
        love.Margin = new Thickness(0, 11, 0, 6);
        words.Children.Add(love);
        var bar = Box(null, "@Rail", 4);
        bar.Height = 4;
        bar.Width = 202;
        bar.HorizontalAlignment = HorizontalAlignment.Left;
        var fill = Box(null, Teal, 4);
        fill.Width = Math.Max(10, Math.Min(202, 202.0 * info.Current / info.Need));
        fill.HorizontalAlignment = HorizontalAlignment.Left;
        bar.Child = fill;
        words.Children.Add(bar);
        var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 0) };
        string[] labels = { "摸摸头", "喂小鱼", "追鼠标", "打个盹" };
        Action[] actions = { () => HandleHit(HitZone.Head), Feed, Chase,
                             () =>
                             {
                                 cat.Play(5);
                                 Say("就眯一小会儿……");
                             } };
        for (int i = 0; i < 4; i++)
        {
            var a = actions[i];
            var b = Btn("",
                        () =>
                        {
                            dialog.Close();
                            a();
                        },
                        "Transparent");
            b.Padding = new Thickness(0);
            b.Margin = new Thickness(0);
            b.Height = 46;
            var tile = new StackPanel { Orientation = Orientation.Horizontal };
            var glyph = new[] { "spark", "fish", "cursor", "moon" }[i];
            tile.Children.Add(LineIcon(glyph, Ink));
            var label = Txt(labels[i], 13, Ink);
            tile.Children.Add(label);
            b.Content = tile;
            tiles.Children.Add(b);
        }
        AddLine(back, tiles);
        var snacks = new UniformGrid { Columns = 3, Margin = new Thickness(8, 4, 0, 4) };
        snacks.Children.Add(Btn("鲷鱼烧 · 1鱼",
                                () =>
                                {
                                    dialog.Close();
                                    FeedSnack("鲷鱼烧", 1, 22, 10, 3, "热乎乎的红豆鲷鱼烧！超满足！", 7);
                                },
                                Mint, Ink));
        snacks.Children.Add(Btn("热牛奶 · 2鱼",
                                () =>
                                {
                                    dialog.Close();
                                    FeedSnack("热牛奶", 2, 14, 18, 4, "咕嘟咕嘟喝完热牛奶，嘴角沾上白胡子啦～", 7);
                                },
                                Mint, Ink));
        snacks.Children.Add(Btn("猫薄荷 · 3鱼",
                                () =>
                                {
                                    dialog.Close();
                                    FeedSnack("猫薄荷", 3, 8, 28, 6, "哇啊——开心到原地转圈圈！", 2);
                                },
                                Apricot, Ink));
        var pantry = Group(p, "小卖部 · 持有 " + o.Fish + " 条小鱼干");
        AddLine(pantry, snacks);
        var controls = new UniformGrid { Columns = Cat.ClipCount > 0 ? 3 : 2 };
        controls.Children.Add(Btn("聊一聊", Chat, Teal, "#FFFFFF", "\uE8F2"));
        controls.Children.Add(Btn("AI 看壁纸",
                                  () =>
                                  {
                                      dialog.Close();
                                      Wallpaper(true);
                                  },
                                  Mint, Ink, "\uE91B"));
        if (Cat.ClipCount > 0)
            controls.Children.Add(Btn("动作预览", Gallery, Apricot, Ink, "\uE768"));
        var size = new Slider { Minimum = 70,
                                Maximum = 125,
                                Width = 204,
                                Value = o.Size,
                                VerticalAlignment = VerticalAlignment.Center,
                                TickFrequency = 5,
                                IsSnapToTickEnabled = true };
        var percent = Txt(o.Size + "%", 12, Soft);
        size.ValueChanged += (s, e) =>
        {
            o.Size = (int)size.Value;
            percent.Text = o.Size + "%";
            ScalePet();
        };
        OnLeave(() =>
        {
            preview.Stop();
            SaveQuiet();
        });
        var play = Btn("接星星", Game, Apricot, Ink, "\uE735");
        percent.Width = 48;
        percent.TextAlignment = TextAlignment.Right;
        percent.FontFamily = new FontFamily("Consolas");
        var line = Row(size, percent);
        var display = Group(p, "外观与缩放");
        var theme = Segments(new[] { "跟随系统", "浅色", "深色" }, o.Theme,
                             i =>
                             {
                                 if (o.Theme == i)
                                     return;
                                 previousTheme = o.Theme;
                                 o.Theme = i;
                                 Menu();
                             },
                             previousTheme);
        previousTheme = -1;
        theme.Width = 252;
        Setting(display, "界面外观", "仅应用于团子小屋", theme);
        Setting(display, "桌宠大小", "拖动滑块实时调整", line);
        var quick = Group(p, "快捷操作");
        controls.Columns = Cat.ClipCount > 0 ? 4 : 3;
        controls.Children.Add(play);
        controls.Margin = new Thickness(8, 4, 0, 4);
        foreach (Button bt in controls.Children)
        {
            bt.Padding = new Thickness(4, 5, 4, 5);
        }
        AddLine(quick, controls);
    }
    int previousTheme = -1;
    void ScalePet()
    {
        cat.LayoutTransform = new ScaleTransform(o.Size / 100.0, o.Size / 100.0);
        card.Margin = new Thickness(0, 0, 0, 176 * o.Size / 100.0 + 5);
        UpdateQuickBarMargin();
    }
    void SaveQuiet()
    {
        try
        {
            o.Save();
        }
        catch
        {
            Say("设置暂时无法保存。");
        }
    }
    List<string> history = new List<string>();
    void Settings()
    {
        Config(false);
    }
    void Config(bool social)
    {
        var p = Panel("偏好设置");
        PreferencesTabs(p, social ? 2 : 0);
        var v = (Options) new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Options>(
            new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(o));
        Action read;
        TextBox repoIn = null;
        if (social)
        {
            var code = Friends.Code(o);
            var records =
                o.Contacts.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var copy = Btn("复制我的好友码",
                           () =>
                           {
                               try
                               {
                                   Clipboard.SetText(code);
                                   Say("好友码已复制，发给你信任的人吧。");
                               }
                               catch
                               {
                                   MessageBox.Show(dialog, code, "我的好友码");
                               }
                           },
                           Apricot, Ink);
            var access = Group(p, "跨网通信");
            Setting(access, "一键短口令互加", "免服务器，发 8 位邀请码给好友即可自动配对",
                    Row(Btn("邀请好友", InviteFriend, Teal, "#FFFFFF"),
                        Btn("输入邀请码", JoinFriend, Mint, Ink)));
            var top = Row(copy, Btn("返回信箱", Inbox, Mint, Ink));
            Setting(access, "我的好友码（手动模式）", "需要手动交换公钥时使用", top);
            var relay = InputRow(access, "中继地址", "默认 https://ntfy.sh 免服务器中继", o.Relay);
            var pair = Group(p, "联系人");
            var note = InputRow(pair, "好友备注", null, "", 18);
            var codeIn = InputRow(pair, "对方好友码", null, "", 256);
            var keep = Toggle(null, "加密保存最近 200 条消息和未读状态", o.KeepMail);
            Setting(pair, "本机加密保存", "保留最近 200 条消息和未读状态", keep);
            var currentHost = new StackPanel { Margin = new Thickness(0, 16, 0, 0),
                                               Visibility = Visibility.Collapsed };
            p.Children.Add(currentHost);
            Action draw = null;
            draw = () =>
            {
                currentHost.Children.Clear();
                if (records.Count == 0)
                {
                    currentHost.Visibility = Visibility.Collapsed;
                    return;
                }
                currentHost.Visibility = Visibility.Visible;
                var listGroup = Group(currentHost, "已添加联系人");
                foreach (var rec in records)
                {
                    string n = rec.Split(' ')[0];
                    string entry = rec;
                    Setting(listGroup, n, null,
                            Row(Btn("编辑",
                                    () =>
                                    {
                                        if (note.Text != "" || codeIn.Text != "")
                                        {
                                            MessageBox.Show(dialog, "请先保存或清空输入框。");
                                            return;
                                        }
                                        note.Text = n;
                                        codeIn.Text = entry.Substring(n.Length).Trim();
                                        records.Remove(entry);
                                        draw();
                                        note.Focus();
                                    },
                                    Mint, Ink),
                                Btn("移除",
                                    () =>
                                    {
                                        if (MessageBox.Show(dialog, "保存后移除「" + n + "」？", "移除联系人",
                                                            MessageBoxButton.YesNo, MessageBoxImage.Question,
                                                            MessageBoxResult.No) == MessageBoxResult.Yes)
                                        {
                                            records.Remove(entry);
                                            draw();
                                        }
                                    },
                                    Apricot, Ink)));
                }
            };
            draw();
            var lan = new StackPanel();
            var network = Group(lan, "");
            var lanOn = Toggle(null, "自动发现同一局域网下的在线团子", o.LanDiscover);
            Setting(network, "免配置局域网发现", "打开信箱即可看到附近在线桌宠", lanOn);
            var name = InputRow(network, "局域网昵称", null, o.Name, 16);
            var roomCode = InputRow(network, "私密房间码", "留空使用默认局域网频道", o.Room, 64);
            Setting(network, "同网设备使用相同房间码", null,
                    Btn("生成随机房间码", () => roomCode.Text = Room.Token(), Mint, Ink));
            var lanDetails = new Expander { Header = "局域网发现与房间码", Content = lan,
                                            Margin = new Thickness(0, 8, 0, 0) };
            p.Children.Add(lanDetails);
            read = () =>
            {
                var saved = records.ToList();
                string alias = note.Text.Trim(), peer = codeIn.Text.Trim();
                if (alias != "" || peer != "")
                {
                    if (alias == "" || alias.Any(char.IsWhiteSpace) || peer == "")
                        throw new Exception("请填写不含空格的好友备注和对方的好友码。");
                    if (peer == code)
                        throw new Exception("不能把自己添加为好友。");
                    saved.Add(alias + " " + peer);
                }
                v.KeepMail = keep.IsChecked == true;
                v.LanDiscover = lanOn.IsChecked == true;
                v.Name = name.Text.Trim();
                v.Room = roomCode.Text.Trim();
                v.Contacts = string.Join("\n", saved);
                v.Relay = relay.Text.Trim();
            };
        }
        else
        {
            var server = Group(p, "AI 对话");
            var url = InputRow(server, "接口地址", "兼容 OpenAI 接口", o.Url, 512, 272);
            var model = InputRow(server, "模型名称", "使用服务商提供的模型 ID", o.Model, 100, 272);
            var key = new PasswordBox { Password = o.Key, Width = 272 };
            Setting(server, "API Key", "当前账户 DPAPI 加密保存", key);
            read = () =>
            {
                v.Url = url.Text.Trim();
                v.Model = model.Text.Trim();
                v.Key = key.Password.Trim();
                if (repoIn != null)
                {
                    string rawRepo = repoIn.Text.Trim();
                    if (rawRepo != "")
                    {
                        string norm = Updater.NormalizeRepo(rawRepo);
                        if (norm == "")
                            throw new Exception("GitHub 仓库格式应为 用户名/仓库名 或完整 GitHub 地址。");
                        v.UpdateRepo = norm;
                    }
                    else
                        v.UpdateRepo = "";
                }
            };
        }
        var save =
            Btn("保存设置",
                () =>
                {
                    try
                    {
                        read();
                        if (v.Name == "" || v.Model == "" || v.Room != "" && v.Room.Length < 16)
                            throw new Exception("请填写昵称和模型，房间码至少16位");
                        if (v.Contacts != "" && v.Relay == "")
                            v.Relay = Friends.DefaultRelay;
                        var endpoint = v.Endpoint();
                        if (v.Key != "" && v.Key == o.Key && endpoint.Authority != o.Endpoint().Authority &&
                            MessageBox.Show(dialog, "继续将原 API Key 用于 " + endpoint.Authority + "？",
                                            "接口已变更", MessageBoxButton.YesNo, MessageBoxImage.Question,
                                            MessageBoxResult.No) != MessageBoxResult.Yes)
                            return;
                        using (var test = new Friends(v))
                        {
                        }
                        if (v.Room != o.Room)
                            v.LanId = Room.Token();
                        if (o.KeepMail && !v.KeepMail && System.IO.File.Exists(MailPath))
                        {
                            if (MessageBox.Show(dialog, "关闭保存并删除已保存的本机聊天记录？", "消息记录",
                                                MessageBoxButton.YesNo, MessageBoxImage.Question,
                                                MessageBoxResult.No) != MessageBoxResult.Yes)
                                return;
                            System.IO.File.Delete(MailPath);
                        }
                        v.Alarms = o.Alarms;
                        v.Love = o.Love;
                        v.Mood = o.Mood;
                        v.Hunger = o.Hunger;
                        v.Fish = o.Fish;
                        v.LastCheckIn = o.LastCheckIn;
                        v.CharacterId = o.CharacterId;
                        v.Accessory = o.Accessory;
                        v.ControlVision = o.ControlVision;
                        v.ControlConfirmEveryStep = o.ControlConfirmEveryStep;
                        v.Save();
                        o = v;
                        SaveLetters();
                        if (!social)
                        {
                            brain = new Brain();
                            history.Clear();
                        }
                        dialog.Close();
                        if (social)
                        {
                            Connect();
                            Inbox();
                        }
                        Say("保存好啦！");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(dialog, ex.Message);
                    }
                });
        save.IsDefault = true;
        Footer(save);
        if (!social)
        {
            var assets = Group(p, "动画与外观");
            Setting(assets, "桌宠资源",
                    Cat.ClipCount > 0 ? "已加载 " + Cat.ClipCount + " 个视频动作" : "使用精灵图或视频动画",
                    Row(Btn("导入精灵图", ChooseSkin, Mint, Ink), Btn("导入动画", ImportClip, Mint, Ink)));
            var updates = Group(p, "应用更新");
            repoIn = InputRow(updates, "GitHub 仓库", "格式：用户名/仓库名",
                              Updater.ResolveRepo(o), 120, 272);
            Setting(updates, "当前版本  v" + Updater.AppVersion, "点击直接检查并下载新版安装包",
                    Row(Btn("检查并更新",
                            () =>
                            {
                                string typed = repoIn.Text.Trim();
                                if (typed != "")
                                {
                                    string norm = Updater.NormalizeRepo(typed);
                                    if (norm == "")
                                    {
                                        MessageBox.Show(dialog, "GitHub 仓库格式应为 用户名/仓库名。");
                                        return;
                                    }
                                    if (o.UpdateRepo != norm)
                                    {
                                        o.UpdateRepo = norm;
                                        SaveQuiet();
                                    }
                                }
                                CheckForUpdates();
                            },
                            Teal, "#FFFFFF"),
                        Btn("打开发布页",
                            () =>
                            {
                                string targetRepo = Updater.NormalizeRepo(repoIn.Text.Trim());
                                if (targetRepo == "")
                                    targetRepo = Updater.ResolveRepo(o);
                                string urlPage = Updater.ReleasesPageUrl(targetRepo);
                                if (urlPage == "")
                                {
                                    MessageBox.Show(dialog, "请先填写 GitHub 仓库（用户名/仓库名）。");
                                    return;
                                }
                                Shell(urlPage);
                            },
                            Mint, Ink)));
            var reset = Btn("恢复团子",
                            () =>
                            {
                                try
                                {
                                    Cat.LoadAppearance(new Options());
                                }
                                catch
                                {
                                    MessageBox.Show(dialog, "随附的动作包无法读取，请重新解压。");
                                    return;
                                }
                                o.Clip = "";
                                o.Skin = "";
                                o.CharacterId = "mochi";
                                o.Accessory = "none";
                                activeChar = Characters.Find("mochi");
                                cat.Accessory = "none";
                                cat.Play(3);
                                SaveQuiet();
                                Settings();
                            },
                            Apricot, Ink);
            FooterReset(reset, save);
        }
    }
    void Chat()
    {
        var p = Panel("聊天");
        var greeting = Box(
            Row(Art(4, 85), Txt("想聊点什么？我听着呢。\n也可以说「打开文档，然后打开记事本」。", 13, Ink)),
            Mint, 16, 8);
        if (history.Count == 0)
            p.Children.Add(greeting);
        var log = new StackPanel();
        Action<string> message = line =>
        {
            bool mine = line.StartsWith("我    ");
            var body = Box(Txt(line.Substring(mine ? 5 : 6), 14, mine ? "#FFFFFF" : Ink), mine ? Teal : Mint,
                           14, 11);
            body.MaxWidth = 362;
            body.Margin = new Thickness(0, 2, 4, 6);
            body.HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            log.Children.Add(body);
            if (log.Children.Count > 12)
                log.Children.RemoveAt(0);
        };
        foreach (var line in history)
            message(line);
        var scroll = new ScrollViewer { Content = log, Height = history.Count == 0 ? 0 : 147,
                                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        p.Children.Add(scroll);
        scroll.ScrollToEnd();
        var t = Field(p, "写给团子", "", 800);
        t.MinHeight = 43;
        t.TextWrapping = TextWrapping.Wrap;
        t.MaxHeight = 78;
        t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        t.Focus();
        var w = dialog;
        int token = pageSeq;
        Action send = async () =>
        {
            var q = t.Text.Trim();
            if (q == "" || busy)
                return;
            if (Plan(q))
            {
                if (pageSeq == token && dialog == w)
                    w.Close();
                return;
            }
            if (o.Key == "" && o.Endpoint().Host == "api.openai.com")
            {
                Settings();
                Say("先填好 AI 密钥吧！");
                return;
            }
            t.Clear();
            p.Children.Remove(greeting);
            scroll.Height = 147;
            StopReading();
            busy = true;
            cat.Stay(3);
            history.Add("我    " + q);
            message("我    " + q);
            scroll.ScrollToEnd();
            var thinking = Txt("团子正在思考…", 13, Soft);
            log.Children.Add(thinking);
            var current = brain;
            string answer;
            try
            {
                answer = await current.Ask(o, q, null, CurrentChar.SystemPrompt);
            }
            catch
            {
                answer = "连接未成功，请检查接口和模型。";
            }
            busy = false;
            cat.Stay(0);
            if (current != brain)
                return;
            history.Add("团子    " + answer);
            while (history.Count > 12)
                history.RemoveAt(0);
            log.Children.Remove(thinking);
            message("团子    " + answer);
            scroll.ScrollToEnd();
            Say(answer);
            if (!Quiet && pageSeq == token)
                ReadReply(answer);
            cat.Play(1);
        };
        var button = Btn("发送", send);
        button.IsDefault = true;
        button.Width = 95;
        var controls =
            Row(button, Btn("AI 控电脑", () => StartDesktopAgent(t.Text), Mint, Ink),
                Btn("电脑操作", Tools, Mint, Ink));
        p.Children.Add(controls);
        if (o.ReadAloud)
            controls.Children.Add(Btn("停止朗读", StopReading, Apricot, Ink));
        var audio = new StackPanel();
        Label(p, "语音输入");
        p.Children.Add(audio);
        SpeechButtons(audio, t);
    }
}
partial class Pet
{
    void ChooseSkin()
    {
        var choose = new Microsoft.Win32.OpenFileDialog { Title = "选择已解压的 8×9 或 8×11 精灵图",
                                                          Filter = "桌宠精灵图|*.png;*.webp" };
        if (choose.ShowDialog(dialog) != true)
            return;
        try
        {
            Cat.SetSkin(choose.FileName);
            Cat.Video("");
            o.Clip = "";
            o.Skin = choose.FileName;
            SaveQuiet();
            cat.Play(3);
            Settings();
        }
        catch
        {
            MessageBox.Show(
                dialog, "需要 1536×1872 或 1536×2288 的本地透明精灵图。WebP 需要系统解码器，也可使用 PNG。");
        }
    }
    void Game()
    {
        var p = Panel("接星星");
        var status = Txt("移动鼠标，用团子接住从天上掉下来的星星。", 14, Ink, true);
        p.Children.Add(status);
        var scene = new Canvas { Height = 336, ClipToBounds = true, Background = Brush("#214852"),
                                 Margin = new Thickness(0, 10, 0, 6) };
        p.Children.Add(scene);
        for (int n = 0; n < 32; n++)
        {
            var dot = Txt("·", rnd.Next(10, 24), "#7EAAA8");
            Canvas.SetLeft(dot, rnd.Next(445));
            Canvas.SetTop(dot, rnd.Next(310));
            scene.Children.Add(dot);
        }
        var avatar = Art(2, 76);
        scene.Children.Add(avatar);
        Canvas.SetTop(avatar, 258);
        Canvas.SetLeft(avatar, 180);
        var star = Txt("★", 30, "#FFD377");
        scene.Children.Add(star);
        int score = 0, round = 0;
        double x = 0, y = 0;
        Action reset = () =>
        {
            x = rnd.Next(18, 415);
            y = -28;
            Canvas.SetLeft(star, x);
            Canvas.SetTop(star, y);
        };
        reset();
        scene.MouseMove += (s, e) => Canvas.SetLeft(
            avatar, Math.Max(0, Math.Min(scene.ActualWidth - 76, e.GetPosition(scene).X - 38)));
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        OnLeave(() => timer.Stop());
        timer.Tick += (s, e) =>
        {
            y += 4 + round * .6;
            Canvas.SetTop(star, y);
            if (y < 248)
                return;
            if (Math.Abs(Canvas.GetLeft(avatar) + 38 - x - 15) < 44)
            {
                score++;
                avatar.Source = Cat.Frame(6);
            }
            else
                avatar.Source = Cat.Frame(2);
            round++;
            reset();
            status.Text = "星星  " + score + "    /    还剩 " + (10 - round) + " 颗";
            if (round == 10)
            {
                timer.Stop();
                ApplyInteraction(score, score * 2, 0, score, "接星星 +" + score + " 亲密/鱼", true);
                status.Text = "接住了 " + score + " 颗星星！亲密度与小鱼干 +" + score;
                cat.Play(2);
            }
        };
        var start = Btn("开始接星星", () =>
                                      {
                                          score = round = 0;
                                          reset();
                                          timer.Start();
                                      });
        p.Children.Add(start);
    }
}
partial class Pet
{
    void ImportClip()
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Title = "导入整套动作或单条待机",
                                                        Filter = "团子动画|*.mochipack;*.mochi" };
        if (pick.ShowDialog(dialog) != true)
            return;
        try
        {
            Cat.Video(pick.FileName);
            o.Clip = pick.FileName;
            o.Skin = "";
            Cat.SetSkin("");
            cat.Stay(0);
            SaveQuiet();
            dialog.Close();
        }
        catch
        {
            MessageBox.Show(dialog, "无法读取动画，请重新转换。");
        }
    }
}
