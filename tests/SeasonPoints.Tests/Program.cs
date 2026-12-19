using System.Text;
using System.Text.Json.Nodes;
using TownOfHost.Modules;

int passed = 0, failed = 0;
var clock = new DateTimeOffset(2026, 12, 16, 21, 0, 0, TimeSpan.FromHours(9));
string dir = null;
SeasonPointsStore Fresh()
{
    dir = Path.Combine(Path.GetTempPath(), "season-points-test-" + Guid.NewGuid().ToString("N"));
    return new SeasonPointsStore(dir, () => clock);
}
SeasonPointsStore.MatchEntry E(string key, bool won, string role = "Crewmate") => new() { Key = key, Name = key.Substring(3).ToUpperInvariant(), Role = role, Won = won };
void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
void Test(string name, Action body)
{
    clock = new DateTimeOffset(2026, 12, 16, 21, 0, 0, TimeSpan.FromHours(9));
    try { body(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
}

Test("win +15, lose -5 floored at 0, draw 0", () =>
{
    var s = Fresh();
    s.RecordMatch("m1", new[] { E("fc:a", true), E("fc:b", false) }, false);
    Check(s.Find("fc:a").SeasonPoints == 15, $"a={s.Find("fc:a").SeasonPoints}");
    Check(s.Find("fc:b").SeasonPoints == 0, $"b={s.Find("fc:b").SeasonPoints}");
    s.RecordMatch("m2", new[] { E("fc:a", true) }, true);
    Check(s.Find("fc:a").SeasonPoints == 15 && s.Find("fc:a").Matches.Won == 1 && s.Find("fc:a").Matches.Played == 2, "draw");
    s.RecordMatch("m3", new[] { E("fc:a", false, "Sheriff") }, false);
    Check(s.Find("fc:a").SeasonPoints == 10, $"after loss {s.Find("fc:a").SeasonPoints}");
});

Test("attendance once per day, streak, milestone at 10 days", () =>
{
    var s = Fresh();
    for (int d = 0; d < 10; d++)
    {
        s.RecordMatch("m", new[] { E("fc:a", false) }, true);
        s.RecordMatch("m", new[] { E("fc:a", false) }, true);
        if (d < 9) clock = clock.AddDays(1);
    }
    var a = s.Find("fc:a");
    Check(a.Attendance.TotalDays == 10 && a.Attendance.StreakDays == 10, $"days {a.Attendance.TotalDays}/{a.Attendance.StreakDays}");
    // 9回の連続 +90、10日目 +50、熟練度 ★1(3回)+20 ★2(10回)+40
    Check(a.SeasonPoints == 90 + 50 + 20 + 40, $"points {a.SeasonPoints}");
    clock = clock.AddDays(2);
    s.RecordMatch("m", new[] { E("fc:a", false) }, true);
    Check(s.Find("fc:a").Attendance.StreakDays == 1, "streak reset");
});

Test("day boundary is 05:00 JST", () =>
{
    var s = Fresh();
    clock = new DateTimeOffset(2026, 12, 17, 4, 59, 0, TimeSpan.FromHours(9));
    Check(s.Today == "2026-12-16", s.Today);
    clock = new DateTimeOffset(2026, 12, 16, 20, 0, 0, TimeSpan.Zero); // = 12/17 05:00 JST
    Check(s.Today == "2026-12-17", s.Today);
});

Test("mastery star gives stars x 20", () =>
{
    var s = Fresh();
    for (int i = 0; i < 3; i++) s.RecordMatch("m", new[] { E("fc:a", false, "TrainDriver") }, true);
    var m = s.Find("fc:a").Mastery.Single();
    Check(m.Stars == 1 && m.Played == 3, $"stars {m.Stars}");
    Check(s.Find("fc:a").SeasonPoints == 20, $"points {s.Find("fc:a").SeasonPoints}");
});

Test("omikuji pending until a match is finished, once per day", () =>
{
    var s = Fresh();
    var r = s.DrawOmikuji("fc:a", "A", _ => 0); // 大吉
    Check(r.result == "大吉" && !r.alreadyDrawn && r.pending && r.points == 30, "first draw");
    Check(s.Find("fc:a").SeasonPoints == 0, "not yet");
    var again = s.DrawOmikuji("fc:a", "A", _ => 99);
    Check(again.alreadyDrawn && again.result == "大吉", "same day");
    s.RecordMatch("m", new[] { E("fc:a", false) }, true);
    Check(s.Find("fc:a").SeasonPoints == 30, $"granted {s.Find("fc:a").SeasonPoints}");
    clock = clock.AddDays(1);
    s.RecordMatch("m", new[] { E("fc:a", false) }, true);
    var next = s.DrawOmikuji("fc:a", "A", _ => 99); // 大凶
    Check(next.result == "大凶" && !next.pending, "played already today -> immediate");
    Check(s.Find("fc:a").SeasonPoints == 30 + 10 + 10, $"after daikyo {s.Find("fc:a").SeasonPoints}");
});

Test("ranks: ties share, zero has none, hidden not marked and not promoted", () =>
{
    var s = Fresh();
    s.RecordMatch("m", new[] { E("fc:a", true), E("fc:b", true), E("fc:c", false), E("fc:d", true) }, false);
    s.RecordMatch("m", new[] { E("fc:a", true) }, false);
    Check(s.Find("fc:a").SeasonRank == 1 && s.Find("fc:b").SeasonRank == 2 && s.Find("fc:d").SeasonRank == 2, "ties");
    Check(s.Find("fc:c").SeasonRank == null && s.LobbyRankOf("fc:c") == null, "zero");
    s.SetHidden("fc:a", "A", true);
    Check(s.LobbyRankOf("fc:a") == null && s.LobbyRankOf("fc:b") == 2, "hidden");
    Check(!s.RankingText("fc:b").Contains("A ") && s.RankingText("fc:b").Contains("2位 B"), s.RankingText("fc:b"));
});

Test("season rollover writes final file without keys and resets points", () =>
{
    var s = Fresh();
    s.RecordMatch("m", new[] { E("fc:a", true) }, false);
    clock = new DateTimeOffset(2027, 1, 1, 21, 0, 0, TimeSpan.FromHours(9));
    Check(s.LobbyRankOf("fc:a") == null, "old season not shown");
    s.RecordMatch("m", new[] { E("fc:b", true) }, false);
    var final = File.ReadAllText(Path.Combine(dir, "seasons", "2026-12.json"));
    Check(!final.Contains("fc:"), "no keys in season file");
    var node = JsonNode.Parse(final);
    Check(node["players"][0]["seasonPoints"].GetValue<int>() == 15, final);
    Check(s.Find("fc:a").SeasonPoints == 0 && s.Data.Season == "2027-01", "reset");
    Check(s.Find("fc:a").Attendance.TotalDays == 1, "attendance kept");
});

Test("files: players.json UTF-8 no BOM, LF; events are one JSON per line", () =>
{
    var s = Fresh();
    s.RecordMatch("2026-12-16-210000", new[] { E("fc:a", true, "NiceGuesser") }, false);
    s.SetHidden("fc:a", "A", true);
    var bytes = File.ReadAllBytes(Path.Combine(dir, "players.json"));
    Check(!(bytes[0] == 0xEF && bytes[1] == 0xBB), "BOM");
    var text = Encoding.UTF8.GetString(bytes);
    Check(!text.Contains('\r'), "CRLF");
    var p = JsonNode.Parse(text);
    Check(p["schemaVersion"].GetValue<int>() == 1 && p["season"].GetValue<string>() == "2026-12", "header");
    Check(p["players"][0]["publicId"].GetValue<string>() == SeasonPointsStore.PublicIdOf("fc:a") && p["players"][0]["publicId"].GetValue<string>().Length == 12, "publicId");
    Check(p["players"][0]["hidden"].GetValue<bool>(), "hidden saved");
    var lines = File.ReadAllLines(Path.Combine(dir, "events", "2026-12-16.jsonl"));
    var types = lines.Select(l => JsonNode.Parse(l)["type"].GetValue<string>()).ToList();
    Check(types.SequenceEqual(new[] { "match", "attendance", "visibility" }), string.Join(",", types));
    var m = JsonNode.Parse(lines[0]);
    Check(m["at"].GetValue<string>() == "2026-12-16T21:00:00+09:00" && m["role"].GetValue<string>() == "NiceGuesser" && m["points"].GetValue<int>() == 15 && m["won"].GetValue<bool>(), lines[0]);
    // 読み直しても同じ
    var again = new SeasonPointsStore(dir, () => clock);
    Check(again.Find("fc:a").SeasonPoints == 15, "reload");
});

Test("card text", () =>
{
    var s = Fresh();
    for (int i = 0; i < 3; i++) s.RecordMatch("m", new[] { E("fc:a", true, "TrainDriver") }, false);
    var card = s.CardText("fc:a", r => r == "TrainDriver" ? "列車運転士" : r);
    Check(card.Contains("列車運転士 ★（3回・3勝）") && card.Contains("3戦3勝") && card.Contains("1位"), card);
    Check(s.CardText("fc:none", r => r).Contains("まだ記録"), "empty");
});

Test("command parsing accepts Japanese input forms", () =>
{
    Check(SeasonPointsStore.ParseCommand("/cmd おみくじ") == "おみくじ", "ascii space");
    Check(SeasonPointsStore.ParseCommand("/cmd　カード") == "カード", "full-width space");
    Check(SeasonPointsStore.ParseCommand("/cmdおみくじ") == "おみくじ", "no space");
    Check(SeasonPointsStore.ParseCommand("／ｃｍｄ　ランキング") == "ランキング", "full-width slash and letters");
    Check(SeasonPointsStore.ParseCommand("/おみくじ") == "おみくじ", "without cmd");
    Check(SeasonPointsStore.ParseCommand("/cmd ｶｰﾄﾞ") == "カード", "half-width katakana");
    Check(SeasonPointsStore.ParseCommand("/CMD Card ") == "card", "case");
    Check(SeasonPointsStore.ParseCommand("/cmd 公開") == "公開" && SeasonPointsStore.ParseCommand("/cmd 非公開") == "非公開", "hide/show");
    Check(SeasonPointsStore.ParseCommand("/cmd おみくじ 2") == null && SeasonPointsStore.ParseCommand("おみくじ") == null && SeasonPointsStore.ParseCommand("/cmd stats") == null && SeasonPointsStore.ParseCommand("/cmdline") == null, "others");
});

Console.WriteLine($"RESULT {passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
