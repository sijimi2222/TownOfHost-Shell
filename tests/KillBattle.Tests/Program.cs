using System.Text.RegularExpressions;
using TownOfHost;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}
var rng = new Random(11);
int Next(int max) => rng.Next(max);
byte[] Ids(int count) => Enumerable.Range(0, count).Select(i => (byte)i).ToArray();

// ===== チームの名前 =====
Check(KillBattleRules.Teams.Length == KillBattleRules.MaxTeams, "15チーム");
Check(KillBattleRules.Teams.Select(t => t.Color).Distinct().Count() == 15 && KillBattleRules.Teams.All(t => Regex.IsMatch(t.Color, "^#[0-9a-f]{6}$")), "色が重ならない");
foreach (var (text, want) in new[] { ("1", 1), ("15", 15), ("赤", 1), ("青チーム", 2), ("RED", 1), (" pink ", 8) })
    Check(KillBattleRules.TryParseTeam(text, out var team) && team == want, $"チーム {text}");
foreach (var text in new[] { "0", "16", "-1", "999", "むらさき", "", null })
    Check(!KillBattleRules.TryParseTeam(text, out _), $"チームではない {text}");

// ===== 組分け =====
for (int people = 1; people <= 15; people++)
    for (int teams = 2; teams <= 15; teams++)
    {
        var split = KillBattleRules.RandomTeams(Ids(people), teams, Next);
        var sizes = split.Values.GroupBy(t => t).Select(g => g.Count()).ToArray();
        Check(split.Count == people && sizes.Length == Math.Min(people, teams) && sizes.Max() - sizes.Min() <= 1, $"ランダム {people}人 {teams}チーム");
    }
Check(Enumerable.Range(0, 50).Select(_ => KillBattleRules.RandomTeams(Ids(6), 2, Next)[0]).Distinct().Count() == 2, "毎回同じ組にならない");

var chosen = KillBattleRules.ChosenTeams(Ids(5), new Dictionary<byte, byte> { [0] = 3, [1] = 3, [2] = 1 }, Next);
Check(chosen[0] == 3 && chosen[1] == 3 && chosen[2] == 1, "選んだ通り");
Check(chosen[3] != chosen[4] && chosen[3] is not (1 or 3) && chosen[4] is not (1 or 3), "選ばない人は1人のチーム");
Check(KillBattleRules.ChosenTeams(Ids(15), new Dictionary<byte, byte>(), Next).Values.Distinct().Count() == 15, "だれも選ばなければ個人戦");
Check(KillBattleRules.ChosenTeams(Ids(20), new Dictionary<byte, byte>(), Next).Values.GroupBy(t => t).All(g => g.Count() <= 2), "15人を超えても入る");
Check(KillBattleRules.ChosenTeams(Ids(4), Ids(4).ToDictionary(i => i, _ => (byte)5), Next).Values.GroupBy(t => t).Select(g => g.Count()).SequenceEqual(new[] { 2, 2 }), "全員同じなら2つに分ける");
Check(KillBattleRules.ChosenTeams(Ids(1), new Dictionary<byte, byte> { [0] = 7 }, Next)[0] == 7, "1人ならそのまま");

// ===== スポーン地点 =====
var points = new (float X, float Y)[] { (0, 0), (1, 0), (100, 0), (0, 100), (2, 2) };
Check(KillBattleRules.SpreadOut(points, 3, 0).OrderBy(i => i).SequenceEqual(new[] { 0, 2, 3 }), "離れた場所を選ぶ");
Check(KillBattleRules.SpreadOut(points, 5, 4).Distinct().Count() == 5, "足りるなら重ならない");
Check(KillBattleRules.SpreadOut(points, 9, 1) is { Length: 9 } many && many.Distinct().Count() == 5, "足りなければ使い回す");

// ===== キル・復活・シールド・確定死 =====
var p = new KillBattlePlayer { Team = 1 };
Check(p.Hit(10f, 5f, 3) == KillBattleHit.Respawn && p.Waiting && p.Deaths == 1 && p.WaitEnd == 15f, "1回目は復活");
Check(p.Hit(12f, 5f, 3) == KillBattleHit.Blocked && p.Deaths == 1, "復活待ちはキルされない");
p.Revive(15f, 2, 3f, 5f);
Check(!p.Waiting && p.Shielded(15f) && p.ShieldEnd == 18f && p.BoostEnd == 20f, "シールドと加速");
Check(p.Hit(16f, 5f, 3) == KillBattleHit.Shielded && p.Shields == 1 && p.Deaths == 1, "シールドで防ぐ");
Check(p.Hit(16f, 5f, 3) == KillBattleHit.Shielded && p.Hit(16f, 5f, 3) == KillBattleHit.Respawn && p.Deaths == 2, "枚数を使い切ったらキルされる");
p.Revive(21f, 2, 3f, 5f);
Check(!p.Shielded(24f) && p.Hit(24f, 5f, 3) == KillBattleHit.Out && p.Out && !p.Waiting && p.Deaths == 3, "時間が過ぎたら切れる・3回目で確定死");
Check(p.Hit(30f, 5f, 3) == KillBattleHit.Blocked && p.Deaths == 3, "確定死の後は数えない");
var endless = new KillBattlePlayer();
for (int i = 1; i <= 50; i++) { Check(endless.Hit(i, 0f, 0) == KillBattleHit.Respawn, "回数の制限なし"); endless.Revive(i, 2, 0f, 0f); Check(!endless.Shielded(i), "シールド0秒なら無し"); }
Check(new KillBattlePlayer().Hit(0f, 5f, 1) == KillBattleHit.Out, "1回で確定死");

