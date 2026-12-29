using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TownOfHost.Modules;

/// <summary>会話の相手。Role が Private なら個人 (Key = 相手の番号)、それ以外はグループ (Key = 同じ役のグループが2つ以上ある時の区別)</summary>
public readonly record struct PhoneThread(int Role, byte Key)
{
    public const int Private = -1;
    public bool IsPrivate => Role == Private;
    public static PhoneThread With(byte playerId) => new(Private, playerId);
}

public sealed record PhoneMessage(int Day, byte Sender, string Text);

/// <summary>自分に見えるグループ1つ。Members は、見えてよい人だけ</summary>
public sealed record PhoneGroup(PhoneThread Thread, bool CanWrite, byte[] Members);

/// <summary>ホストが1人ずつに送る「今のスマホの中身」</summary>
public sealed record PhoneState(int Day, bool CanPrivate, PhoneGroup[] Groups)
{
    public bool Any => CanPrivate || Groups.Length > 0;
    /// <summary>変わった時だけ送り直すための目印</summary>
    public string Signature => $"{Day}/{CanPrivate}/" + string.Join(";", Groups.Select(group =>
        $"{group.Thread.Role},{group.Thread.Key},{group.CanWrite},{string.Join(".", group.Members)}"));
}

/// <summary>この試合の会話の記録 (自分の画面の分だけ)</summary>
public sealed class PhoneLog
{
    public const int Keep = 200;
    private readonly Dictionary<PhoneThread, List<PhoneMessage>> threads = new();
    private readonly Dictionary<PhoneThread, int> unread = new();
    private readonly Dictionary<PhoneThread, int> latest = new();
    private int count;

    public void Clear() { threads.Clear(); unread.Clear(); latest.Clear(); count = 0; }

    public void Add(PhoneThread thread, PhoneMessage message, bool seen)
    {
        if (!threads.TryGetValue(thread, out var list)) threads[thread] = list = new();
        list.Add(message);
        if (list.Count > Keep) list.RemoveAt(0);
        latest[thread] = ++count;
        if (!seen) unread[thread] = Unread(thread) + 1;
    }

    public IReadOnlyList<PhoneMessage> Read(PhoneThread thread) => threads.TryGetValue(thread, out var list) ? list : System.Array.Empty<PhoneMessage>();
    public int Unread(PhoneThread thread) => unread.TryGetValue(thread, out var number) ? number : 0;
    public int Latest(PhoneThread thread) => latest.TryGetValue(thread, out var number) ? number : 0;
    public void See(PhoneThread thread) => unread.Remove(thread);
    /// <summary>今見えている会話だけの、読んでいない数</summary>
    public int UnreadIn(IEnumerable<PhoneThread> shown) => shown.Sum(Unread);
}

/// <summary>スマホ画面の決まりと並べ方。ゲーム本体には触らないので、tests/PhoneChat.Tests でそのまま試せる</summary>
public static class PhoneChatRules
{
    public const int MaxLength = 100;
    public const float SendInterval = 0.6f;

    /// <summary>送れる形に直す。改行は空白にし、長すぎる分は切る。何も残らなければ空</summary>
    public static string Clean(string text)
    {
        if (text == null) return "";
        var clean = new StringBuilder();
        foreach (var letter in text) if (!char.IsControl(letter)) clean.Append(letter); else if (letter is '\n' or '\t') clean.Append(' ');
        var line = clean.ToString().Trim();
        if (line.Length <= MaxLength) return line;
        int end = MaxLength;
        if (char.IsHighSurrogate(line[end - 1])) end--; // 絵文字を半分に切らない
        return line[..end];
    }

    /// <summary>いつものチャットで打った「/sc 本文」など。スマホに回すグループの種類と本文</summary>
    public static bool TryCommand(string text, out string kind, out string body)
    {
        kind = body = "";
        if (text == null) return false;
        var rest = text.TrimStart();
        if (rest.StartsWith("/cmd ", System.StringComparison.OrdinalIgnoreCase)) rest = rest[5..].TrimStart();
        rest = rest.TrimStart('/');
        int space = rest.IndexOf(' ');
        kind = (space < 0 ? rest : rest[..space]).ToLowerInvariant() switch
        {
            "sc" or "secretchat" => "sc",
            "lc" or "loverschat" or "loverchat" => "lc",
            "tc" or "twinschat" or "twinschet" => "tc",
            "cc" or "connectingchat" => "cc",
            "fc" or "freeterchat" => "fc",
            _ => ""
        };
        if (kind == "" || !text.TrimStart().StartsWith('/')) return false;
        body = space < 0 ? "" : rest[(space + 1)..].Trim();
        return true;
    }

