using System.Text.RegularExpressions;
using TownOfHost.Roles.Impostor;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}
string Join(IEnumerable<byte> ids) => string.Join(",", ids);

// 復活させる人の選び方: 新しい死体から、設定の人数まで
Check(Join(YamikaiRules.Choose(new byte[] { 1, 2, 3 }, new() { 1, 2, 3 }, 2)) == "3,2", "新しい死体から");
Check(Join(YamikaiRules.Choose(new byte[] { 3, 1, 2 }, new() { 3, 1, 2 }, 1)) == "2", "1人だけ");
Check(Join(YamikaiRules.Choose(new byte[] { 1, 2 }, new() { 1, 2 }, 14)) == "2,1", "死体が最大人数より少ない");
Check(YamikaiRules.Choose(Array.Empty<byte>(), new() { 1, 2 }, 14).Count == 0, "死体が無ければ誰も選ばない");
Check(Join(YamikaiRules.Choose(new byte[] { 5, 4, 9 }, new() { 9 }, 3)) == "9,4,5", "記録に無い死体は一番あと");
Check(Join(YamikaiRules.Choose(new byte[] { 2 }, new() { 1, 2, 3 }, 3)) == "2", "死体が残っていない人は選ばない");

// 登録: 既存の番号と重なっていないか、文言がそろっているか
var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "TownOfHost.csproj"))) root = Path.GetDirectoryName(root)!;
string Read(string path) => File.ReadAllText(Path.Combine(root, path));
var role = Read("Roles/Impostor/Yamikai.cs");
Check(role.Contains("1004100,"), "設定の番号");
var owners = Directory.EnumerateFiles(Path.Combine(root, "Roles"), "*.cs", SearchOption.AllDirectories)
    .Where(path => Regex.IsMatch(File.ReadAllText(path), @"\b10041\d\d\b")).Select(Path.GetFileName).ToArray();
Check(owners.Length == 1 && owners[0] == "Yamikai.cs", "設定の番号を使っているのは闇飼いだけ");
Check(Regex.Matches(Read("Roles/Core/CustomRoleManager.cs"), @"=\s*420\s*,").Count == 1, "役の番号");
var csv = Read("Resources/string.csv");
foreach (Match key in Regex.Matches(role, "GetString\\(\"(Yamikai\\w*)\"\\)"))
    Check(csv.Contains($"\n\"{key.Groups[1].Value}\",\""), $"文言 {key.Groups[1].Value}");
foreach (var key in new[] { "Yamikai", "YamikaiInfo", "YamikaiInfoLong", "YamikaiUses", "YamikaiNeedKills", "YamikaiNotify", "YamikaiNotifyTiming", "YamikaiMax", "YamikaiNow", "YamikaiMeeting" })
    Check(Regex.Matches(csv, $"\n\"{key}\",\"").Count == 1, $"文言 {key}");
Check(csv.Contains("君たちを自分たちの陣営として迎え入れてやろう"), "イントロ");
Check(role.Contains("OptionName.YamikaiUses, new(0, 99, 1), 1,") && role.Contains("OptionName.YamikaiNeedKills, new(0, 14, 1), 2,")
    && role.Contains("new(0f, 180f, 0.5f), 45f,") && role.Contains("OptionName.YamikaiMax, new(1, 14, 1), 2,"), "設定の範囲と初期値");

// ペスト医師のキルクール
var plague = Read("Roles/Neutral/PlagueDoctor.cs");
Check(plague.Contains("Create(RoleInfo, 19, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)"), "ペスト医師のキルクールの範囲と初期値");
Check(Regex.Matches(plague, @"Create\w*\(RoleInfo, 19,").Count == 1, "ペスト医師の設定の番号が重ならない");
Check(plague.Contains("CalculateKillCooldown() => OptionKillCooldown.GetFloat()"), "ペスト医師のキルクールを使う");

Console.WriteLine($"Yamikai: {passed} passed");
