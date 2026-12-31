using System.Text.RegularExpressions;
using TownOfHost.Roles.Core;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}

// 福袋の中身: 全部の目を1回ずつ引くと、設定した割合ちょうどになる
int[] Count(int great, int good, int bad, int bomb)
{
    var counts = new int[4];
    for (int roll = 0; roll < LuckyBagRules.Total(great, good, bad, bomb); roll++) counts[(int)LuckyBagRules.Draw(roll, great, good, bad, bomb)]++;
    return counts;
}
Check(Count(15, 55, 30, 0).SequenceEqual(new[] { 15, 55, 30, 0 }), "ナイスの割合");
Check(Count(0, 20, 50, 30).SequenceEqual(new[] { 0, 20, 50, 30 }), "イビルの割合");
Check(Count(100, 100, 5, 0).SequenceEqual(new[] { 100, 100, 5, 0 }), "足して100でない割合");
Check(Count(0, 0, 0, 100)[3] == 100, "必ず爆発");
Check(LuckyBagRules.Draw(0, 0, 0, 0, 0) == LuckyBagResult.Good, "全部0なら当たり");
Check(string.Concat(Enumerable.Range(0, 7).Select(n => LuckyBagRules.GainsByTask(n, 2) ? 'o' : 'x')) == "xxoxoxo", "タスク2つごとに1つ");

// 命令の読み取り
foreach (var (text, command, expected) in new[]
{
    ("/cmd 開ける", NewYearCommand.Open, ""), ("/開ける", NewYearCommand.Open, ""), (" /cmd /あける ", NewYearCommand.Open, ""), ("/CMD OpenBag", NewYearCommand.Open, ""),
    ("/cmd 捨てる", NewYearCommand.Discard, ""), ("/すてる", NewYearCommand.Discard, ""),
    ("/cmd 年賀状 3 あけまして おめでとう", NewYearCommand.Card, "3|あけまして|おめでとう"), ("/cmd　かるた　３　シェリフ", NewYearCommand.Karuta, "３|シェリフ"),
    ("開ける", NewYearCommand.None, ""), ("/cmd", NewYearCommand.None, ""), ("/", NewYearCommand.None, ""), ("/cmd sc 開ける", NewYearCommand.None, ""), ("", NewYearCommand.None, ""), (null, NewYearCommand.None, ""),
})
    Check(NewYearRules.Parse(text, out var got) == command && (command == NewYearCommand.None || string.Join("|", got) == expected), $"命令「{text}」");
Check(NewYearRules.TryNumber("３", out var three) && three == 3 && NewYearRules.TryNumber("12", out _) && !NewYearRules.TryNumber("赤", out _) && !NewYearRules.TryNumber(null, out _), "番号");

// 餅がつまっている間に止める物
foreach (var talk in new[] { "こんにちは", "/sc 作戦", "/cmd pm 3 ひみつ", "/cmd LC すき", "/cmd 年賀状 3 文" }) Check(NewYearRules.IsTalk(talk), $"止める「{talk}」");
foreach (var other in new[] { "", "  ", null, "/cmd h", "/cmd bt 3 シェリフ", "/cmd 開ける", "/cmd candy 1" }) Check(!NewYearRules.IsTalk(other), $"止めない「{other}」");

// かるた: 1会議1枚、お手つきで次の会議を休む
var karuta = new KarutaState();
karuta.BeginMeeting(1);
Check(karuta.CanTry(1), "最初の会議は取れる");
karuta.Take(3);
Check(!karuta.CanTry(1) && karuta.CanTry(2) && karuta.Taken.Contains(3), "1会議に取れる数");
karuta.BeginMeeting(1);
Check(karuta.CanTry(1), "次の会議でまた取れる");
karuta.Failed = true;
Check(!karuta.CanTry(1), "お手つきした会議の残り");
karuta.BeginMeeting(1);
Check(!karuta.CanTry(1), "次の会議は休み");
karuta.BeginMeeting(1);
Check(karuta.CanTry(1) && karuta.Taken.Count == 1, "その次は取れる。札は減らない");
karuta.Failed = true;
karuta.BeginMeeting(0);
Check(karuta.CanTry(1), "休みなしの設定");

