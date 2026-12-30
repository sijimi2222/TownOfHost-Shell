using System.Text.RegularExpressions;
using TownOfHost.Roles.Neutral;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}
var rng = new Random(7);
int Next(int max) => rng.Next(max);

// 項目: 11種類。番号は通信の並び順なので変えない
Check(GambleDice.Stats.Length == 11 && (int)GambleStat.Attack == 0 && (int)GambleStat.Knowledge == 10, "項目の番号");
Check(Enum.GetValues<GambleCount>().Length == 6 && (int)GambleCount.Hijacker == 5, "人数の番号");

// 出目: 1〜100がすべて出て、範囲を外れない
var dice = new GambleDice();
Check(!dice.Rolled && !dice.Knows(0), "振る前");
var seen = GambleDice.Stats.ToDictionary(s => s, _ => new HashSet<int>());
for (var i = 0; i < 5000; i++) { dice.Roll(Next); foreach (var s in GambleDice.Stats) seen[s].Add(dice[s]); }
foreach (var s in GambleDice.Stats) Check(seen[s].Count == 100 && seen[s].Min() == 1 && seen[s].Max() == 100, $"{s} の出目");
Check(dice.Rolled, "振った後");

// 能力値: 端の値に届く・大きい目ほど有利・刻みに合う
var ranges = new (GambleStat stat, float min, float max, float step, bool low)[]
{
    (GambleStat.Attack, 0, 10, 1f, false), (GambleStat.Defense, 0, 10, 1f, false), (GambleStat.Defense, 0, 100, 1f, false),
    (GambleStat.KillSpeed, 0, 180, 0.25f, true), (GambleStat.KillSpeed, 10, 40.5f, 0.25f, true),
    (GambleStat.Vision, 0, 5, 0.05f, false), (GambleStat.Speed, 0.5f, 2.5f, 0.05f, false), (GambleStat.Speed, 1f, 1f, 0.05f, false),
};
foreach (var (stat, min, max, step, low) in ranges)
{
    float? before = null;
    for (var roll = 1; roll <= 100; roll++)
    {
        dice[stat] = roll;
        var value = dice.Value(stat, min, max, step, low);
        Check(value >= min && value <= max, $"{stat} {roll} の範囲");
        Check(Math.Abs(value / step - Math.Round(value / step)) < 0.01, $"{stat} {roll} の刻み");
        Check(value == dice.Value(stat, max, min, step, low), "最低値と最大値が逆でも同じ");
        if (before is { } b) Check(low ? value <= b : value >= b, $"{stat} {roll} は大きい目ほど有利");
        before = value;
    }
    dice[stat] = 1; Check(dice.Value(stat, min, max, step, low) == (low ? max : min), $"{stat} 1");
    dice[stat] = 100; Check(dice.Value(stat, min, max, step, low) == (low ? min : max), $"{stat} 100");
}

// 成功率: 出目がそのまま%になる。100は必ず成功する
foreach (var rate in new[] { 1, 34, 74, 100 })
{
    dice[GambleStat.HitRate] = rate;
    Check(Enumerable.Range(0, 100).Count(r => dice.Succeeds(GambleStat.HitRate, _ => r)) == rate, $"成功率 {rate}");
}
// 知識: 必要な数ちょうどで分かる
dice[GambleStat.Knowledge] = 50;
Check(dice.Knows(50) && dice.Knows(0) && !dice.Knows(51), "知識");

// APP: 最低値1・最大値100なら出目がそのまま確率。範囲を変えると、その間に収まる
for (var roll = 1; roll <= 100; roll++)
{
    dice[GambleStat.App] = roll;
    Check((int)dice.Value(GambleStat.App, 1, 100, 1f) == roll, $"APP {roll} は {roll}%");
    Check(dice.Value(GambleStat.App, 20, 60, 1f) is >= 20 and <= 60, $"APP {roll} の範囲");
}
Check(Enumerable.Range(0, 100).Count(r => GambleDice.Hits(53, _ => r)) == 53, "53なら53%で光る");
Check(!GambleDice.Hits(0, _ => 0) && GambleDice.Hits(100, _ => 99), "0%と100%");
// 光り方: 設定どおり。ランダムは3つとも出る
Check(GambleDice.PickShine(0, Next) == GambleShine.Yellow && GambleDice.PickShine(1, Next) == GambleShine.Rainbow && GambleDice.PickShine(2, Next) == GambleShine.Both, "光り方の設定");
Check(GambleShine.Both.HasFlag(GambleShine.Yellow) && GambleShine.Both.HasFlag(GambleShine.Rainbow) && !GambleShine.None.HasFlag(GambleShine.Yellow), "両方は、どちらも出る");
Check(Enumerable.Range(0, 3).Select(i => GambleDice.PickShine(3, _ => i)).ToHashSet().SetEquals(new[] { GambleShine.Yellow, GambleShine.Rainbow, GambleShine.Both }), "ランダムは3つから");

