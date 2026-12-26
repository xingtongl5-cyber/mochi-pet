using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

class Letter
{
    public string Key, Who, Body, State, Seq, At;
    public bool Mine, New;
}

partial class Pet
{
    readonly List<Letter> mail = new List<Letter>();
    string openKey;
    Action redrawMail;
    Border badge;
    TextBlock badgeLabel;
    int Unread
    {
        get {
            return mail.Count(x => x.New);
        }
    }
    string ActiveLanRoom()
    {
        return !string.IsNullOrWhiteSpace(o.Room)
                   ? o.Room
                   : (o.LanDiscover ? "mochi-lan-nearby-default-v1" : "");
    }
    string RoomKey(string id)
    {
        return "lan/" + Friends.Hash(ActiveLanRoom()) + "/" + id;
    }
    string MailPath
    {
        get {
            return Options.file + ".mail";
        }
    }
    void LoadLetters()
    {
        if (!o.KeepMail || !File.Exists(MailPath))
            return;
        try
        {
            var data =
                ProtectedData.Unprotect(File.ReadAllBytes(MailPath), null, DataProtectionScope.CurrentUser);
            var list = new JavaScriptSerializer().Deserialize<List<Letter>>(Encoding.UTF8.GetString(data));
            foreach (var item in list.Take(200))
            {
                if (item.State == "发送中" || item.State == "等待回执")
                    item.State = "状态未知";
                mail.Add(item);
            }
        }
        catch
        {
            o.KeepMail = false;
            Say("原消息记录无法打开，已暂停保存。");
        }
    }
    void SaveLetters()
    {
        if (!o.KeepMail)
            return;
        try
        {
            Options.Write(MailPath, mail);
        }
        catch
        {
            Say("消息记录保存失败，请检查磁盘。");
        }
    }
    void UpdateBadge()
    {
        int n = Unread;
        if (badge != null)
        {
            badgeLabel.Text = n > 99 ? "99+" : n.ToString();
            badge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (tray != null)
            tray.Text = clickThrough ? "团子 · 鼠标穿透中（单击恢复）"
                        : n > 0      ? "团子 · " + n + " 条未读"
                                     : "团子 · 右键打开菜单";
    }
    void Changed()
    {
        SaveLetters();
        UpdateBadge();
        if (redrawMail != null)
            redrawMail();
    }
    Letter Record(string key, string who, string body, bool mine, string seq)
    {
        var item =
            new Letter { Key = key,   Who = who,
                         Body = body, At = DateTime.Now.ToString("MM/dd HH:mm"),
                         Mine = mine, New = !mine && !(openKey == key && dialog != null && dialog.IsActive),
                         Seq = seq,   State = mine ? "发送中" : "" };
        mail.Insert(0, item);
        if (mail.Count > 200)
            mail.RemoveAt(200);
        Changed();
        return item;
    }
    void Delivered(string key, string seq)
    {
        var item = mail.FirstOrDefault(x => x.Key == key && x.Mine && x.Seq == seq);
        if (item == null)
            return;
        item.State = "已送达";
        Changed();
    }
    void Incoming(string key, string who, string body, string seq)
    {
        if (mail.Any(x => !x.Mine && x.Key == key && x.Seq == seq))
            return;
        Record(key, who, body, false, seq);
        if (o.MuteMail || !IsVisible || (openKey == key && dialog != null && dialog.IsActive))
            return;
        bool gift = body == "送来一条小鱼 🐟";
        bool poke = body == "戳了戳你的团子 ✦";
        cat.Play(gift ? 7 : poke ? 2 : 6);
        if (gift)
            ApplyInteraction(2, 6, 12, 1, who + " 送来小鱼!", true);
        else if (poke)
            SpawnEffect(who + " 戳了戳!", false);
        Say(gift   ? who + " 给我送了小鱼！"
            : poke ? who + " 远程戳了戳我！"
                   : who + "  ·  " + body,
            key);
    }
    Dictionary<string, string> People()
    {
        var people = new Dictionary<string, string>();
        if (friends != null)
            foreach (var n in friends.channels.Keys)
                people[friends.KeyFor(n)] = n;
        if (room != null)
        {
            people[RoomKey("")] = "房间广播";
            foreach (var q in peers.Values)
                people[RoomKey(q.id)] = "局域网 · " + q.name + "  #" + q.id.Substring(0, 4);
        }
        return people;
    }
    void Inbox()
    {
        var p = Panel("好友信箱");
        p.Children.Add(Row(Btn("邀请好友", InviteFriend, Teal, "#FFFFFF", "\uE8FA"),
                           Btn("输入邀请码", JoinFriend, Mint, Ink),
                           Btn(o.MuteMail ? "恢复气泡" : "免打扰",
                               () =>
                               {
                                   o.MuteMail = !o.MuteMail;
                                   SaveQuiet();
                                   Inbox();
                               },
                               Mint, Ink),
                           Btn("全部已读",
                               () =>
                               {
                                   foreach (var x in mail)
                                       x.New = false;
                                   Changed();
                               },
                               Mint, Ink),
                           Btn("高级", () => Config(true), Mint, Ink)));
        var search = Field(p, "", "", 48);
        search.ToolTip = "搜索联系人或消息";
        var hint = Txt("", 12, Soft);
        hint.Margin = new Thickness(1, 7, 0, 6);
        p.Children.Add(hint);
        var list = new StackPanel();
        p.Children.Add(list);
        redrawMail = () =>
        {
            list.Children.Clear();
            var people = People();
            string query = search.Text.Trim();
            var keys = mail.Select(x => x.Key).Concat(people.Keys).Distinct().ToList();
            hint.Text = "搜索联系人或消息   ·   " + Unread + " 条未读   ·   " +
                        (o.KeepMail ? "本机加密保存" : "仅本次会话");
            if (keys.Count == 0)
            {
                list.Children.Add(
                    Box(Row(Art(5, 106),
                            Txt("等一封来自朋友的信\n\n点上方「邀请好友」发 8 位邀请码，或同局域网自动发现附近团子。", 13)),
                        Apricot, 16, 9));
                return;
            }
            foreach (var key in keys)
            {
                var thread = mail.Where(x => x.Key == key).ToList();
                bool available = people.ContainsKey(key);
                string name = available ? people[key] : thread[0].Who + "  ·  历史";
                bool match = name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                var last = thread.FirstOrDefault(
                    x => match || x.Body.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!match && last == null)
                    continue;
                int unread = thread.Count(x => x.New);
                var btn = Btn("", () => Conversation(key), unread > 0 ? Mint : "#F4F2EA", Ink);
                btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                var panel = new DockPanel();
                var right = Txt(unread > 0     ? unread + " 未读"
                                : last == null ? "写信"
                                               : last.At,
                                12, unread > 0 ? "#B74E44" : Soft, true);
                DockPanel.SetDock(right, Dock.Right);
                panel.Children.Add(right);
                var lines = new StackPanel();
                lines.Children.Add(Txt(name, 14, Ink, true));
                var preview =
                    Txt(last == null ? "还没有聊天记录" : (last.Mine ? "我  ·  " : "") + last.Body, 12, Soft);
                preview.TextWrapping = TextWrapping.NoWrap;
                preview.TextTrimming = TextTrimming.CharacterEllipsis;
                preview.Margin = new Thickness(0, 4, 8, 0);
                lines.Children.Add(preview);
                panel.Children.Add(lines);
                btn.Content = panel;
                list.Children.Add(btn);
            }
            if (list.Children.Count == 0)
                Label(list, "没有匹配的联系人或消息。");
        };
        search.TextChanged += (s, e) => redrawMail();
        redrawMail();
    }
    void Conversation(string key)
    {
        var people = People();
        var old = mail.FirstOrDefault(x => x.Key == key);
        if (!people.ContainsKey(key) && old == null)
        {
            Inbox();
            return;
        }
        string title = people.ContainsKey(key) ? people[key] : old.Who;
        var p = Panel(title);
        var w = dialog;
        openKey = key;
        var bar = Row(Btn("返回信箱", Inbox, Mint, Ink),
                      Btn("清空本会话",
                          () =>
                          {
                              if (MessageBox.Show(w, "清空与「" + title + "」的本机聊天记录？", "清空记录",
                                                  MessageBoxButton.YesNo, MessageBoxImage.Question,
                                                  MessageBoxResult.No) != MessageBoxResult.Yes)
                                  return;
                              mail.RemoveAll(x => x.Key == key);
                              Changed();
                              Inbox();
                          },
                          "#F6EEE3", Ink));
        p.Children.Add(bar);
        var list = new StackPanel();
        var scroller = new ScrollViewer { Content = list, Height = 238,
                                          VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        p.Children.Add(scroller);
        var input = Field(p, "", "", 240);
        input.ToolTip = "输入消息，按 Enter 发送";
        var send = Btn("发送", () =>
                               {
                                   var msg = input.Text.Trim();
                                   if (msg == "" || !People().ContainsKey(key))
                                       return;
                                   input.Clear();
                                   input.Focus();
                                   Ignore(Post(key, title, msg));
                               });
        send.IsDefault = true;
        send.Width = 92;
        var gift = Btn("送小鱼",
                       () =>
                       {
                           input.Text = "送来一条小鱼 🐟";
                           input.Focus();
                       },
                       Apricot, Ink);
        var poke = Btn("戳一戳",
                       () =>
                       {
                           if (!People().ContainsKey(key))
                               return;
                           Ignore(Post(key, title, "戳了戳你的团子 ✦"));
                       },
                       Mint, Ink);
        var status = Txt("", 12, Soft);
        p.Children.Add(Row(send, gift, poke, status));
        redrawMail = () =>
        {
            bool end = scroller.ScrollableHeight - scroller.VerticalOffset < 18;
            list.Children.Clear();
            bool live = People().ContainsKey(key);
            send.IsEnabled = input.IsEnabled = gift.IsEnabled = poke.IsEnabled = live;
            status.Text = live ? "按 Enter 发送  ·  最多 240 字" : "暂不可发送";
            foreach (var x in mail.Where(x => x.Key == key).Reverse())
            {
                var label = Txt((x.Mine ? "我" : x.Who) + "   " + x.At + "   " + x.State, 11, Soft);
                label.HorizontalAlignment = x.Mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                var b = Box(Txt(x.Body, 14, x.Mine ? "#FFFFFF" : Ink), x.Mine ? Teal : "#F4EEE2", 13, 10);
                b.MaxWidth = 340;
                b.Margin = new Thickness(0, 3, 4, 9);
                b.HorizontalAlignment = label.HorizontalAlignment;
                list.Children.Add(label);
                list.Children.Add(b);
            }
            if (list.Children.Count == 0)
                Label(list, "写下第一条消息吧。");
            if (end)
                scroller.ScrollToEnd();
        };
        Action mark = () =>
        {
            foreach (var x in mail.Where(x => x.Key == key))
                x.New = false;
            SaveLetters();
            UpdateBadge();
        };
        EventHandler onActivate = (s, e) => mark();
        w.Activated += onActivate;
        OnLeave(() => w.Activated -= onActivate);
        mark();
        redrawMail();
        scroller.ScrollToEnd();
        input.Focus();
    }
    async Task Post(string key, string title, string body)
    {
        var seq = Room.Token();
        var item = Record(key, title, body, true, seq);
        try
        {
            if (key.StartsWith("friend/"))
            {
                var name = friends.channels.Keys.Single(n => friends.KeyFor(n) == key);
                await friends.Send(name, body, seq);
                if (item.State != "已送达")
                    item.State = "中继已收";
            }
            else
            {
                var target = key.Substring(key.LastIndexOf('/') + 1);
                var channel = room;
                if (channel == null || key != RoomKey(target))
                    throw new InvalidOperationException();
                if (target == "")
                {
                    channel.Send("", body, seq);
                    item.State = "已广播";
                }
                else
                {
                    item.State = "等待回执";
                    for (int i = 0; i < 3 && item.State != "已送达"; i++)
                    {
                        if (room != channel)
                            break;
                        channel.Send(target, body, seq);
                        await Task.Delay(1400);
                    }
                    if (item.State != "已送达")
                        item.State = "未收到回执";
                }
            }
        }
        catch
        {
            if (item.State != "已送达")
                item.State = "发送失败";
        }
        Changed();
    }
}
