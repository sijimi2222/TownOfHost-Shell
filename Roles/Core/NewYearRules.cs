using System;
using System.Collections.Generic;
using System.Linq;

namespace TownOfHost.Roles.Core;

// お正月の役の計算だけの部分。ゲーム本体には触らないので、tests/NewYear.Tests でそのまま試せる

public enum LuckyBagResult { Great, Good, Bad, Bomb }

public static class LuckyBagRules
{
    /// <summary>割合の合計。0 なら必ず「当たり」にする</summary>
    public static int Total(params int[] weights) => weights.Sum(weight => Math.Max(0, weight));

    /// <summary>roll は 0 以上、割合の合計未満。割合は足して100でなくてもよい</summary>
    public static LuckyBagResult Draw(int roll, int great, int good, int bad, int bomb)
    {
        var weights = new[] { great, good, bad, bomb };
        if (Total(weights) <= 0) return LuckyBagResult.Good;
        for (int i = 0; i < weights.Length; i++)
        {
            int weight = Math.Max(0, weights[i]);
            if (roll < weight) return (LuckyBagResult)i;
            roll -= weight;
        }
        return (LuckyBagResult)Array.FindLastIndex(weights, weight => weight > 0);
    }

    /// <summary>タスクを終えた時に福袋が増えるか</summary>
    public static bool GainsByTask(int completed, int every) => every > 0 && completed > 0 && completed % every == 0;
}

/// <summary>かるた名人の札と休み</summary>
public sealed class KarutaState
{
    public readonly HashSet<byte> Taken = new();
    public int Rest, TakenNow;
    public bool Failed;

    /// <summary>会議の始め。前の会議でお手つきした分を休む</summary>
    public void BeginMeeting(int restMeetings)
    {
        TakenNow = 0;
        if (Failed) Rest = restMeetings;
        else if (Rest > 0) Rest--;
        Failed = false;
    }
    public bool CanTry(int perMeeting) => !Failed && Rest <= 0 && TakenNow < perMeeting;
    public void Take(byte id)
    {
        Taken.Add(id);
        TakenNow++;
    }
}

public enum NewYearCommand { None, Open, Discard, Card, Karuta }

public static class NewYearRules
{
    // 秘匿チャットの命令。のどに餅がつまっている間は、これも送れない
    private static readonly HashSet<string> TalkCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "sc", "secretchat", "pm", "lc", "loverschat", "loverchat", "tc", "twinschat", "twinschet", "cc", "connectingchat",
        "fc", "freeterchat", "rj", "mes", "sender_private",
    };

    /// <summary>「/cmd 命令 …」「/命令 …」を言葉に分ける。命令でなければ空</summary>
    public static string[] Words(string text)
    {
        var trimmed = text?.Trim() ?? "";
        if (!trimmed.StartsWith('/')) return Array.Empty<string>();
        var words = trimmed.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words[0].Equals("/cmd", StringComparison.OrdinalIgnoreCase)) words.RemoveAt(0);
        if (words.Count == 0) return Array.Empty<string>();
        words[0] = words[0].TrimStart('/');
        return words[0] == "" ? Array.Empty<string>() : words.ToArray();
    }

    public static NewYearCommand Parse(string text, out string[] args)
    {
        var words = Words(text);
        args = words.Skip(1).ToArray();
        return words.Length == 0 ? NewYearCommand.None : words[0].ToLowerInvariant() switch
        {
            "開ける" or "あける" or "openbag" => NewYearCommand.Open,
            "捨てる" or "すてる" or "discardbag" => NewYearCommand.Discard,
            "年賀状" or "ねんがじょう" or "nengajo" => NewYearCommand.Card,
            "かるた" or "カルタ" or "karuta" => NewYearCommand.Karuta,
            _ => NewYearCommand.None
        };
    }

    /// <summary>だれかに文を届ける物か。ふつうの文と秘匿チャットは true、ほかの命令は false</summary>
    public static bool IsTalk(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!text.TrimStart().StartsWith('/')) return true;
        var words = Words(text);
        return words.Length > 0 && (TalkCommands.Contains(words[0]) || Parse(text, out _) == NewYearCommand.Card);
    }

    /// <summary>全角の数字も番号として読む</summary>
    public static bool TryNumber(string word, out byte id) => byte.TryParse((word ?? "").Normalize(System.Text.NormalizationForm.FormKC), out id);
}