    // ---- 並べ方 (単位は、完成図の点。横 480 × 縦 868) ----

    /// <summary>1文字の幅 (全角 = 1)</summary>
    public static float Width(char letter) => letter < 0x250 || letter is >= '\uff61' and <= '\uff9f' ? 0.58f : char.IsSurrogate(letter) ? 0.6f : 1f;
    public static float Width(string text) => text.Sum(Width);

    /// <summary>幅に入るように折り返す</summary>
    public static List<string> Wrap(string text, float width)
    {
        var lines = new List<string>();
        var line = new StringBuilder();
        float used = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            int length = char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1;
            float size = Width(text.Substring(i, length));
            if (line.Length > 0 && used + size > width) { lines.Add(line.ToString()); line.Clear(); used = 0f; }
            line.Append(text, i, length);
            used += size;
            i += length - 1;
        }
        lines.Add(line.ToString());
        return lines;
    }

    /// <summary>1行に入りきらない時、カーソルの前後だけを見せる。Caret は切り取った後のカーソルの場所</summary>
    public static (string Text, int Caret) Window(string text, int caret, float width)
    {
        caret = System.Math.Clamp(caret, 0, text.Length);
        int from = caret, to = caret;
        float used = 0f;
        while (from > 0 && used + Width(text[from - 1]) <= width) used += Width(text[--from]);
        while (to < text.Length && used + Width(text[to]) <= width) used += Width(text[to++]);
        if (from > 0 && from < text.Length && char.IsLowSurrogate(text[from])) from++;
        if (to < text.Length && to > from && char.IsHighSurrogate(text[to - 1])) to--;
        return (text[from..to], System.Math.Clamp(caret - from, 0, to - from));
    }

    public const float LineWidth = 11.5f, LineHeight = 34f, Pad = 22f, NameHeight = 28f, Gap = 14f, DayHeight = 44f;

    /// <summary>会話の画面に出す1つ分。Top は上の端からの位置</summary>
    public sealed record Bubble(int Index, float Top, List<string> Lines, bool ShowDay, bool ShowName)
    {
        public float BodyTop => Top + (ShowDay ? DayHeight : 0f) + (ShowName ? NameHeight : 0f);
        public float BodyHeight => Lines.Count * LineHeight + Pad;
    }

    /// <summary>新しい方から skip 個とばして、下から順に入るだけ並べる</summary>
    public static List<Bubble> Talk(IReadOnlyList<PhoneMessage> messages, byte me, int skip, float height)
    {
        var shown = new List<Bubble>();
        float bottom = height;
        for (int i = messages.Count - 1 - skip; i >= 0; i--)
        {
            var message = messages[i];
            bool day = i == 0 || messages[i - 1].Day != message.Day, name = message.Sender != me;
            var bubble = new Bubble(i, 0f, Wrap(message.Text, LineWidth), day, name);
            float size = bubble.BodyTop + bubble.BodyHeight + Gap;
            if (size > bottom && shown.Count > 0) break;
            bottom -= size;
            shown.Insert(0, bubble with { Top = bottom });
        }
        // 会話が少ない時は、上から並べる
        if (bottom > 0f) for (int i = 0; i < shown.Count; i++) shown[i] = shown[i] with { Top = shown[i].Top - bottom };
        return shown;
    }

    /// <summary>一覧で、skip 番目から何個入るか</summary>
    public static int Fit(IReadOnlyList<float> heights, int skip, float height)
    {
        int count = 0;
        for (int i = skip; i < heights.Count && heights[i] <= height; i++) { height -= heights[i]; count++; }
        return count;
    }

    /// <summary>これ以上は下に送れない所</summary>
    public static int LastSkip(IReadOnlyList<float> heights, float height)
    {
        int skip = heights.Count;
        while (skip > 0 && heights[skip - 1] <= height) height -= heights[--skip];
        return skip;
    }
}
