using System.Text.RegularExpressions;
using TownOfHost.Roles.Neutral;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}

// シールド: 枚数の分だけ防いで消える。時間が切れても消える
var shields = new LuciferShields(0);
Check(!shields.Has(1, 0f) && !shields.Use(1, 0f), "貼る前");
Check(shields.Give(1, 0f, 15f, 2, 3) && shields.Has(1, 14.9f) && !shields.Has(1, 15f), "時間");
Check(shields.Use(1, 1f) && shields.Left(1) == 1 && shields.Use(1, 2f) && !shields.Has(1, 2f) && !shields.Use(1, 2f), "枚数");
Check(shields.Give(1, 0f, 0f, 2, 3) && !shields.Has(1, 0f) && shields.RemoveExpired(0f) && !shields.RemoveExpired(0f), "0秒はすぐ消える");
// 最大人数: 自分は数えない。貼ってある人への貼り直しは、いっぱいでもできる
Check(shields.Give(0, 0f, 10f, 1, 2) && shields.Give(1, 0f, 10f, 2, 2) && shields.Give(2, 0f, 10f, 2, 2), "2人と自分");
Check(shields.Guarded(1f) == 2 && !shields.Give(3, 1f, 10f, 2, 2) && !shields.Has(3, 1f), "いっぱい");
Check(shields.Use(1, 1f) && shields.Give(1, 5f, 10f, 2, 2) && shields.Left(1) == 2 && shields.Has(1, 14f), "貼り直し");
Check(shields.Give(0, 5f, 10f, 3, 2) && shields.Left(0) == 3, "いっぱいでも自分には貼れる");
Check(shields.Give(3, 11f, 10f, 2, 2) && shields.Guarded(11f) == 2, "切れた分だけ空く");
Check(shields.Clear() && !shields.Clear() && shields.All.Count == 0, "全部消す");

// 堕ちる: 吊られるか、決めた数以上の票
Check(LuciferRules.Falls(true, 0, 3) && LuciferRules.Falls(false, 3, 3) && LuciferRules.Falls(false, 9, 3) && !LuciferRules.Falls(false, 2, 3), "堕ちる条件");

// 矢印: 8方向と、すぐ近く
var ways = new (float x, float y, string mark)[] { (5, 0, "→"), (5, 5, "↗"), (0, 5, "↑"), (-5, 5, "↖"), (-5, 0, "←"), (-5, -0.01f, "←"), (-5, -5, "↙"), (0, -5, "↓"), (5, -5, "↘"), (1, 1, "・"), (0, 0, "・") };
foreach (var (x, y, mark) in ways) Check(LuciferRules.Arrow(x, y) == mark, $"矢印 {x},{y}");

// 視野: 足した分だけ広がり、停電で狭くなる割合はそのまま
Check(Math.Abs(LuciferRules.AddVision(0.5f, 0.5f, 1f) - 1.5f) < 0.001f && Math.Abs(LuciferRules.AddVision(0.1f, 0.5f, 1f) - 0.3f) < 0.001f
    && LuciferRules.AddVision(0f, 0f, 1f) == 1f && LuciferRules.AddVision(0.5f, 0.5f, 0f) == 0.5f, "視野");

static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here()), "..", ".."));
string Read(string path) => File.ReadAllText(Path.Combine(root, path)).Replace("\r\n", "\n");
var csv = Read("Resources/string.csv");
var lucifer = Read("Roles/Neutral/Lucifer.cs");
var satan = Read("Roles/Neutral/Satan.cs");

// 文章: 使っている名前がすべて1つずつあり、日本語と英語が入っている
var keys = Regex.Matches(lucifer, "\\bLucifer(?:Guard|Self|Phantom|Max|Sync|Fall)\\w+").Select(m => m.Value)
    .Concat(Regex.Matches(satan[satan.IndexOf("enum OptionName")..satan.IndexOf("SetupOptions")], "\\bSatan\\w+").Select(m => m.Value))
    .Concat(new[] { "Lucifer", "LuciferInfo", "LuciferInfoLong", "Satan", "SatanInfo", "SatanInfoLong", "SatanAnnouncement" }).Distinct().ToArray();
Check(keys.Length == 28, $"文の数 {keys.Length}");
foreach (var key in keys)
{
    var rows = Regex.Matches(csv, $"^\"{key}\",\"([^\"]+)\",\"([^\"]+)\",", RegexOptions.Multiline);
    Check(rows.Count == 1, $"{key} の文が1つある");
}

// 設定: 番号が重ならず、ほかの役の設定に使う番号(+90〜)にも入らない
var ids = Regex.Matches(lucifer + satan, "(?:Seconds\\(|Create\\((?:RoleInfo|lucifer), )(\\d+),").Select(m => int.Parse(m.Groups[1].Value)).ToList();
Check(ids.Count == 21 && ids.Distinct().Count() == 21 && ids.Min() == 10 && ids.Max() == 41, $"設定の番号 {ids.Count}");
var reserved = Regex.Matches(lucifer + satan, "OptionId = (\\d+);").Select(m => int.Parse(m.Groups[1].Value)).ToArray();
Check(reserved.SequenceEqual(new[] { 1003890, 1003891, 1003892, 1003990, 1003991, 1003992, 1003993 }) && Read("Roles/Neutral/Obolus.cs").Contains("role == CustomRoles.Satan ? 1003992 :"), "ほかの役の設定に使う番号");

// 勝利判定: ほかの陣営の人数勝利は、サタンが生きている間は起きない
var end = Read("Patches/GameEndPredicate/NormalGameEndPredicate.cs");
var live = end[end.IndexOf("int SatanAlive = 0;")..];
Check(Regex.Matches(live, "LessThanAlive == 0").Count == Regex.Matches(live, "SatanAlive == 0").Count + 1, "全陣営の条件");
Check(live.Contains("case CountTypes.Satan: SatanAlive++; break;") && live.Contains("FoxAndCrew <= SatanAlive)"), "人数の数え方");
Console.WriteLine($"Lucifer.Tests: {passed} passed");