// 登録
var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "TownOfHost.csproj"))) root = Path.GetDirectoryName(root)!;
string Read(string path) => File.ReadAllText(Path.Combine(root, path));
var csv = "\n" + Read("Resources/string.csv").TrimStart('\uFEFF').Replace("\r", "");
var roles = new (string Name, string Folder, int Role, int Config)[]
{
    ("NiceFukubukuro", "Crewmate", 421, 1004200), ("EvilFukubukuro", "Impostor", 422, 1004300), ("MochiMaker", "Impostor", 423, 1004400),
    ("JoyaBell", "Impostor", 424, 1004500), ("Nengajo", "Crewmate", 425, 1004600), ("KarutaMaster", "Neutral", 426, 1004700),
};
var all = Directory.EnumerateFiles(Path.Combine(root, "Roles"), "*.cs", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllText);
var manager = Read("Roles/Core/CustomRoleManager.cs");
var display = Read("Patches/GameOptions/RoleSettingsDisplay.cs");
var readings = Read("Modules/RoleSettingsReadings.cs");
int previous = -27;
foreach (var (name, folder, id, config) in roles)
{
    var source = Read($"Roles/{folder}/{name}.cs");
    Check(source.Contains($"{config},") && source.Contains("isNewRole: true"), $"{name} の設定の番号");
    var owners = all.Where(file => Regex.IsMatch(file.Value, $@"\b{config / 100}\d\d\b")).Select(file => Path.GetFileName(file.Key)).ToArray();
    Check(owners.Length == 1 && owners[0] == $"{name}.cs", $"{name} の設定の番号を使っているのは1つだけ: {string.Join(",", owners)}");
    Check(Regex.Matches(manager, $@"\b{name}\s*=\s*{id}\s*,").Count == 1 && Regex.Matches(manager, $@"=\s*{id}\s*,").Count == 1, $"{name} の役の番号");
    Check(readings.Contains($"[\"{name}\"]"), $"{name} の読み");
    int rank = int.Parse(Regex.Match(display, $"\"{name}\" => (-\\d+)").Groups[1].Value);
    Check(rank < previous || name == "EvilFukubukuro" && rank == previous, $"{name} は前の新しい役より上");
    previous = rank;
    foreach (var key in new[] { name, name + "Info", name + "InfoLong" }) Check(Regex.Matches(csv, $"\n\"{key}\",\"").Count == 1, $"文言 {key}");
    var numbers = Regex.Matches(source, @"Create\(RoleInfo, (\d+),").Select(match => match.Groups[1].Value).ToArray();
    Check(numbers.Length == numbers.Distinct().Count(), $"{name} の設定の番号が重ならない");
}
// 使っている文言と設定名が、全部ある
var files = roles.Select(role => $"Roles/{role.Folder}/{role.Name}.cs").Concat(new[] { "Roles/Core/LuckyBagRole.cs", "Modules/LuckyBag.cs", "Modules/NewYearCommands.cs" });
foreach (var key in files.SelectMany(file => Regex.Matches(Read(file), "\"((?:LuckyBag|Fukubukuro|MochiMaker|JoyaBell|Nengajo|KarutaMaster|NewYear)\\w+)\"").Select(match => match.Groups[1].Value)
             .Concat(Regex.Matches(Read(file), @"OptionName\.(\w+)").Select(match => match.Groups[1].Value))).Distinct()
             .Where(key => key is not ("NewYearNotice")))
    Check(csv.Contains($"\n\"{key}\",\""), $"文言 {key}");
foreach (var key in new[] { "DeathReason.LuckyBag", "DeathReason.Mochi" }) Check(csv.Contains($"\n\"{key}\",\""), $"死因 {key}");
Check(Regex.IsMatch(Read("main.cs"), @"LuckyBag = 43,\s*Mochi = 44,") && Read("main.cs").Contains("KarutaMaster = CustomRoles.KarutaMaster,"), "死因と勝利の番号");
// ニュートラルが増えても、前からある設定の番号がずれない
Check(Read("Roles/Crewmate/Sheriff.cs").Contains("Neutral.KarutaMaster.SheriffOptionId") && Read("Roles/Crewmate/SwitchSheriff.cs").Contains("Neutral.KarutaMaster.SwitchSheriffOptionId")
    && Read("Roles/AddOns/Neutral/Faction.cs").Contains("not CustomRoles.KarutaMaster"), "シェリフとファクションの設定の番号");
// どちらの福袋でも、受け取った人への文は同じ所から出る
Check(!Read("Roles/Impostor/EvilFukubukuro.cs").Contains("LuckyBagArrived") && !Read("Roles/Crewmate/NiceFukubukuro.cs").Contains("LuckyBagArrived"), "福袋が届いた時の文は共通");

Console.WriteLine($"NewYear: {passed} passed");
