using System.Text.RegularExpressions;
using TownOfHost;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}

// 設定: 対象の役にだけ、OFFの状態で1つ付く
var chance = new OptionItem(6000, "Penguin", 0, TabGroup.ImpostorRoles, false);
Options.CustomRoleSpawnChances[CustomRoles.Penguin] = chance;
Options.CustomRoleSpawnChances[CustomRoles.Puppeteer] = new OptionItem(6100, "Puppeteer", 0, TabGroup.ImpostorRoles, false);
var info = new SimpleRoleInfo { ClassType = typeof(PenguinStub), RoleName = CustomRoles.Penguin };
RoleKillCooldownOption.Create(info);
RoleKillCooldownOption.Create(info);
RoleKillCooldownOption.Create(new() { ClassType = typeof(PuppeteerStub), RoleName = CustomRoles.Puppeteer });
RoleKillCooldownOption.Create(new() { ClassType = typeof(OtherStub), RoleName = CustomRoles.Stealth });
RoleKillCooldownOption.Create(null);
var option = (OffFloatOptionItem)OptionItem.AllOptions.Single(o => o.Name == "KillCooldown");
Check(option.Id == 8_100_000 + (int)CustomRoles.Penguin && option.Parent == chance && option.ParentRole == CustomRoles.Penguin, "番号と親");
Check(Logger.Warnings.Count == 0, "エラーなし");

// 値: OFF → 0 → 0.5 → … → 180 → OFF
IKiller penguin = new PenguinStub();
Check(option.IsOff && option.GetString() == "ColoredOff" && option.GetValueString(false) == "×" && penguin.CalculateKillCooldown() == 25f, "初期値はOFFで、共通のキルクール");
Options.DefaultKillCooldown = 40f;
Check(penguin.CalculateKillCooldown() == 40f, "OFFの間は部屋の設定に付いていく");
option.SetValue(1);
Check(!option.IsOff && option.GetString() == "0秒" && penguin.CalculateKillCooldown() == 0f, "0秒はOFFと別");
option.SetValue(2);
Check(penguin.CalculateKillCooldown() == 0.5f, "0.5刻み");
for (var seconds = 0f; seconds <= 180f; seconds += 0.5f)
{
    option.SetValue(option.Rule.GetNearestIndex(seconds)); // 数字を打って決める時・一括設定と同じ計算
    Check(penguin.CalculateKillCooldown() == seconds && !option.IsOff, $"{seconds}秒");
}
option.SetValue(option.CurrentValue + 1);
Check(option.IsOff, "180の次はOFFに戻る");
option.SetValue(-1);
Check(option.GetFloat() == 180f, "OFFの前は180");
Check(((IKiller)new PuppeteerStub()).CalculateKillCooldown() == 40f && RoleKillCooldownOption.Resolve(null, 7f) == 7f, "ほかの役には効かない");

// 対象の一覧: 自分のキルクール設定を持たないインポスターが、もれなく・余分なく入っている
var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "TownOfHost.csproj"))) root = Path.GetDirectoryName(root)!;
// キルボタンで直接キルしない・キルクールの設定が別の名前である・設定をまとめて持つ役
var skip = new[] { "Conjurer", "Alien", "AlienHijack", "Assassin", "CardSlasher", "EvilSanta", "Rocket", "Destroyer" };
var missing = new List<string>();
foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "Roles/Impostor"), "*.cs"))
{
    var text = File.ReadAllText(path);
    var name = Regex.Match(text, @"^\s*CustomRoles\.(\w+),\s*$", RegexOptions.Multiline).Groups[1].Value;
    if (name == "" || skip.Contains(name) || path.Contains("Test ") || !Regex.IsMatch(text, @"class \w+[^\n]*\b(IKiller|IImpostor)\b")) continue;
    var own = Regex.IsMatch(text, @"Create\(\s*RoleInfo,\s*\d+,\s*[\w.]*(KillCool|KillCD)\w*", RegexOptions.IgnoreCase) && name is not ("BountyHunter" or "Evilgambler" or "EvilStandMaster"); // 当たり外れの後の秒数・短縮する秒数だけを持つ役
    var target = Enum.TryParse<CustomRoles>(name, out var role) && RoleKillCooldownOption.Targets.Contains(role);
    if (own == target) missing.Add($"{name}(設定あり={own})");
    if (target) Check(!text.Contains("CalculateKillCooldown()") || text.Contains("RoleKillCooldownOption.Resolve(this"), $"{name} が設定を使う");
}
Check(missing.Count == 0, "一覧と合わない: " + string.Join(" ", missing));
Check(RoleKillCooldownOption.Targets.Contains(CustomRoles.Warlock) && RoleKillCooldownOption.Targets.Contains(CustomRoles.Stealth) && !RoleKillCooldownOption.Targets.Contains(CustomRoles.Puppeteer), "頼まれた役");
Check(File.ReadAllText(Path.Combine(root, "Roles/Core/Interfaces/IKiller.cs")).Contains("CalculateKillCooldown() => RoleKillCooldownOption.Resolve(this, Options.DefaultKillCooldown);"), "共通の決め方");
Console.WriteLine($"RoleKillCooldown: {passed} passed");

class PenguinStub : IKiller { }
class PuppeteerStub : IKiller { }
class OtherStub : IKiller { }
