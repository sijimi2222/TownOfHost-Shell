using System;
using System.Collections.Generic;
using System.Linq;

namespace TownOfHost.Roles.Neutral;

// ルシファー・サタンの計算だけの部分。ゲーム本体には触らないので、tests/Lucifer.Tests でそのまま試せる

/// <summary>ルシファーが貼っているシールド。時間が切れるか、枚数分のキルを防ぐと消える</summary>
public sealed class LuciferShields
{
    readonly Dictionary<byte, (float Until, int Left)> shields = new();
    readonly byte owner;
    public LuciferShields(byte owner) => this.owner = owner;

    public IReadOnlyDictionary<byte, (float Until, int Left)> All => shields;
    public bool Has(byte id, float now) => shields.TryGetValue(id, out var shield) && shield.Left > 0 && now < shield.Until;
    public int Left(byte id) => shields.TryGetValue(id, out var shield) ? shield.Left : 0;
    /// <summary>護っている人数。自分は数えない</summary>
    public int Guarded(float now) => shields.Keys.Count(id => id != owner && Has(id, now));

    /// <summary>貼る。もう貼ってある人には、時間と枚数を最初から貼り直す</summary>
    /// <returns>false: 同時に護れる人数がいっぱい</returns>
    public bool Give(byte id, float now, float seconds, int sheets, int maxPlayers)
    {
        if (id != owner && !Has(id, now) && Guarded(now) >= maxPlayers) return false;
        shields[id] = (now + seconds, sheets);
        return true;
    }
    /// <summary>1枚使って防ぐ</summary>
    public bool Use(byte id, float now)
    {
        if (!Has(id, now)) return false;
        var (until, left) = shields[id];
        if (left > 1) shields[id] = (until, left - 1);
        else shields.Remove(id);
        return true;
    }
    /// <summary>時間切れのシールドを消す</summary>
    /// <returns>消した物があったか</returns>
    public bool RemoveExpired(float now)
    {
        var expired = shields.Keys.Where(id => !Has(id, now)).ToArray();
        foreach (var id in expired) shields.Remove(id);
        return expired.Length > 0;
    }
    public void Set(byte id, float until, int left) => shields[id] = (until, left);
    public bool Clear()
    {
        var had = shields.Count > 0;
        shields.Clear();
        return had;
    }
}

public static class LuciferRules
{
    /// <summary>堕ちるか。吊られるか、決めた数以上の票が入った時</summary>
    public static bool Falls(bool exiled, int votes, int voteLimit) => exiled || votes >= voteLimit;

    static readonly string[] Arrows = { "→", "↗", "↑", "↖", "←", "↙", "↓", "↘" };
    /// <summary>相手のいる向きの矢印。すぐ近くなら「・」</summary>
    public static string Arrow(float dx, float dy)
    {
        if (dx * dx + dy * dy < 4f) return "・";
        var step = (int)Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4));
        return Arrows[(step + 8) % 8];
    }

    /// <summary>視野の足し算。停電などで狭くなっている割合はそのまま残す</summary>
    public static float AddVision(float current, float normal, float add) => normal > 0f ? current * (normal + add) / normal : current + add;
}
