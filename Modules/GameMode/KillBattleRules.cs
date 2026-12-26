using System;
using System.Collections.Generic;
using System.Linq;

namespace TownOfHost;

// キルバトルの決まり。ゲームの画面や通信には触らないので、tests/KillBattle.Tests でそのまま試せる。

internal enum KillBattleHit { Blocked, Shielded, Respawn, Out }

/// <summary>参加者1人の成績と今の状態。時刻はどれも Time.time</summary>
internal sealed class KillBattlePlayer
{
    public byte Team;
    public int Kills, RoundKills, Deaths, Shields;
    public float WaitEnd, ShieldEnd, BoostEnd;
    /// <summary>やられて、復活を待っている</summary>
    public bool Waiting;
    /// <summary>もう復活できない</summary>
    public bool Out;

    public bool Shielded(float now) => !Waiting && Shields > 0 && now < ShieldEnd;

    /// <summary>キルされた時。lives は確定死までの回数 (0 なら何度でも復活する)</summary>
    public KillBattleHit Hit(float now, float wait, int lives)
    {
        if (Out || Waiting) return KillBattleHit.Blocked;
        if (Shielded(now))
        {
            Shields--;
            return KillBattleHit.Shielded;
        }
        Deaths++;
        Shields = 0;
        BoostEnd = now;
        if (lives > 0 && Deaths >= lives)
        {
            Out = true;
            return KillBattleHit.Out;
        }
        Waiting = true;
        WaitEnd = now + wait;
        return KillBattleHit.Respawn;
    }

    public void Revive(float now, int shields, float shieldSeconds, float boostSeconds)
    {
        Waiting = false;
        Shields = shieldSeconds > 0f ? shields : 0;
        ShieldEnd = now + shieldSeconds;
        BoostEnd = now + boostSeconds;
    }
}

internal static class KillBattleRules
{
    internal const int MaxTeams = 15;

    internal static readonly (string Japanese, string English, string Color)[] Teams =
    {
        ("赤", "Red", "#ff4040"), ("青", "Blue", "#4a86ff"), ("黄", "Yellow", "#ffe14d"), ("緑", "Green", "#35c759"),
        ("紫", "Purple", "#b066ff"), ("オレンジ", "Orange", "#ff9500"), ("水色", "Cyan", "#5ad7ff"), ("ピンク", "Pink", "#ff8ad0"),
        ("黄緑", "Lime", "#b6f24a"), ("茶", "Brown", "#b07a4a"), ("白", "White", "#f5f5f5"), ("灰", "Gray", "#9aa5b1"),
        ("青緑", "Teal", "#1fbfa5"), ("ワイン", "Wine", "#c2185b"), ("ベージュ", "Beige", "#e8cfa0"),
    };

    /// <summary>"3" "赤" "赤チーム" "red" を、1 から 15 のチームの番号にする</summary>
    internal static bool TryParseTeam(string text, out byte team)
    {
        team = 0;
        text = (text ?? "").Trim();
        if (text.EndsWith("チーム", StringComparison.Ordinal)) text = text[..^3];
        if (int.TryParse(text, out int number))
        {
            if (number is < 1 or > MaxTeams) return false;
            team = (byte)number;
            return true;
        }
        int index = Array.FindIndex(Teams, t => t.Japanese == text || t.English.Equals(text, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;
        team = (byte)(index + 1);
        return true;
    }

    /// <summary>人数がなるべく同じになるように、ばらばらに分ける</summary>
    internal static Dictionary<byte, byte> RandomTeams(IReadOnlyList<byte> players, int teams, Func<int, int> next)
    {
        teams = Math.Clamp(teams, 1, MaxTeams);
        var order = players.ToList();
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        var result = new Dictionary<byte, byte>();
        for (int i = 0; i < order.Count; i++) result[order[i]] = (byte)(i % teams + 1);
        return result;
    }

    /// <summary>
    /// 選んだ通りに分ける。選んでいない人は、だれもいないチームに1人で入る。
    /// 2人以上いるのに全員が同じチームだと試合にならないので、その時は2つにばらばらに分ける。
    /// </summary>
    internal static Dictionary<byte, byte> ChosenTeams(IReadOnlyList<byte> players, IReadOnlyDictionary<byte, byte> chosen, Func<int, int> next)
    {
        var result = new Dictionary<byte, byte>();
        foreach (var player in players)
            if (chosen.TryGetValue(player, out var team) && team is >= 1 and <= MaxTeams) result[player] = team;
        foreach (var player in players)
        {
            if (result.ContainsKey(player)) continue;
            result[player] = Enumerable.Range(1, MaxTeams).Select(t => (byte)t).OrderBy(t => result.Values.Count(v => v == t)).First();
        }
        return players.Count >= 2 && result.Values.Distinct().Count() == 1 ? RandomTeams(players, 2, next) : result;
    }

    /// <summary>なるべく離れた場所を、チームの数だけ選ぶ。場所が足りない時は、同じ場所をまた使う</summary>
    internal static int[] SpreadOut(IReadOnlyList<(float X, float Y)> points, int count, int first)
    {
        var result = new int[count];
        if (points.Count == 0) return result;
        var picked = new List<int>();
        for (int i = 0; i < count; i++)
        {
            if (i >= points.Count) { result[i] = picked[i % points.Count]; continue; }
            int best = first % points.Count;
            if (i > 0)
                best = Enumerable.Range(0, points.Count).Where(p => !picked.Contains(p))
                    .OrderByDescending(p => picked.Min(q => Distance(points[p], points[q]))).First();
            picked.Add(best);
            result[i] = best;
        }
        return result;
    }

    private static float Distance((float X, float Y) a, (float X, float Y) b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    /// <summary>チームごとのキル数。多い順</summary>
    internal static List<(byte Team, int Kills)> Ranking(IEnumerable<KillBattlePlayer> players, bool round)
        => players.GroupBy(p => p.Team).Select(g => (Team: g.Key, Kills: g.Sum(p => round ? p.RoundKills : p.Kills)))
            .OrderByDescending(t => t.Kills).ThenBy(t => t.Team).ToList();

    /// <summary>いちばん多いチーム。同じ数なら、その全部</summary>
    internal static List<byte> Leaders(IEnumerable<KillBattlePlayer> players, bool round)
    {
        var ranking = Ranking(players, round);
        return ranking.Where(t => t.Kills == ranking[0].Kills).Select(t => t.Team).ToList();
    }

    /// <summary>8方向の矢印。すぐ近くは「・」</summary>
    internal static string Arrow(float dx, float dy)
    {
        if (dx * dx + dy * dy < 4f) return "・";
        int index = (int)Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4d));
        return new[] { "→", "↗", "↑", "↖", "←", "↙", "↓", "↘" }[(index + 8) % 8];
    }
}
