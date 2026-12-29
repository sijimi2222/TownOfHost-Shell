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

// 一覧: 全員分の枠があり、15人の部屋でも3列5段まで
for (int people = 0; people <= 14; people++)
{
    var (columns, rows) = SecretChatText.Grid(people);
    Check(columns * rows >= people && columns <= 3 && rows <= 5, $"並び {people}");
}
Console.WriteLine($"SecretChat.Tests passed: {passed}");
