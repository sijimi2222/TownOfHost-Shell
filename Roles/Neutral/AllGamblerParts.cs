using System;

namespace TownOfHost.Roles.Neutral;

// オールギャンブラーのサイコロの計算。ゲーム本体に触らないので、tests/AllGambler.Tests でそのまま試せる

/// <summary>サイコロを振る項目。番号は通信の並び順なので変えない</summary>
internal enum GambleStat : byte
{
    Attack, HitRate, KillSpeed, Defense, GuardRate, Speed, Size, Vision, Hearing, App, Knowledge
}

/// <summary>知識で分かる人数の種類。番号は通信の並び順なので変えない</summary>
internal enum GambleCount : byte { Crewmate, Impostor, Neutral, Madmate, Killer, Hijacker }

/// <summary>輝き方。番号は通信で使うので変えない。Yellow と Rainbow を足すと Both</summary>
[Flags]
internal enum GambleShine : byte { None = 0, Yellow = 1, Rainbow = 2, Both = 3 }

/// <summary>1ターン分の出目(1〜100)。大きいほど有利</summary>
internal sealed class GambleDice
{
    internal static readonly GambleStat[] Stats = Enum.GetValues<GambleStat>();
    readonly byte[] rolls = new byte[Stats.Length];

    internal bool Rolled => rolls[0] > 0;
    internal int this[GambleStat stat]
    {
        get => rolls[(int)stat];
        set => rolls[(int)stat] = (byte)Math.Clamp(value, 0, 100);
    }

    /// <param name="next">0以上、指定した数未満の乱数</param>
    internal void Roll(Func<int, int> next)
    {
        for (var i = 0; i < rolls.Length; i++) rolls[i] = (byte)(next(100) + 1);
    }

    /// <summary>出目を能力値にする。1で最低値、100で最大値(lowIsGood なら逆)。最低値と最大値が逆に設定されていても使える</summary>
    internal float Value(GambleStat stat, float min, float max, float step, bool lowIsGood = false)
    {
        if (min > max) (min, max) = (max, min);
        var rate = Math.Clamp((this[stat] - 1) / 99.0, 0.0, 1.0);
        if (lowIsGood) rate = 1.0 - rate;
        var value = min + (max - min) * rate;
        return (float)Math.Clamp(Math.Round(value / step, MidpointRounding.AwayFromZero) * step, min, max);
    }

    /// <summary>出目をそのまま成功率(%)として判定する</summary>
    internal bool Succeeds(GambleStat stat, Func<int, int> next) => Hits(this[stat], next);

    /// <summary>成功率(%)で判定する。0以下は必ず失敗、100以上は必ず成功</summary>
    internal static bool Hits(int percent, Func<int, int> next) => next(100) < percent;

    /// <summary>設定の輝き方(0:名前が黄色 1:レインボー 2:両方 3:ランダム)から、このターンの輝き方を決める</summary>
    internal static GambleShine PickShine(int setting, Func<int, int> next)
        => (GambleShine)((setting is >= 0 and <= 2 ? setting : next(3)) + 1);

    /// <summary>必要な知識に届いているか</summary>
    internal bool Knows(int needed) => Rolled && this[GambleStat.Knowledge] >= needed;
}
