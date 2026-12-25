using System.Text.RegularExpressions;
using TownOfHost.Roles.Impostor;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}
var rng = new Random(7);
int Next(int max) => rng.Next(max);
byte[] Ids(params int[] ids) => ids.Select(i => (byte)i).ToArray();

// カード: 18種類。番号は通信で使うので変えない
Check(SlashCards.All.Length == 18 && !SlashCards.All.Contains(SlashCard.None), "18種類");
Check((byte)SlashCard.ShortKill == 1 && (byte)SlashCard.Countdown == 18, "番号");

// 配り方: 重ならない・人数と種類の少ない方まで・先頭の人から
var hand = new SlashCardHand();
for (var n = 1; n <= 14; n++)
    for (var people = 0; people <= 14; people++)
        for (var kinds = 0; kinds <= 18; kinds += 3)
        {
            var holders = Enumerable.Range(1, people).Select(i => (byte)i).ToArray();
            hand.Deal(SlashCards.All.Take(kinds), holders, n, Next);
            var want = Math.Min(n, Math.Min(people, kinds));
            Check(hand.Count == want && hand.Slots.Values.Distinct().Count() == want, $"{n}択 {people}人 {kinds}種");
            Check(hand.Slots.Keys.SequenceEqual(holders.Take(want)), "先頭の人から持たせる");
        }
var seen = new HashSet<SlashCard>();
for (var i = 0; i < 2000; i++) { hand.Deal(SlashCards.All, Ids(3), 1, Next); seen.Add(hand.At(3)); }
Check(seen.Count == 18, "どのカードも出る");

// 持っていた人が死んだら、まだ持っていない人へ移す
hand.Deal(SlashCards.All, Ids(1, 2, 3, 4), 2, Next);
SlashCard a = hand.At(1), b = hand.At(2);
Check(!hand.MoveFrom(Ids(1, 2, 3, 4)), "全員生きていれば変わらない");
Check(hand.MoveFrom(Ids(2, 3, 4)) && hand.At(1) == SlashCard.None && hand.At(2) == b && hand.At(3) == a, "空いている人へ移る");
Check(hand.MoveFrom(Ids(2)) && hand.Count == 1 && hand.At(2) == b, "空きがなければ減る");
hand.Clear(); Check(hand.Count == 0 && hand.At(2) == SlashCard.None, "消す");

// 位置の番号: 隠している間、本人の普通の番号はずっと古い扱い。戻したらすぐ新しい扱いになる
for (var start = 0; start < 65536; start += 251)
{
    var last = (ushort)start;
    var viewer = last;                       // 見ている人が最後に受け取った番号
    void Receive(ushort sid, bool expected, string what)
    {
        Check(HideSid.Newer(sid, viewer) == expected, $"{what} (開始 {start})");
        if (expected) viewer = sid;
    }
    ushort Real(int n) => (ushort)(last + n);
    // 見ている人の方が少し進んでいたり遅れていたりしても隠せる
    viewer = (ushort)(last + rng.Next(-20, 21));
    Receive(HideSid.Hide(last, 0), true, "隠す");
    var refreshes = 0;
    for (var sent = 1; sent <= 12000; sent += 397)   // 180秒 × 毎秒約60回でも足りる
    {
        Receive(Real(sent), false, "隠している間の普通の位置は無視される");
        Receive(HideSid.Hide(last, ++refreshes), true, "隠し直し");
    }
    var (first, second) = HideSid.Show(last, refreshes);
    Receive(first, true, "戻す1つ目");
    Receive(second, true, "戻す2つ目");
    Receive(Real(12001), true, "戻した後の普通の位置");
    Receive(Real(12002), true, "その次");
}

// 文章: カードの名前と、使っている文の名前が string.csv にある
static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here()), "..", ".."));
var csv = File.ReadAllText(Path.Combine(root, "Resources", "string.csv"));
var source = File.ReadAllText(Path.Combine(root, "Roles", "Impostor", "CardSlasher.cs"));
var keys = SlashCards.All.Select(SlashCards.NameKey).Concat(SlashCards.All.Select(c => "CardSlasherUse" + c))
    .Concat(Regex.Matches(source, "\\bCardSlasher[A-Z]\\w*").Select(m => m.Value)).Distinct().ToArray();
Check(keys.Length > 60, "文の数");
foreach (var key in keys) Check(csv.Contains($"\n\"{key}\","), $"{key} の文がある");
foreach (var card in SlashCards.All) Check(source.Contains($"SlashCard.{card}, OptionName.CardSlasherUse{card})"), $"{card} の設定がある");
Console.WriteLine($"CardSlasher.Tests: {passed} passed");
