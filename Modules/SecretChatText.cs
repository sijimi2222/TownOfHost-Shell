using System;
using System.Text.RegularExpressions;

namespace TownOfHost.Modules;

/// <summary>個人秘匿モードの、文字と並べ方の決まりだけ (画面には触らない。tests/SecretChat.Tests で確認する)</summary>
public static class SecretChatText
{
    /// <summary>ボタンから送る時の命令。色ではなく番号で相手を決める (同じ色の人がいても間違えない)</summary>
    public static string Command(byte playerId, string message) => $"/cmd pm #{playerId} {message}";

    /// <summary>グループに送る時の命令。前からある命令は空白で区切った言葉をつなげ、「/」で始まる言葉を捨てるので、全角の空白にして残す</summary>
    public static string GroupCommand(string kind, string message) => $"/{kind} {Regex.Replace(message.Trim(), @"\s", "\u3000")}";

    /// <summary>「#3」のような相手の番号</summary>
    public static bool TryParseTarget(string text, out byte playerId)
    {
        playerId = byte.MaxValue;
        return text != null && text.Length is > 1 and <= 4 && text[0] == '#' && byte.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.None, null, out playerId);
    }

    /// <summary>秘匿として送る文か。空の文は送らず、「/」で始まる命令はいつもどおり動かす</summary>
    public static bool IsSecretBody(string text) => !string.IsNullOrWhiteSpace(text) && !text.TrimStart().StartsWith('/');

    public static string Received(string sender, string message) => $"[個人] {sender} : {message}";
    public static string Sent(string target, string message) => $"[個人→{target}] {message}";

    static readonly Regex Tags = new("<[^>]*?>", RegexOptions.Compiled);
    static readonly Regex SentForm = new(@"(?:^|\n)\s*\[個人→(?<name>[^\n]+?)\] (?<body>.*)$", RegexOptions.Compiled | RegexOptions.Singleline);
    static readonly Regex ReceivedForm = new(@"(?:^|\n)\s*\[個人\] (?<name>[^\n]+?) : (?<body>.*)$", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>届いた吹き出しが個人宛てか。公式サーバーでは本文が名前の欄に入って届くので、名前と本文の両方から探す</summary>
    public static bool TryRead(string name, string body, out bool sent, out string other, out string message)
    {
        sent = false;
        other = message = null;
        // 色やサイズの付いていない名前は、普通の人の発言。「[個人] …」と打っただけの文を秘匿に見せない
        if (string.IsNullOrEmpty(name) || !Tags.IsMatch(name)) return false;
        var all = Tags.Replace($"{name}\n{body}", "").Replace("\r", "").TrimEnd();
        var match = SentForm.Match(all);
        sent = match.Success;
        if (!sent) match = ReceivedForm.Match(all);
        if (!match.Success) return false;
        other = match.Groups["name"].Value.Trim();
        message = match.Groups["body"].Value.Trim();
        return other.Length > 0 && message.Length > 0;
    }

    // ---- 陣営チャット (/sc /lc /tc /cc /fc /rj) ----

    /// <summary>前からある陣営チャットの、名前の両側の印。ホストが打った時と参加者が打った時で違う印がある</summary>
    public const string GroupMarks = "★☆ΦO$%&♥∈Ψ#♡";

    /// <summary>届いた陣営チャット。GroupColor と NameColor は「00b4eb」のような色の番号 (無ければ空)</summary>
    public readonly record struct GroupLine(char Mark, string Name, string GroupColor, string NameColor, string Message);

    // 公式サーバーは全部が名前の欄、ほかは名前と本文が別に届く。左寄せの印と、塗った文字 (mark) の両方がある物だけを見る
    static readonly Regex GroupForm = new(@"^<align=""left"">(?<title>[^\n]+)\n(?:<align=""left"">)?(?:<size=70%>)?(?:<#ffffff>)?<mark=#[0-9A-Fa-f]{6,8}>(?<body>.*)</mark>\s*$",
        RegexOptions.Compiled | RegexOptions.Singleline);
    static readonly Regex ColorTag = new(@"<(?:color=)?#(?<rgb>[0-9A-Fa-f]{6})(?:[0-9A-Fa-f]{2})?>", RegexOptions.Compiled);

    /// <summary>届いた吹き出しが陣営チャットか</summary>
    public static bool TryReadGroup(string name, string body, out GroupLine line)
    {
        line = default;
        if (string.IsNullOrEmpty(name)) return false;
        var match = GroupForm.Match($"{name}\n{body}".Replace("\r", ""));
        if (!match.Success) return false;
        var title = match.Groups["title"].Value;
        var plain = Tags.Replace(title, "").Trim();
        // 双子は、参加者が打った時だけ右の印が ∋
        if (plain.Length < 3 || GroupMarks.IndexOf(plain[0]) < 0 || !(plain[^1] == plain[0] || plain[0] == '∈' && plain[^1] == '∋')) return false;
        var colors = ColorTag.Matches(title);
        line = new(plain[0], plain[1..^1].Trim(), colors.Count > 0 ? colors[0].Groups["rgb"].Value.ToLowerInvariant() : "",
            colors.Count > 1 ? colors[1].Groups["rgb"].Value.ToLowerInvariant() : "", match.Groups["body"].Value.Trim());
        return line.Name.Length > 0 && line.Message.Length > 0;
    }

    /// <summary>人が打った秘匿の文か (個人・陣営)。途中で消えたら送り直す。役職の説明などの長い文は、今までどおりの送り方のまま</summary>
    public static bool IsSecret(string title, string body) => TryRead(title, body, out _, out _, out _) || TryReadGroup(title, body, out _);

    /// <summary>相手の一覧の列と段。8人までは2列、それより多ければ3列</summary>
    public static (int Columns, int Rows) Grid(int people)
    {
        int columns = people <= 8 ? 2 : 3;
        return (columns, System.Math.Max(4, (people + columns - 1) / columns));
    }
}
