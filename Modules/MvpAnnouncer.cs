using System;
using System.Collections.Generic;
using System.Linq;
using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

/// <summary>
/// 試合後の表彰式(便利機能・ホストのみ)。hamo から取り込んだ MVP 発表を TOH-Shell で作り直したもの。
/// ・MVP を1人(点数 = キル×3 + 正しい投票×2 + タスク達成率×3 + 勝った+2 + 生き残った+1)
/// ・ほかの賞から、その試合で当てはまるものを最大2つ選んで、ロビーのチャットでまとめて発表する
/// ・MVP はロビーで名前に印が付く(MvpLobbyMark)
/// 「正しい投票」= クルー陣営の人が、インポスター陣営(マッドメイト含む)か第三陣営の人に投票したこと。
/// </summary>
public static class MvpAnnouncer
{
    public static OptionItem Enabled;
    public static OptionItem LobbyMark;

    public const int MaxExtraAwards = 2;

    /// <summary>プレイヤーID → 正しい投票の数(この試合)</summary>
    private static readonly Dictionary<byte, int> correctVotes = new();
    /// <summary>プレイヤーID → 自分に入った票の数(この試合、スキップ以外)</summary>
    private static readonly Dictionary<byte, int> votesReceived = new();
    private static int meetingCount;
    /// <summary>イントロが終わって動けるようになった時刻(最速キルの秒数に使う)</summary>
    private static DateTime startedAt = DateTime.MinValue;

    /// <summary>賞の選び方(テストで差し替える)。候補の数を受け取り、0～数-1 を返す</summary>
    public static Func<int, int> Pick = n => new Random().Next(n);

    /// <summary>前回の MVP(ロビーの印に使う)。いなければ byte.MaxValue</summary>
    public static byte LastMvpId { get; private set; } = byte.MaxValue;
    /// <summary>前回の MVP の名前(同じ ID に別の人が入った時に印を付けないため)</summary>
    public static string LastMvpName { get; private set; } = "";

    public static void ClearLastMvp()
    {
        LastMvpId = byte.MaxValue;
        LastMvpName = "";
    }

    /// <summary>イントロが終わった時(MvpAnnouncerPatches から呼ぶ)</summary>
    public static void OnIntroEnd()
    {
        startedAt = DateTime.Now;
    }

    /// <summary>会議が終わる時に MeetingVoteManager から呼ぶ(投票者ID → 投票先ID)</summary>
    public static void OnMeetingEnd(IEnumerable<(byte voter, byte votedFor)> votes)
    {
        if (Enabled?.GetBool() != true) return;
        try
        {
            meetingCount++;
            foreach (var (voter, votedFor) in votes)
            {
                if (PlayerState.GetByPlayerId(votedFor) != null)
                    votesReceived[votedFor] = votesReceived.TryGetValue(votedFor, out var r) ? r + 1 : 1;

                var voterRole = PlayerState.GetByPlayerId(voter)?.MainRole ?? CustomRoles.NotAssigned;
                var targetRole = PlayerState.GetByPlayerId(votedFor)?.MainRole ?? CustomRoles.NotAssigned;
                if (voterRole is CustomRoles.NotAssigned || targetRole is CustomRoles.NotAssigned) continue;
                if (!voterRole.IsCrewmate()) continue;
                if (!(targetRole.IsImpostorTeam() || targetRole.IsNeutral())) continue;
                correctVotes[voter] = correctVotes.TryGetValue(voter, out var c) ? c + 1 : 1;
            }
        }
        catch (Exception e) { Logger.Warn($"投票の記録に失敗: {e.Message}", "MvpAnnouncer"); }
    }

    private sealed class Entry
    {
        public byte Id;
        public PlayerState State;
        public int Kills, Votes, Tasks, Received;
        public float TaskRate;
        public bool Win, Alive;
        public float Score;
    }

