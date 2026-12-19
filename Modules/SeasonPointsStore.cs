using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TownOfHost.Modules;

// シーズンポイントの計算と保存(ゲームに依存しない部分)。
// 書き出す形は docs/SEASON_POINTS_SPEC.md が正本。形を変える時は先にそちらを直す。
public sealed class SeasonPointsStore
{
    public const int SchemaVersion = 1;

    // ===== ポイント(仮の数字。ここだけ直せば変わる) =====
    public const int WinPoints = 15;
    public const int LosePoints = -5;
    public const int DrawPoints = 0;
    public const int StreakPoints = 10;
    public const int PointsPerStar = 20;
    public static readonly (int days, int points)[] Milestones = { (10, 50), (30, 150), (100, 500) };
    public static readonly (string name, int weight, int points)[] Omikuji =
    {
        ("大吉", 15, 30), ("中吉", 25, 15), ("小吉", 30, 5), ("凶", 20, 0), ("大凶", 10, 10),
    };
    // 役職を使った回数がこの数に届くごとに★が1つ増える
    public static readonly int[] StarThresholds = { 3, 10, 25, 50, 100 };

    // 1日の区切りは日本時間の朝5時
    private static readonly TimeSpan Jst = TimeSpan.FromHours(9);
    private static readonly TimeSpan DayStart = TimeSpan.FromHours(5);

    public sealed class MatchEntry
    {
        public string Key;
        public string Name;
        public string Role;
        public bool Won;
    }

    public sealed class PlayersFile
    {
        public int SchemaVersion { get; set; } = SeasonPointsStore.SchemaVersion;
        public string Season { get; set; }
        public string UpdatedAt { get; set; }
        public List<Player> Players { get; set; } = new();
    }

    public sealed class Player
    {
        public string Key { get; set; }
        public string PublicId { get; set; }
        public string Name { get; set; }
        public bool Hidden { get; set; }
        public int SeasonPoints { get; set; }
        public int? SeasonRank { get; set; }
        public Attendance Attendance { get; set; } = new();
        public Matches Matches { get; set; } = new();
        public List<Mastery> Mastery { get; set; } = new();
        public OmikujiState Omikuji { get; set; } = new();
    }

    public sealed class Attendance
    {
        public int TotalDays { get; set; }
        public int StreakDays { get; set; }
        public string FirstDay { get; set; }
        public string LastDay { get; set; }
    }

    public sealed class Matches
    {
        public int Played { get; set; }
        public int Won { get; set; }
    }

    public sealed class Mastery
    {
        public string Role { get; set; }
        public int Played { get; set; }
        public int Won { get; set; }
        public int Stars { get; set; }
    }

    public sealed class OmikujiState
    {
        public string LastDay { get; set; }
        public string LastResult { get; set; }
        // その日にまだ試合を最後まで遊んでいない時、試合後に入る分
        public int PendingPoints { get; set; }
    }

    private static readonly JsonSerializerOptions FileJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
    private static readonly JsonSerializerOptions LineJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string directory;
    private readonly Func<DateTimeOffset> clock;
    private PlayersFile data;

