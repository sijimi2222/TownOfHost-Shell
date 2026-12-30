using System;
using System.Linq;

namespace TownOfHost.Modules;

/// <summary>ローカルの部屋の練習相手 (ダミー) が話す文だけ (画面には触らない。tests/SecretChat.Tests で確認する)</summary>
public static class PracticeDummyText
{
    public const int Max = 14;

    static readonly string[] Suspicion = { "自分もその人が気になってた", "じゃあ次の会議で見てみるね", "その人、さっき近くにいたよ" };
    static readonly string[] Question = { "うーん、見てないなあ", "たぶん違うと思う", "ごめん、分からない" };
    static readonly string[] Other = { "了解！", "うん、読めてるよ", "ほかの人には言わないでおくね" };
    static readonly string[] Opening = { "ねえ、ちょっと聞いてほしいことがあるんだけど", "これ、ほかの人には見えてないよね？", "さっき電気室の近くで誰か見なかった？" };

    /// <summary>「/cmd bot 5」は5人、「/cmd bot みどり」は名前。最後に「インポスター」か「ジャッカル」を付けると、部屋主も同じ陣営になる</summary>
    public static (int Count, string Name, string Team) Parse(string text)
    {
        var words = (text ?? "").Split(new[] { ' ', '\u3000' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        string team = words.Count == 0 ? null : words[^1].ToLowerInvariant() switch
        {
            "インポスター" or "impostor" => "Impostor",
            "ジャッカル" or "jackal" => "Jackal",
            _ => null
        };
        if (team != null) words.RemoveAt(words.Count - 1);
        var rest = string.Join(" ", words);
        if (int.TryParse(rest, System.Globalization.NumberStyles.None, null, out var count) && count is >= 1 and <= Max) return (count, null, team);
        return (1, rest == "" ? null : rest, team);
    }

    public static string Reply(string message, int roll)
    {
        message = (message ?? "").Trim();
        if (message.EndsWith('?') || message.EndsWith('？')) return Pick(Question, roll);
        return Pick(new[] { "怪しい", "あやしい", "黒", "インポスター", "ジャッカル" }.Any(message.Contains) ? Suspicion : Other, roll);
    }

    public static string Greeting(int roll) => Pick(Opening, roll);

    static string Pick(string[] lines, int roll) => lines[(roll & int.MaxValue) % lines.Length];
}
