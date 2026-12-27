using System.Text.RegularExpressions;
using TownOfHost.Roles.Neutral;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}

// 変更方法: キル / 投票 / 両方
Check(ChainShifterRules.UsesKill(0) && !ChainShifterRules.UsesVote(0), "キルだけ");
Check(!ChainShifterRules.UsesKill(1) && ChainShifterRules.UsesVote(1), "投票だけ");
Check(ChainShifterRules.UsesKill(2) && ChainShifterRules.UsesVote(2), "両方");
Check(ChainShifterRules.KillWhen(0) == ChainShiftWhen.Now && ChainShifterRules.KillWhen(1) == ChainShiftWhen.MeetingStart && ChainShifterRules.KillWhen(2) == ChainShiftWhen.MeetingEnd, "キルのタイミング");
Check(ChainShifterRules.VoteWhen(0) == ChainShiftWhen.Now && ChainShifterRules.VoteWhen(1) == ChainShiftWhen.MeetingEnd, "投票のタイミング");

// 投票: 時間内の1回目だけ。自分・スキップ・無投票は普通の投票
Check(ChainShifterRules.PicksByVote(0f, 20f, false, 1, 2) && ChainShifterRules.PicksByVote(20f, 20f, false, 1, 2) && !ChainShifterRules.PicksByVote(20.1f, 20f, false, 1, 2), "時間");
Check(!ChainShifterRules.PicksByVote(0f, 20f, true, 1, 2) && !ChainShifterRules.PicksByVote(0f, 20f, false, 1, 1), "2回目と自分");
foreach (byte none in new byte[] { 253, 254, 255 }) Check(!ChainShifterRules.PicksByVote(0f, 20f, false, 1, none), $"スキップ {none}");

// キルボタンの届く距離: 設定の範囲に足りる一番短い物
var distances = new[] { 1f, 1.8f, 2.5f };
foreach (var (range, index) in new[] { (0.25f, 0), (1f, 0), (1.25f, 1), (1.8f, 1), (2f, 2), (2.5f, 2), (10f, 2) })
    Check(ChainShifterRules.KillDistanceIndex(range, distances) == index, $"距離 {range}");

// 近くにいた時間: 足りると印、離れると最初から
var near = new ChainShifterProximity();
Check(!near.Update(2, true, 1.5f, 3f) && !near.IsReady(2) && near.Update(2, true, 1.5f, 3f) && near.IsReady(2) && !near.Update(2, true, 1f, 3f), "3秒");
Check(!near.Update(3, true, 2f, 3f) && !near.IsReady(3), "人ごとに数える");
Check(near.Update(2, false, 1f, 3f) && !near.IsReady(2) && !near.Update(2, false, 1f, 3f) && !near.Update(2, true, 2f, 3f), "離れると最初から");
Check(near.Update(3, true, 1f, 3f) && !near.Keep(new byte[] { 2, 3 }) && near.Keep(new byte[] { 2 }) && !near.IsReady(3), "いなくなった人");
near.Set(new byte[] { 5, 6 });
Check(near.IsReady(5) && near.Ready.Count == 2, "参加者の画面");
near.Clear();
Check(near.Ready.Count == 0, "全部消す");

static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here()), "..", ".."));
string Read(string path) => File.ReadAllText(Path.Combine(root, path)).Replace("\r\n", "\n");
var csv = Read("Resources/string.csv");
var role = Read("Roles/Neutral/ChainShifter.cs");

// 文章: 使っている名前がすべて1つずつあり、日本語と英語が入っている。{0} の数も合う
var keys = Regex.Matches(role, "\"(ChainShifter[A-Za-z]+)\"").Select(m => m.Groups[1].Value)
    .Concat(Regex.Matches(role[role.IndexOf("enum OptionName")..role.IndexOf("Methods =")], "\\bChainShifter\\w+").Select(m => m.Value))
    .Concat(new[] { "ChainShifter", "ChainShifterInfo", "ChainShifterInfoLong" }).Distinct().ToArray();
Check(keys.Length == 28, $"文の数 {keys.Length}");
foreach (var key in keys)
{
    var rows = Regex.Matches(csv, $"^\"{key}\",\"([^\"]+)\",\"([^\"]+)\",", RegexOptions.Multiline);
    Check(rows.Count == 1, $"{key} の文が1つある");
    Check(Regex.Matches(rows[0].Groups[1].Value, "\\{\\d\\}").Count == Regex.Matches(rows[0].Groups[2].Value, "\\{\\d\\}").Count, $"{key} の差し込み");
}

// 設定: 番号が重ならず、ほかの役の設定に使う番号(+90〜)にも入らない
var ids = Regex.Matches(role, "Create\\(RoleInfo, (\\d+),").Select(m => int.Parse(m.Groups[1].Value)).ToArray();
Check(ids.SequenceEqual(Enumerable.Range(10, 7)), "設定の番号");
Check(Regex.Matches(role, "OptionId = (\\d+);").Select(m => m.Groups[1].Value).SequenceEqual(new[] { "1004090", "1004091" }), "ほかの役の設定に使う番号");
Check(Read("Roles/Crewmate/Sheriff.cs").Contains("Neutral.ChainShifter.SheriffOptionId") && Read("Roles/Crewmate/SwitchSheriff.cs").Contains("Neutral.ChainShifter.SwitchSheriffOptionId"), "シェリフの設定");

// 交換: 相手を後に替える(逆だと、新しいチェインシフターから元の人がキルできない相手に見える)
Check(role.IndexOf("me.RpcSetCustomRole(role") is > 0 and var first && role.IndexOf("target.RpcSetCustomRole(CustomRoles.ChainShifter") > first, "交換の順番");
// キルの判定の途中では交換しない
var press = role[role.IndexOf("public void OnCheckMurderAsKiller")..role.IndexOf("float Distance(")];
Check(press.Contains("info.DoKill = false;") && !press.Contains("Swap(target)"), "キルボタン");
// 会議始め: 全員の会議前の処理の後、会議の名前を作る前
var report = Read("Patches/PlayerContorols/ReportDeadBodyPatch.cs");
var called = report.IndexOf("ChainShifter.OnMeetingCalled();");
Check(called > report.IndexOf("roleClass?.OnReportDeadBody(reporter, target);") && called < report.IndexOf("UtilsNotifyRoles.NotifyMeetingRoles();"), "会議始め");
Check(role.Contains("CheckWinner(GameOverReason reason) => CustomWinnerHolder.CantWinPlayerIds.Add(Player.PlayerId);"), "負ける");
Console.WriteLine($"ChainShifter.Tests: {passed} passed");