    public SeasonPointsStore(string directory, Func<DateTimeOffset> clock = null)
    {
        this.directory = directory;
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    private string PlayersPath => Path.Combine(directory, "players.json");
    private DateTimeOffset NowJst => clock().ToOffset(Jst);
    public string Today => (NowJst - DayStart).ToString("yyyy-MM-dd");
    public string CurrentSeason => (NowJst - DayStart).ToString("yyyy-MM");
    private string Yesterday => (NowJst - DayStart).AddDays(-1).ToString("yyyy-MM-dd");
    private string Stamp => NowJst.ToString("yyyy-MM-dd'T'HH:mm:sszzz");

    private static readonly string[] CommandWords =
        { "カード", "card", "おみくじ", "omikuji", "ランキング", "ranking", "rank", "非公開", "rankhide", "公開", "rankshow" };

    // 「/cmd おみくじ」などを読む。日本語入力のまま打った時の全角スペース・全角の「／ｃｍｄ」・スペースなし、
    // 「/おみくじ」のように /cmd を付けない形も受ける。当てはまらなければ null
    public static string ParseCommand(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Normalize(NormalizationForm.FormKC).Trim();
        if (!t.StartsWith("/", StringComparison.Ordinal)) return null;
        t = t.Substring(1).Trim();
        if (t.StartsWith("cmd", StringComparison.OrdinalIgnoreCase)) t = t.Substring(3).Trim();
        var word = t.ToLowerInvariant();
        return CommandWords.Contains(word) ? word : null;
    }

    public static string PublicIdOf(string key)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key ?? ""));
        return Convert.ToHexString(hash).ToLowerInvariant().Substring(0, 12);
    }

    public static int StarsFor(int played) => StarThresholds.Count(t => played >= t);

    public PlayersFile Data
    {
        get
        {
            if (data != null) return data;
            if (File.Exists(PlayersPath))
                data = JsonSerializer.Deserialize<PlayersFile>(File.ReadAllText(PlayersPath, Encoding.UTF8), FileJson);
            data ??= new PlayersFile();
            data.Players ??= new();
            data.Season ??= CurrentSeason;
            return data;
        }
    }

    public Player Find(string key) => string.IsNullOrEmpty(key) ? null : Data.Players.FirstOrDefault(p => p.Key == key);

    private Player GetOrAdd(string key, string name)
    {
        var p = Find(key);
        if (p == null)
        {
            p = new Player { Key = key, PublicId = PublicIdOf(key) };
            Data.Players.Add(p);
        }
        if (!string.IsNullOrWhiteSpace(name)) p.Name = name;
        p.Attendance ??= new();
        p.Matches ??= new();
        p.Mastery ??= new();
        p.Omikuji ??= new();
        return p;
    }

    // 月が替わっていたら、前のシーズンの結果を書き出してポイントを0に戻す
    private void RollSeason()
    {
        var season = CurrentSeason;
        if (Data.Season == season) return;
        var old = Data.Season;
        Rank();
        var final = new
        {
            schemaVersion = SchemaVersion,
            season = old,
            closedAt = Stamp,
            players = Data.Players.Select(p => new { publicId = p.PublicId, name = p.Name, hidden = p.Hidden, seasonPoints = p.SeasonPoints, seasonRank = p.SeasonRank }).ToList(),
        };
        var dir = Path.Combine(directory, "seasons");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{old}.json"), JsonSerializer.Serialize(final, FileJson), new UTF8Encoding(false));
        AppendEvent(new Dictionary<string, object> { ["type"] = "season_end", ["season"] = old });
        foreach (var p in Data.Players)
        {
            p.SeasonPoints = 0;
            p.SeasonRank = null;
        }
        Data.Season = season;
    }

    // 試合が終わった時(最後までいた人だけを渡す)。draw は廃村
    public void RecordMatch(string matchId, IEnumerable<MatchEntry> entries, bool draw)
    {
        RollSeason();
        foreach (var e in entries)
        {
            if (e == null || string.IsNullOrEmpty(e.Key)) continue;
            var p = GetOrAdd(e.Key, e.Name);
            var won = e.Won && !draw;

            // 試合
            p.Matches.Played++;
            if (won) p.Matches.Won++;
            var matchPoints = draw ? DrawPoints : won ? WinPoints : LosePoints;
            AddPoints(p, matchPoints);
            AppendEvent(Event("match", p, ("matchId", matchId), ("role", e.Role), ("won", won), ("points", matchPoints)));

            // 熟練度
            if (!string.IsNullOrEmpty(e.Role))
            {
                var m = p.Mastery.FirstOrDefault(x => x.Role == e.Role);
                if (m == null) p.Mastery.Add(m = new Mastery { Role = e.Role });
                m.Played++;
                if (won) m.Won++;
                var stars = StarsFor(m.Played);
                if (stars > m.Stars)
                {
                    m.Stars = stars;
                    var pts = stars * PointsPerStar;
                    AddPoints(p, pts);
                    AppendEvent(Event("mastery_up", p, ("role", e.Role), ("stars", stars), ("points", pts)));
                }
            }

            // その日はじめて最後まで遊んだ時: 来場の記録と、おみくじの残り
            var today = Today;
            if (p.Attendance.LastDay != today)
            {
                var a = p.Attendance;
                a.StreakDays = a.LastDay == Yesterday ? a.StreakDays + 1 : 1;
                a.LastDay = today;
                a.FirstDay ??= today;
                a.TotalDays++;
                var pts = a.StreakDays >= 2 ? StreakPoints : 0;
                foreach (var (days, points) in Milestones) if (a.TotalDays == days) pts += points;
                AddPoints(p, pts);
                AppendEvent(Event("attendance", p, ("totalDays", a.TotalDays), ("streakDays", a.StreakDays), ("points", pts)));
            }
            if (p.Omikuji.PendingPoints != 0 && p.Omikuji.LastDay == today)
            {
                var pts = p.Omikuji.PendingPoints;
                p.Omikuji.PendingPoints = 0;
                AddPoints(p, pts);
                AppendEvent(Event("omikuji", p, ("result", p.Omikuji.LastResult), ("points", pts)));
            }
        }
        Rank();
        Save();
    }

    // おみくじを引く。今日もう引いていたら前の結果を返す(alreadyDrawn=true)
    public (string result, bool alreadyDrawn, int points, bool pending) DrawOmikuji(string key, string name, Func<int, int> random)
    {
        RollSeason();
        var p = GetOrAdd(key, name);
        var today = Today;
        if (p.Omikuji.LastDay == today)
            return (p.Omikuji.LastResult, true, 0, p.Omikuji.PendingPoints != 0);
        var total = Omikuji.Sum(o => o.weight);
        var roll = random(total);
        var pick = Omikuji[^1];
        foreach (var o in Omikuji)
        {
            if (roll < o.weight) { pick = o; break; }
            roll -= o.weight;
        }
        p.Omikuji.LastDay = today;
        p.Omikuji.LastResult = pick.name;
        p.Omikuji.PendingPoints = 0;
        var played = p.Attendance.LastDay == today;
        var now = played ? pick.points : 0;
        if (played) AddPoints(p, now);
        else p.Omikuji.PendingPoints = pick.points;
        AppendEvent(Event("omikuji", p, ("result", pick.name), ("points", now)));
        Rank();
        Save();
        return (pick.name, false, pick.points, !played && pick.points != 0);
    }

    public void SetHidden(string key, string name, bool hidden)
    {
        var p = GetOrAdd(key, name);
        if (p.Hidden == hidden) return;
        p.Hidden = hidden;
        AppendEvent(Event("visibility", p, ("hidden", hidden)));
        Save();
    }

    // 合計は0より下がらない
    private static void AddPoints(Player p, int points) => p.SeasonPoints = Math.Max(0, p.SeasonPoints + points);

    // 同じ点は同じ順位。0点の人には順位を付けない
    public void Rank()
    {
        var ordered = Data.Players.Where(p => p.SeasonPoints > 0).OrderByDescending(p => p.SeasonPoints).ToList();
        foreach (var p in Data.Players) p.SeasonRank = null;
        for (int i = 0; i < ordered.Count; i++)
            ordered[i].SeasonRank = i > 0 && ordered[i].SeasonPoints == ordered[i - 1].SeasonPoints ? ordered[i - 1].SeasonRank : i + 1;
    }

    // ロビーの印: 上位3位で、公開している人だけ
    public int? LobbyRankOf(string key)
    {
        var p = Find(key);
        if (p == null || p.Hidden || p.SeasonPoints <= 0 || p.SeasonRank is not int r || r > 3) return null;
        if (Data.Season != CurrentSeason) return null;
        return r;
    }

    private Dictionary<string, object> Event(string type, Player p, params (string k, object v)[] extra)
    {
        var d = new Dictionary<string, object>
        {
            ["type"] = type,
            ["key"] = p.Key,
            ["publicId"] = p.PublicId,
        };
        foreach (var (k, v) in extra) d[k] = v;
        return d;
    }

    private void AppendEvent(Dictionary<string, object> e)
    {
        var line = new Dictionary<string, object> { ["schemaVersion"] = SchemaVersion, ["at"] = Stamp };
        foreach (var kv in e) line[kv.Key] = kv.Value;
        var dir = Path.Combine(directory, "events");
        Directory.CreateDirectory(dir);
        File.AppendAllText(Path.Combine(dir, $"{Today}.jsonl"), JsonSerializer.Serialize(line, LineJson) + "\n", new UTF8Encoding(false));
    }

    public void Save()
    {
        Directory.CreateDirectory(directory);
        Data.UpdatedAt = Stamp;
        var text = JsonSerializer.Serialize(Data, FileJson).Replace("\r\n", "\n");
        var tmp = PlayersPath + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        if (File.Exists(PlayersPath)) File.Replace(tmp, PlayersPath, null);
        else File.Move(tmp, PlayersPath);
    }

    // ===== 表示 =====

    public string CardText(string key, Func<string, string> roleName)
    {
        var p = Find(key);
        if (p == null) return "まだ記録がありません。試合を最後まで遊ぶと記録が始まります。";
        var lf = "\n";
        var sb = new StringBuilder();
        sb.Append($"今月のポイント: {p.SeasonPoints}pt").Append(p.SeasonRank is int r ? $"（{r}位）" : "");
        sb.Append(lf).Append($"来た日数: 通算{p.Attendance.TotalDays}日・{p.Attendance.StreakDays}日連続");
        if (p.Attendance.FirstDay != null) sb.Append($"（はじめて来た日 {p.Attendance.FirstDay}）");
        sb.Append(lf).Append($"試合: {p.Matches.Played}戦{p.Matches.Won}勝");
        var top = p.Mastery.Where(m => m.Stars > 0).OrderByDescending(m => m.Stars).ThenByDescending(m => m.Played).Take(3).ToList();
        if (top.Count > 0)
        {
            sb.Append(lf).Append("得意な役職:");
            foreach (var m in top) sb.Append(lf).Append($"  {roleName(m.Role)} {new string('★', m.Stars)}（{m.Played}回・{m.Won}勝）");
        }
        sb.Append(lf).Append(p.Omikuji.LastDay == Today ? $"今日のおみくじ: {p.Omikuji.LastResult}" : "今日のおみくじ: まだ（/cmd おみくじ）");
        sb.Append(lf).Append(p.Hidden ? "ランキング: 非公開（/cmd 公開 で載る）" : "ランキング: 公開（/cmd 非公開 で載らない）");
        return sb.ToString();
    }

    public string RankingText(string key, int count = 10)
    {
        var lf = "\n";
        var list = Data.Players.Where(p => !p.Hidden && p.SeasonRank is int).OrderBy(p => p.SeasonRank).ThenBy(p => p.Name).Take(count).ToList();
        var sb = new StringBuilder($"{CurrentSeason} シーズン");
        if (list.Count == 0) sb.Append(lf).Append("まだ誰もポイントを持っていません。");
        foreach (var p in list) sb.Append(lf).Append($"{p.SeasonRank}位 {p.Name} {p.SeasonPoints}pt");
        var me = Find(key);
        if (me != null) sb.Append(lf).Append(lf).Append(me.SeasonRank is int r ? $"あなた: {r}位 {me.SeasonPoints}pt" : $"あなた: {me.SeasonPoints}pt");
        return sb.ToString();
    }
}
