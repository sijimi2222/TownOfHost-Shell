using System.Text.RegularExpressions;
using TownOfHost.Roles.AddOns.Common;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}
var rng = new Random(11);
int Next(int max) => rng.Next(max);

// 貫通: キルパワーの数だけ抽選する
Check(Enumerable.Range(0, 100).Count(r => GambleGuardRules.Pierced(5, 1, _ => r)) == 5, "5%");
foreach (var power in new[] { -1, 0, 1, 2, 3, 10 })
{
    var calls = 0;
    Check(!GambleGuardRules.Pierced(5, power, _ => { calls++; return 99; }) && calls == Math.Max(1, power), $"キルパワー{power}の抽選回数");
}
var rolls = new Queue<int>(new[] { 50, 4 });
Check(GambleGuardRules.Pierced(5, 2, _ => rolls.Dequeue()), "2回目で当たっても貫通");
Check(GambleGuardRules.Pierced(100, 1, _ => 99) && !GambleGuardRules.Pierced(1, 1, _ => 1), "100%と1%");
double Rate(int power) => Enumerable.Range(0, 200000).Count(_ => GambleGuardRules.Pierced(5, power, Next)) / 2000.0;
Check(Math.Abs(Rate(1) - 5) < 0.3 && Math.Abs(Rate(2) - 9.75) < 0.4 && Math.Abs(Rate(3) - 14.26) < 0.5, "キルパワーごとの確率");

// 道連れ: 重ならない・多すぎない・足りなければいる分だけ・だれでも選ばれる
var people = Enumerable.Range(1, 6).ToArray();
for (var count = 0; count <= 14; count++)
{
    var picked = GambleGuardRules.Pick(people, count, Next);
    Check(picked.Count == Math.Min(count, 6) && picked.Distinct().Count() == picked.Count && picked.All(people.Contains), $"{count}人");
}
Check(GambleGuardRules.Pick(Array.Empty<int>(), 3, Next).Count == 0, "相手がいない");
Check(Enumerable.Range(0, 500).SelectMany(_ => GambleGuardRules.Pick(people, 1, Next)).Distinct().Count() == 6, "だれでも選ばれる");

// 登録: 番号が重ならない・設定の範囲と初期値・文がそろっている
var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "TownOfHost.csproj"))) root = Path.GetDirectoryName(root)!;
string Read(string path) => File.ReadAllText(Path.Combine(root, path)).Replace("\r\n", "\n");
var source = Read("Roles/AddOns/Common/Buff/GambleGuard.cs");
var users = new[] { "Roles", "Modules", "Patches" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
    .Where(path => Regex.IsMatch(File.ReadAllText(path), @"\b938\d\d\b")).Select(Path.GetFileName).ToArray();
Check(users.Length == 1 && users[0] == "GambleGuard.cs", "設定の番号を使っているのはギャンブルガードだけ");
var ids = Regex.Matches(source, @"Id \+ (5\d)|Toggle\((5\d)").Select(m => m.Groups[1].Value + m.Groups[2].Value).ToArray();
Check(ids.Length == 8 && ids.Distinct().Count() == 8, "設定の番号が重ならない");
Check(Regex.Matches(Read("Roles/Core/CustomRoleManager.cs"), @"=\s*7016\s*,").Count == 1, "属性の番号");
Check(source.Contains("\"GambleGuardPierceChance\", new(1, 100, 1), 5,") && source.Contains("\"GambleGuardDragCount\", new(0, 14, 1), 3,"), "確率と人数の範囲・初期値");
foreach (var side in new[] { "Impostor", "Madmate", "Crewmate", "Neutral" }) Check(source.Contains($"\"GambleGuardDrag{side}\", true)"), $"{side}を巻き込むの初期値");
Check(source.Contains("\"GambleGuardOnExile\", false)"), "追放も含めるの初期値");
var csv = Read("Resources/string.csv");
foreach (var key in Regex.Matches(source, "\"(GambleGuard\\w+)\"").Select(m => m.Groups[1].Value).Concat(new[] { "GambleGuard", "GambleGuardInfo", "GambleGuardInfoLong" }).Distinct())
    Check(Regex.Matches(csv, $"\n\"{key}\",\"[^\"]+\",\"[^\"]+\",").Count == 1, $"文言 {key}");
foreach (var place in new[] { "Helpers/CustomRolesHelper.cs", "Modules/Utils/UtilsRoletext.cs", "Roles/AddOns/Addoninfo.cs", "Modules/Utils/UtilsOption.cs", "Roles/Core/CustomRoleManager.cs" })
    Check(Read(place).Contains("CustomRoles.GambleGuard"), $"{place} への登録");
// ほかのガードより後・貫通の後だけ道連れ
var core = Read("Roles/Core/CustomRoleManager.cs");
Check(core.IndexOf("ToughGuy.TryGuard(") < core.IndexOf("GambleGuard.TryGuard("), "ほかのガードを先に使う");
Check(core.Contains("deathReason is CustomDeathReason.Kill && GambleGuard.TryGuard(info)"), "防ぐのはふつうのキルだけ");
Console.WriteLine($"GambleGuard: {passed} passed");
