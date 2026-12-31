using TownOfHost.Modules;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}

// 相手の番号
for (int id = 0; id < 255; id++)
{
    var parts = SecretChatText.Command((byte)id, "あ い").Split(' ');
    Check(parts[0] == "/cmd" && parts[1] == "pm" && SecretChatText.TryParseTarget(parts[2], out var back) && back == id, $"番号 {id}");
    Check(string.Join(" ", parts.Skip(3)) == "あ い", "本文の空白");
}
foreach (var bad in new[] { null, "", "#", "赤", "3", "#256", "#-1", "#1a", "# 1", "#0001" }) Check(!SecretChatText.TryParseTarget(bad, out _), $"番号でない {bad}");

// 送る文か
Check(SecretChatText.IsSecretBody("こんにちは") && SecretChatText.IsSecretBody(" a/b"), "普通の文");
foreach (var other in new[] { null, "", "  ", "/h", " /cmd sc a" }) Check(!SecretChatText.IsSecretBody(other), $"秘匿で送らない {other}");

// 届いた形: 普通のサーバーは名前と本文が別、公式サーバーは全部が名前の欄に入る
const string title = "<align=\"left\"><#ff0000>システムメッセージ</color>";
foreach (var name in new[] { "うぃーん", "a] b", "スペラン2　抜け回線", "x : y" })
    foreach (var body in new[] { "見た？", "a : b", "[個人] x", "1\n2" })
    {
        void Both(string text, bool wantSent)
        {
            foreach (var (n, b) in new[] { (title, "<align=\"left\"><size=70%>" + text), (title + "\n<size=70%><#ffffff>" + text, " ") })
            {
                Check(SecretChatText.TryRead(n, b, out var sent, out var other, out var message) && sent == wantSent, $"読める {text}");
                if (!name.Contains(']') && !name.Contains(" : ")) Check(other == name && message == body, $"中身 {text} -> {other}/{message}");
            }
        }
        Both(SecretChatText.Sent(name, body), true);
        Both(SecretChatText.Received(name, body), false);
    }
// 名前に色が付いていても読める
Check(SecretChatText.TryRead(title, SecretChatText.Sent("<#fff>A</color>", "b"), out _, out var plain, out _) && plain == "A", "色つきの名前");
// ふつうの人が真似して打っても秘匿に見せない。ほかのシステムメッセージも触らない
Check(!SecretChatText.TryRead("うぃーん", "[個人] A : b", out _, out _, out _), "真似");
Check(!SecretChatText.TryRead(title, "試合の設定 [個人] A : b", out _, out _, out _), "文の途中");
Check(!SecretChatText.TryRead(title, "個人メッセージは現在OFFです。", out _, out _, out _) && !SecretChatText.TryRead(null, null, out _, out _, out _), "ほかの文");

// 陣営チャット: 前からある全部の形 (ホストが打った時・参加者が打った時) が、公式サーバーでもほかのサーバーでも読める
foreach (var (left, right) in new[] { ("★", "★"), ("☆", "☆"), ("Φ", "Φ"), ("O", "O"), ("$", "$"), ("%", "%"), ("&", "&"), ("♥", "♥"), ("∈", "∈"), ("∈", "∋"), ("Ψ", "Ψ"), ("#", "#"), ("♡", "♡") })
    foreach (var name in new[] { "うぃーん", "アチド 元硫化水素", "O$#", "Φ" })
        foreach (var said in new[] { "うん", "1\n2", "a : b", "<b>x</b>" })
            foreach (var (open, close) in new[] { ("<#00b4ebff>", "</color>"), ("<#00b4eb>", "</line-height>"), ("<#00b4ebff>", "</line-height></color>") })
            {
                var head = $"<align=\"left\">{open}{left}<#c61111ff>{name}</color>{right}{close}";
                foreach (var (n, b) in new[] { ($"{head}\n<size=70%><#ffffff><mark=#00C3FF20>{said}</mark>", " "), (head, $"<align=\"left\"><size=70%><mark=#00C3FF20>{said}</mark>") })
                {
                    Check(SecretChatText.TryReadGroup(n, b, out var line) && line == new SecretChatText.GroupLine(left[0], name, "00b4eb", "c61111", said), $"陣営の文 {left}{name}{said}");
                    Check(SecretChatText.IsSecret(n, b), "送り直す文");
                }
            }