static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here()), "..", ".."));
string Read(string path) => File.ReadAllText(Path.Combine(root, path)).Replace("\r\n", "\n");

// 文章: 使っている名前がすべてあり、{0} などの数が日本語と英語で同じ
var csv = Read("Resources/string.csv");
var source = Read("Roles/Neutral/AllGambler.cs");
var keys = Regex.Matches(source, "\\bAllGambler[A-Z]\\w*").Select(m => m.Value).Where(k => k is not ("AllGamblerCount" or "AllGamblerName" or "AllGamblerShort"))
    .Concat(Enum.GetNames<GambleStat>().SelectMany(n => new[] { "AllGamblerName" + n, "AllGamblerRoll" + n }))
    .Concat(Regex.Matches(source, "Piece\\(\"(\\w+)\"").Select(m => "AllGamblerShort" + m.Groups[1].Value))
    .Concat(Enum.GetNames<GambleCount>().Select(n => "AllGamblerCount" + n)).Concat(new[] { "AllGambler", "AllGamblerInfo", "AllGamblerInfoLong" }).Distinct().ToArray();
Check(keys.Length > 35, "文の数");
foreach (var key in keys)
{
    var rows = Regex.Matches(csv, $"^\"{key}\",\"([^\"]*)\",\"([^\"]*)\",", RegexOptions.Multiline);
    Check(rows.Count == 1, $"{key} の文が1つある");
    string Holes(int group) => string.Join(",", Regex.Matches(rows[0].Groups[group].Value, "\\{\\d+\\}").Select(m => m.Value).OrderBy(v => v));
    Check(rows[0].Groups[2].Value != "" && Holes(1) == Holes(2), $"{key} の日本語と英語");
}
// 設定: 番号が重ならず、ほかの役の範囲(+100)に出ない
var ids = Regex.Matches(source, "(?:Whole|Decimal|Roll)\\((\\d+),|Create\\(RoleInfo, (\\d+),").Select(m => int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)).ToList();
Check(ids.Count == 37 && ids.Distinct().Count() == 37 && ids.Min() == 9 && ids.Max() < 90, "設定の番号");
var reserved = Regex.Matches(source, "OptionId = (\\d+);").Select(m => int.Parse(m.Groups[1].Value)).ToArray();
Check(reserved.SequenceEqual(new[] { 1003790, 1003791, 1003793 }) && Read("Roles/Neutral/Obolus.cs").Contains("role == CustomRoles.AllGambler ? 1003792 :"), "ほかの役の設定に使う番号");

Check(Regex.IsMatch(source, @"AllGamblerAppMin, 1, roll") && Regex.IsMatch(source, @"AllGamblerAppMax, 100, roll") && source.Contains("ShineNames, 1, false, roll") && source.Contains("name, true, false, parent)"), "初期値は今までと同じ");
// 勝利判定: ほかの陣営の人数勝利は、オールギャンブラーが生きている間は起きない
var end = Read("Patches/GameEndPredicate/NormalGameEndPredicate.cs");
var live = end[end.IndexOf("int AllGamblerAlive = 0;")..];
Check(Regex.Matches(live, "LessThanAlive == 0").Count == Regex.Matches(live, "AllGamblerAlive == 0").Count + 1, "全陣営の条件");
Check(live.Contains("case CountTypes.AllGambler: AllGamblerAlive++; break;") && live.Contains("FoxAndCrew <= AllGamblerAlive)"), "人数の数え方");
Console.WriteLine($"AllGambler.Tests: {passed} passed");