// ===== 順位 =====
KillBattlePlayer K(byte team, int kills, int round = 0) => new() { Team = team, Kills = kills, RoundKills = round };
Check(KillBattleRules.Leaders(new[] { K(1, 2), K(1, 2), K(2, 3) }, false).SequenceEqual(new byte[] { 1 }), "チームの合計で決まる");
Check(KillBattleRules.Leaders(new[] { K(3, 2), K(1, 2), K(2, 1) }, false).SequenceEqual(new byte[] { 1, 3 }), "同率一位");
Check(KillBattleRules.Leaders(new[] { K(1, 9, 0), K(2, 1, 1) }, true).SequenceEqual(new byte[] { 2 }), "サドンデスは始まってからの数");
Check(KillBattleRules.Leaders(Array.Empty<KillBattlePlayer>(), false).Count == 0, "だれもいない");

// ===== 矢印 =====
foreach (var (x, y, want) in new[] { (9f, 0f, "→"), (9f, 9f, "↗"), (0f, 9f, "↑"), (-9f, 9f, "↖"), (-9f, 0f, "←"), (-9f, -0.01f, "←"), (-9f, -9f, "↙"), (0f, -9f, "↓"), (9f, -9f, "↘"), (1f, 1f, "・") })
    Check(KillBattleRules.Arrow(x, y) == want, $"矢印 {x},{y}");

// ===== ソースのつながり =====
var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "TownOfHost.csproj"))) root = Path.GetDirectoryName(root);
string Read(string path) => File.ReadAllText(Path.Combine(root, path)).Replace("\r\n", "\n");
var mode = Read("Modules/GameMode/KillBattle.cs");
var role = Read("Roles/GameMode/KillBattler.cs");
var csv = Read("Resources/string.csv");
foreach (var key in Regex.Matches(mode + role, "\"(KillBattle[A-Za-z]*|GameModeInfo_KillBattle)\"").Select(m => m.Groups[1].Value)
    .Concat(new[] { "KillBattler", "KillBattlerInfo", "KillBattlerInfoLong", "GameModeInfo_KillBattle", "KillBattleAlarm" }).Distinct())
{
    var line = csv.Split('\n').Where(l => l.StartsWith($"\"{key}\",")).ToArray();
    Check(line.Length == 1 && Regex.Matches(line[0], "\"(?:[^\"]|\"\")*\"").Count == 8, $"文字 {key}");
}

// モードの名前の一覧は、番号でそのまま enum にされる。並びがずれると別のモードになる
var holder = Read("Modules/OptionHolder.cs");
string Body(string start) { var from = holder.IndexOf(start); return Regex.Replace(holder[from..holder.IndexOf("}", from)], "//[^\n]*", ""); }
var modes = Regex.Matches(Body("enum CustomGameMode"), @"^\s+(\w+)\s*(?:=[^,\n]*)?,", RegexOptions.Multiline).Select(m => m.Groups[1].Value).Where(m => m != "All").ToArray();
var names = Regex.Matches(Body("string[] gameModes"), "\"(\\w+)\"").Select(m => m.Groups[1].Value).ToArray();
Check(modes.SequenceEqual(names) && names[^1] == "KillBattle", $"モードの並び {string.Join(",", modes)} / {string.Join(",", names)}");

// 中身の無い2つは選べない。それ以外は、名前も説明もある
Check(holder.Contains("is not (CustomGameMode.DummyBattleRoyale or CustomGameMode.ShuffleRole)"), "中身の無いモードを飛ばす");
foreach (var key in names.Where(n => n is not ("DummyBattleRoyale" or "ShuffleRole")).SelectMany(n => new[] { n, "GameModeInfo_" + n })
    .Concat(Regex.Matches(holder, "\"(Kedoro\\w+)\"").Select(m => m.Groups[1].Value)))
    Check(csv.Contains($"\n\"{key}\","), $"モードの文字 {key}");

