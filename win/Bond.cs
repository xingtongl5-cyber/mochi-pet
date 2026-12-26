using System;

static class Bond
{
    public struct LevelInfo
    {
        public int Level, Current, Need;
        public string Title;
    }

    static readonly int[] Thresholds = {
        0, 10, 25, 45, 70, 100, 140, 190, 250, 320,
        400, 500, 620, 760, 920, 1100, 1300, 1550, 1850, 2200
    };

    public static LevelInfo Evaluate(int love)
    {
        if (love < 0)
            love = 0;
        int lvl = 1;
        for (int i = 1; i < Thresholds.Length; i++)
        {
            if (love >= Thresholds[i])
                lvl = i + 1;
            else
                break;
        }
        int baseVal = Thresholds[lvl - 1];
        int nextVal = lvl < Thresholds.Length ? Thresholds[lvl] : baseVal + 400;
        return new LevelInfo {
            Level = lvl,
            Current = love - baseVal,
            Need = Math.Max(1, nextVal - baseVal),
            Title = TitleFor(lvl)
        };
    }

    public static string TitleFor(int level)
    {
        if (level >= 18)
            return "灵魂小猫伴侣";
        if (level >= 14)
            return "月亮邮局局长";
        if (level >= 10)
            return "星光大邮差";
        if (level >= 6)
            return "云朵送信官";
        if (level >= 3)
            return "暖风派件员";
        return "见习邮差";
    }

    public static int Clamp(int value, int min = 0, int max = 100)
    {
        return value < min ? min : value > max ? max : value;
    }

    public static string MoodText(Options o)
    {
        if (o.SimpleMode)
            return "纯陪伴模式";
        if (o.Hunger < 25)
            return "肚子咕噜咕噜叫了";
        if (o.Mood >= 80)
            return "元气满满";
        if (o.Mood >= 50)
            return "心情不错";
        return "有点想被摸摸头";
    }
}

partial class Pet
{
    int lastCareTick;

    bool TryDailyCheckIn()
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (o.LastCheckIn == today)
            return false;
        o.LastCheckIn = today;
        o.Fish += 5;
        o.Love += 3;
        o.Mood = Bond.Clamp(o.Mood + 10);
        SaveQuiet();
        return true;
    }

    void ApplyInteraction(int loveDelta, int moodDelta, int hungerDelta, int fishDelta, string toast,
                          bool hearts = true)
    {
        int prevLevel = Bond.Evaluate(o.Love).Level;
        o.Love = Math.Max(0, o.Love + loveDelta);
        if (!o.SimpleMode)
        {
            o.Mood = Bond.Clamp(o.Mood + moodDelta);
            o.Hunger = Bond.Clamp(o.Hunger + hungerDelta);
        }
        o.Fish = Math.Max(0, o.Fish + fishDelta);
        SaveQuiet();
        SpawnEffect(toast, hearts);
        int nextLevel = Bond.Evaluate(o.Love).Level;
        if (nextLevel > prevLevel)
        {
            var info = Bond.Evaluate(o.Love);
            cat.Play(2);
            Say("升到 Lv." + info.Level + "「" + info.Title + "」啦！谢谢你的陪伴！");
            SpawnEffect("Lv." + info.Level + " 升级!", true);
        }
    }

    void FeedSnack(string snack, int cost, int hungerGain, int moodGain, int loveGain, string line,
                   int animMood = 7)
    {
        if (cost > 0 && o.Fish < cost)
        {
            Say("小鱼干不够啦（需要 " + cost + " 条），摸摸头或接星星就能赚小鱼干！");
            return;
        }
        fish++;
        cat.Play(animMood);
        string toast = "+" + loveGain + " 亲密";
        if (!o.SimpleMode && hungerGain > 0)
            toast += " · 饱腹+" + hungerGain;
        ApplyInteraction(loveGain, moodGain, hungerGain, -cost, toast, true);
        Say(line);
        if (fish % 3 == 0)
            LaterDance();
    }

    void UpdateCareStats()
    {
        if (o.SimpleMode)
            return;
        if (ticks - lastCareTick < 180)
            return;
        lastCareTick = ticks;
        if (o.Hunger > 15)
            o.Hunger--;
        if (o.Mood > 25 && (away || o.Hunger < 25))
            o.Mood--;
    }
}