    public static void OnGameEnd()
    {
        try
        {
            if (Enabled?.GetBool() != true || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
            ClearLastMvp();
            if (!GameModeManager.IsStandardClass() || KillBattle.IsActive || CustomWinnerHolder.WinnerTeam is CustomWinner.Draw) return;

            var winners = new HashSet<byte>(Main.winnerList);
            var entries = PlayerState.AllPlayerStates
                .Where(kv => kv.Value != null && kv.Value.MainRole is not (CustomRoles.NotAssigned or CustomRoles.GM))
                .Select(kv =>
                {
                    var state = kv.Value;
                    var task = state.taskState;
                    bool hasTask = task != null && task.hasTasks && task.AllTasksCount > 0;
                    var e = new Entry
                    {
                        Id = kv.Key,
                        State = state,
                        Kills = state.GetKillCount(true),
                        Votes = correctVotes.TryGetValue(kv.Key, out var v) ? v : 0,
                        Tasks = hasTask ? task.CompletedTasksCount : 0,
                        TaskRate = hasTask ? (float)task.CompletedTasksCount / task.AllTasksCount : 0f,
                        Received = votesReceived.TryGetValue(kv.Key, out var r) ? r : 0,
                        Win = winners.Contains(kv.Key),
                        Alive = !state.IsDead,
                    };
                    e.Score = e.Kills * 3 + e.Votes * 2 + e.TaskRate * 3 + (e.Win ? 2 : 0) + (e.Alive ? 1 : 0);
                    return e;
                })
                .ToList();

            var mvp = entries.OrderByDescending(x => x.Score).ThenByDescending(x => x.Kills).ThenByDescending(x => x.Votes).FirstOrDefault();
            if (mvp == null || mvp.Score <= 0) return;

            var lines = new List<string>();
            var reasons = new List<string>();
            if (mvp.Kills > 0) reasons.Add($"キル{mvp.Kills}");
            if (mvp.Votes > 0) reasons.Add($"正しい投票{mvp.Votes}");
            if (mvp.TaskRate > 0) reasons.Add($"タスク{(int)(mvp.TaskRate * 100)}%");
            if (mvp.Win) reasons.Add("勝利");
            if (mvp.Alive) reasons.Add("生存");
            lines.Add($"<#ffd700>♛MVP</color>　{Who(mvp)}\n　{string.Join(" / ", reasons)}");

            var candidates = ExtraAwards(entries);
            for (int i = 0; i < MaxExtraAwards && candidates.Count > 0; i++)
            {
                int index = Math.Clamp(Pick(candidates.Count), 0, candidates.Count - 1);
                lines.Add(candidates[index]);
                candidates.RemoveAt(index);
            }

            LastMvpId = mvp.Id;
            LastMvpName = Main.AllPlayerNames.TryGetValue(mvp.Id, out var n) ? n.RemoveHtmlTags() : "";

            // 試合後ロビーに戻ってから送られる
            Utils.SendMessage(string.Join("\n", lines), byte.MaxValue, "<#ffd36e>【今回の表彰】</color>");
            Logger.Info($"MVP: {LastMvpName} score={mvp.Score:0.0} / 賞 {lines.Count - 1}個", "MvpAnnouncer");
        }
        catch (Exception e) { Logger.Warn($"表彰の計算に失敗: {e.Message}", "MvpAnnouncer"); }
        finally
        {
            correctVotes.Clear();
            votesReceived.Clear();
            meetingCount = 0;
            startedAt = DateTime.MinValue;
        }
    }

    /// <summary>MVP 以外の賞のうち、この試合で当てはまるもの(表示用の1行ずつ)</summary>
    private static List<string> ExtraAwards(List<Entry> entries)
    {
        var list = new List<string>();

        // 最速キル: この試合で最初にキルした人(自爆は除く)
        var firstKill = entries
            .Where(x => x.State.IsDead && x.State.RealKiller.dateTime != DateTime.MinValue)
            .Select(x => (victim: x, killer: x.State.RealKiller.killerid, at: x.State.RealKiller.dateTime))
            .Where(k => k.killer != k.victim.Id && k.killer != byte.MaxValue && entries.Any(e => e.Id == k.killer))
            .OrderBy(k => k.at)
            .FirstOrDefault();
        if (firstKill.victim != null)
        {
            var killer = entries.First(e => e.Id == firstKill.killer);
            var sec = startedAt != DateTime.MinValue ? (int)Math.Max(0, (firstKill.at - startedAt).TotalSeconds) : -1;
            list.Add($"・最速キル　{Who(killer)}" + (sec >= 0 ? $"（開始から{sec}秒）" : ""));
        }

        // キル王: 2キル以上で一番多い人(同数なら出さない)
        var topKill = Top(entries, x => x.Kills, 2);
        if (topKill != null) list.Add($"・キル王　{Who(topKill)}（{topKill.Kills}キル）");

        // タスク王: 一番多くタスクを終えた人(同数なら出さない)
        var topTask = Top(entries, x => x.Tasks, 1);
        if (topTask != null) list.Add($"・タスク王　{Who(topTask)}（タスク{topTask.Tasks}個）");

        // 名推理: 正しい投票が一番多い人(同数なら出さない)
        var topVote = Top(entries, x => x.Votes, 1);
        if (topVote != null) list.Add($"・名推理　{Who(topVote)}（正しい投票{topVote.Votes}回）");

        // 影の薄い人: 会議があったのに一度も票が入らず、最後まで生き残った人(複数いたら1人選ぶ)
        if (meetingCount > 0)
        {
            var quiet = entries.Where(x => x.Alive && x.Received == 0).ToList();
            if (quiet.Count > 0)
            {
                var who = quiet[Math.Clamp(Pick(quiet.Count), 0, quiet.Count - 1)];
                list.Add($"・影の薄い人　{Who(who)}（票が一度も入らなかった）");
            }
        }
        return list;
    }

    /// <summary>値が min 以上で、一番の人が1人だけならその人</summary>
    private static Entry Top(List<Entry> entries, Func<Entry, int> value, int min)
    {
        var best = entries.Where(x => value(x) >= min).OrderByDescending(value).ToList();
        if (best.Count == 0) return null;
        if (best.Count > 1 && value(best[1]) == value(best[0])) return null;
        return best[0];
    }

    private static string Who(Entry e)
    {
        var name = Main.AllPlayerNames.TryGetValue(e.Id, out var n) ? n : "?";
        var role = UtilsRoleText.GetRoleName(e.State.MainRole).RemoveHtmlTags();
        return $"{name}（{role}）";
    }
}