// 設定の番号は、ほかの設定と重ならない
var ids = Regex.Matches(mode, @"[Ii]tem\.Create\((\d[\d_]*),").Select(m => m.Groups[1].Value).ToArray();
Check(ids.Length == 20 && ids.Distinct().Count() == 20, "設定の数");
var others = Directory.EnumerateFiles(Path.Combine(root, "Modules"), "*.cs", SearchOption.AllDirectories)
    .Concat(Directory.EnumerateFiles(Path.Combine(root, "Roles"), "*.cs", SearchOption.AllDirectories))
    .Where(f => Path.GetFileName(f) != "KillBattle.cs").Select(File.ReadAllText).ToArray();
foreach (var id in ids)
    Check(!others.Any(t => Regex.IsMatch(t, $@"Create\((?:{id}|{id.Replace("_", "")})\b")), $"設定の番号 {id}");
// ユーザーが決めた範囲と初期値
foreach (var part in new[] { "\"KillBattleTeamCount\", new(2, 15, 1), 2,", "\"KillBattleLimitedLives\", true,", "\"KillBattleLives\", new(1, 999, 1), 5,", "\"KillBattleCanVent\", false,",
    "\"KillBattleKillCooldown\", new(0f, 180f, 0.5f), 10f,", "\"KillBattleCooldownPerDeath\", new(0f, 180f, 0.5f), 5f,", "\"KillBattleRespawnTime\", new(0f, 180f, 0.5f), 5f,",
    "\"KillBattleBoostSpeed\", new(0f, 5f, 0.25f), 0.5f,", "\"KillBattleBoostTime\", new(0f, 180f, 1f), 5f,", "\"KillBattleShieldCount\", new(0, 99, 1), 2,", "\"KillBattleShieldTime\", new(0f, 180f, 0.5f), 3f,",
    "\"KillBattleTimeLimit\", new(0f, 600f, 10f), 60f,", "\"KillBattleAlarmTime\", new(0f, 180f, 1f), 10f,", "\"KillBattleSuddenTime\", new(1f, 180f, 1f), 60f,", "\"KillBattleSuddenKills\", new(1, 99, 1), 2,",
    "\"KillBattleSuddenArrow\", true,", "\"KillBattleSuddenArrowInterval\", new(0f, 180f, 0.5f), 5f," })
    Check(mode.Contains(part), part);

// 普通の配役・成績・ポイントに混ざらない
Check(Regex.Matches(Read("Roles/Core/CustomRoleManager.cs"), @"= 416\b").Count == 1, "役職の番号");
Check(Read("Helpers/CustomRolesHelper.cs").Contains("CustomRoles.NDPlayer or CustomRoles.KillBattler)") && holder.Contains("CustomRoles.NDPlayer or CustomRoles.KillBattler) continue"), "役職の一覧に出ない");
foreach (var file in new[] { "Modules/RoleWinStats.cs", "Modules/SeasonPoints.cs", "Modules/MvpAnnouncer.cs" })
    Check(Read(file).Contains("IsStandardClass() || KillBattle.IsActive"), $"数えない {file}");
// ほかのモードの動きに触らない: キルの入り口は、このモードの時だけ
Check(Read("Roles/Core/CustomRoleManager.cs").Contains("if (KillBattle.IsActive && !KillBattle.OnCheckMurder(attemptKiller, attemptTarget)) return false;"), "キルの入り口");
Check(mode.Contains("=> IsActive && Players.TryGetValue(playerId") && mode.Contains("if (!IsActive || sender == null"), "名前の色とコマンド");
// 警報はどのマップでも直せない
foreach (var file in new[] { "Reactor", "HeliSabotage", "LifeSupp", "Sabotage" }.Select(n => n == "HeliSabotage" ? "HeliSabotageSystemPatch" : n + "SystemTypePatch"))
    Check(Read($"Patches/ISystemType/{file}.cs").Contains("CustomGameMode.MurderMystery or CustomGameMode.KillBattle) return false;"), $"警報 {file}");
// 通信: 書く順と読む順が同じ
string Order(string from, string pattern) { var i = mode.IndexOf(from); return string.Join(",", Regex.Matches(mode[i..mode.IndexOf("\n    }", i)], pattern).Select(m => m.Groups[1].Value)); }
Check(Order("static void Write(", @"writer\.Write\((?:\(byte\))?(?:data\.)?(\w+)") == "Team,Kills,RoundKills,Deaths,Shields,Waiting,Out,WaitEnd,ShieldEnd,Now,endAt", "書く順");
Check(Order("static void Read(", @"(?:data\.)?(\w+) = [^;\n]*reader\.") == "Team,Kills,RoundKills,Deaths,Shields,Waiting,Out,WaitEnd,ShieldEnd,phase,endAt", "読む順");
Check(Read("Modules/ClientMode/ClientMode.cs").Contains("Protocol = 10;"), "通信の版");
Console.WriteLine($"KillBattle.Tests: {passed} passed");