Check(!SecretChatText.TryReadGroup("Φうぃーん\nΦ", "<mark=#00C3FF20>うん</mark>", out _) && !SecretChatText.TryReadGroup("<#00b4eb>Φあ</color>Φ", "<mark=#00C3FF20>うん</mark>", out _), "陣営の真似");
Check(!SecretChatText.TryReadGroup("<align=\"left\"><#00b4eb>【あなたの役職】</color>\n<size=70%><#ffffff><mark=#00C3FF20>ジャッカル</mark>", " ", out _)
    && !SecretChatText.TryReadGroup("<align=\"left\"><#00b4eb>Φあ</color>Φ\n<size=70%><#ffffff>うん", " ", out _) && !SecretChatText.TryReadGroup(null, null, out _), "陣営でないシステムの文");
Check(SecretChatText.IsSecret(title, SecretChatText.Sent("A", "b")) && !SecretChatText.IsSecret(title, "役職の説明") && !SecretChatText.IsSecret(title + "\n役職の説明", " "), "説明の文は今までどおり");

// 一覧: 全員分の枠があり、15人の部屋でも3列5段まで
for (int people = 0; people <= 14; people++)
{
    var (columns, rows) = SecretChatText.Grid(people);
    Check(columns * rows >= people && columns <= 3 && rows <= 5, $"並び {people}");
}

// 練習相手 (ダミー): 「/cmd bot 5」の人数と、返事の文
foreach (var (text, count, called, team) in new (string, int, string, string)[] { ("1", 1, null, null), (" 5 ", 5, null, null), ("14", 14, null, null), ("0", 1, "0", null), ("15", 1, "15", null),
    ("みどり", 1, "みどり", null), ("みどり さん", 1, "みどり さん", null), ("5人", 1, "5人", null), ("", 1, null, null), (null, 1, null, null), ("3 インポスター", 3, null, "Impostor"),
    ("3\u3000ジャッカル", 3, null, "Jackal"), ("みどり Impostor", 1, "みどり", "Impostor"), ("インポスター", 1, null, "Impostor"), ("インポスター さん", 1, "インポスター さん", null) })
    Check(PracticeDummyText.Parse(text) == (count, called, team), $"ダミーの指定 {text}");
// 陣営チャット: 前からある命令の読み方 (空白で区切り、「/」で始まる言葉を捨ててつなげる) でも、文が欠けない
foreach (var said in new[] { "こんにちは", "a b  c", " 前後 ", "見た? /kill も", "1\n2" })
    foreach (var kind in new[] { "sc", "lc", "tc", "cc", "fc", "rj" })
    {
        var words = ("/cmd " + SecretChatText.GroupCommand(kind, said)[1..]).Split(' ');
        Check(words.Length == 3 && words[1] == kind && string.Concat(words.Skip(2).Where(word => !word.StartsWith("/"))) == string.Concat(said.Trim().Select(letter => char.IsWhiteSpace(letter) ? '\u3000' : letter)), $"陣営 {kind} {said}");
    }
foreach (var roll in new[] { 0, 1, 2, 3, int.MaxValue, int.MinValue, -1 })
{
    foreach (var said in new[] { "こんにちは", "青が怪しい", "見た？", "ほんと?", "", null })
    {
        var reply = PracticeDummyText.Reply(said, roll);
        // 返事も普通の文として届き、命令として動いたり、読み取りに失敗したりしない
        Check(SecretChatText.IsSecretBody(reply), $"返事 {said} {roll}");
        Check(SecretChatText.TryRead(title, SecretChatText.Received("ダミー1", reply), out var sent, out var who, out var body) && !sent && who == "ダミー1" && body == reply, $"返事が読める {said} {roll}");
    }
    Check(SecretChatText.IsSecretBody(PracticeDummyText.Greeting(roll)), $"最初の一言 {roll}");
}
Check(PracticeDummyText.Reply("青が怪しい", 0) != PracticeDummyText.Reply("こんにちは", 0) && PracticeDummyText.Reply("青が怪しい？", 0) == PracticeDummyText.Reply("見た？", 0), "聞かれた事に合う返事");
Console.WriteLine($"SecretChat.Tests passed: {passed}");
