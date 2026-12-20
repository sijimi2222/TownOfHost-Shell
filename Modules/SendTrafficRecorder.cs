using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using HarmonyLib;
using Hazel;
using InnerNet;
using UnityEngine;

namespace TownOfHost.Modules;

// 一斉切断(何人もが同時に抜ける)の原因を調べるための記録。
// ホストが送ったものと受け取ったものを直近数秒ぶんだけ覚えておき、
// 3人以上がほぼ同時に抜けたとき・ホスト自身が切れたときに、
// 1人目が抜ける直前に「何を・どれだけ・誰から/誰あてに」やり取りしていたかをログに出す。
// 送る内容・受け取る内容は一切変えない(見るだけ)。
[HarmonyPatch]
public static class SendTrafficRecorder
{
    private const double KeepSeconds = 10;
    private const int MaxEntries = 12000;
    private const double BurstWindow = 1.5;
    private const int BurstCount = 3;

    private sealed class Entry
    {
        public double Time;
        public bool Received;
        public SendOption Option;
        public int Length;
        public string Keys;            // 送信: 記録した時点で文字にしたもの
        public List<RawPart> Raw;      // 受信: 通信の受け口で読んだ生の中身(名前は出すときに調べる)
    }

    private readonly struct RawPart
    {
        public readonly byte Top;   // 5=全員あて 6=1人あて それ以外はそのままの種類番号
        public readonly byte Sub;   // 1=Data 2=RPC 4=Spawn 5=Despawn など(Top 5/6 のとき)
        public readonly uint NetId;
        public readonly byte Call;
        public RawPart(byte top, byte sub, uint netId, byte call) { Top = top; Sub = sub; NetId = netId; Call = call; }
    }

    // 受け取りは通信の裏側の流れで呼ばれるので、Unityの時計ではなくこちらを使い、出し入れは鍵をかける
    private static readonly Stopwatch clock = Stopwatch.StartNew();
    private static readonly object gate = new();
    private static readonly VoteTrafficWindow voteTraffic = new();
    private static readonly Queue<Entry> entries = new();
    private static readonly Queue<(double Time, string Platform)> leaves = new();
    private static double lastDumpAt = -100;
    private static bool failedSend, failedReceive;

    private static double Now => clock.Elapsed.TotalSeconds;

    internal static void BeginVoteResult()
    {
        var now = Now;
        lock (gate) voteTraffic.Begin(now);
        DisconnectForensics.BeginVoteResult(now);
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start)), HarmonyPrefix]
    private static void OnNextMeeting()
    {
        lock (gate) voteTraffic.Reset();
        DisconnectForensics.ResetVote();
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd)), HarmonyPostfix]
    private static void OnRoundEnd()
    {
        lock (gate) voteTraffic.Reset();
    }

    private static void Add(Entry e)
    {
        lock (gate)
        {
            voteTraffic.Record(e.Time, e.Received, e.Option == SendOption.Reliable, e.Keys == "(空)", e.Length);
            entries.Enqueue(e);
            while (entries.Count > 0 && (entries.Count > MaxEntries || e.Time - entries.Peek().Time > KeepSeconds)) entries.Dequeue();
        }
    }

    public static void Record(MessageWriter msg)
    {
        try
        {
            if (msg == null || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
            var now = Now;
            var keys = Describe(msg);
            Add(new Entry { Time = now, Option = msg.SendOption, Length = msg.Length, Keys = keys });
            DisconnectForensics.OnSend(now, msg, keys);
        }
        catch (Exception ex)
        {
            if (failedSend) return;
            failedSend = true;
            Logger.Warn($"送信の記録に失敗: {ex.GetType().Name}", "TrafficDump");
        }
    }

    // ホストが受け取ったもの(サーバー経由で届いた他の人の通信・退出通知など)
    [HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.HandleMessage)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void HandleMessagePrefix(InnerNetClient __instance, MessageReader reader, SendOption sendOption)
    {
        try
        {
            if (reader == null || __instance == null || !__instance.AmHost) return;
            var raw = new List<RawPart>(4);
            var now = Now;
            var copy = MessageReader.Get(reader);
            try
            {
                var top = (byte)copy.Tag;
                if (top is 5 or 6)
                {
                    copy.ReadInt32(); // GameId
                    if (top == 6) copy.ReadPackedInt32();
                    while (copy.Position < copy.Length)
                    {
                        var sub = copy.ReadMessage();
                        uint netId = 0;
                        byte call = 0;
                        if (sub.Tag is 1 or 2 && sub.Length > 0)
                        {
                            netId = sub.ReadPackedUInt32();
                            if (sub.Tag == 2 && sub.Position < sub.Length) call = sub.ReadByte();
                        }
                        raw.Add(new RawPart(top, sub.Tag, netId, call));
                        DisconnectForensics.OnReceive(now, top, sub.Tag, netId, call, sub.Length);
                    }
                }
                else
                {
                    raw.Add(new RawPart(top, 0, 0, 0));
                    DisconnectForensics.OnReceive(now, top, 0, 0, 0, reader.Length);
                }
            }
            finally { copy.Recycle(); }
            Add(new Entry { Time = now, Received = true, Option = sendOption, Length = reader.Length, Raw = raw });
        }
        catch (Exception ex)
        {
            if (failedReceive) return;
            failedReceive = true;
            Logger.Warn($"受信の記録に失敗: {ex.GetType().Name}", "TrafficDump");
        }
    }

    // 送ったメッセージの中身を「種類:相手」の短い文字に直す(例: RPC SnapTo>ダミー>全員)
    private static string Describe(MessageWriter msg)
    {
        var parts = new List<string>();
        var reader = MessageReader.Get(msg.ToByteArray(false));
        try
        {
            while (reader.Position < reader.Length)
            {
                var top = reader.ReadMessage();
                if (top.Tag is not (5 or 6))
                {
                    parts.Add($"Tag{top.Tag}");
                    continue;
                }
                top.ReadInt32(); // GameId
                var to = top.Tag == 6 ? "1人" : "全員";
                if (top.Tag == 6) top.ReadPackedInt32();
                while (top.Position < top.Length)
                {
                    var sub = top.ReadMessage();
                    switch (sub.Tag)
                    {
                        case 1:
                            parts.Add($"Data>{Owner(sub.ReadPackedUInt32(), false)}>{to}");
                            break;
                        case 2:
                            var netId = sub.ReadPackedUInt32();
                            var call = sub.ReadByte();
                            parts.Add($"RPC {CallName(call)}>{Owner(netId, false)}>{to}");
                            break;
                        case 4: parts.Add($"Spawn>{to}"); break;
                        case 5: parts.Add($"Despawn>{to}"); break;
                        default: parts.Add($"Sub{sub.Tag}>{to}"); break;
                    }
                }
            }
        }
        finally { reader.Recycle(); }
        return parts.Count == 0 ? "(空)" : string.Join(",", parts);
    }

    // 受け取ったものを文字にする(出すとき=ゲームの流れの中で呼ぶ)。RPCは送り主の名前も付ける
    private static string DescribeReceived(List<RawPart> raw)
    {
        var parts = new List<string>(raw.Count);
        foreach (var p in raw)
        {
            if (p.Top is not (5 or 6))
            {
                parts.Add(p.Top switch { 4 => "退出通知", 7 => "参加通知", 11 => "キック通知", _ => $"Tag{p.Top}" });
                continue;
            }
            var to = p.Top == 6 ? "1人" : "全員";
            parts.Add(p.Sub switch
            {
                1 => $"Data>{Owner(p.NetId, false)}>{to}",
                2 => $"RPC {CallName(p.Call)}>{Owner(p.NetId, true)}>{to}",
                4 => $"Spawn>{to}",
                5 => $"Despawn>{to}",
                _ => $"Sub{p.Sub}>{to}",
            });
        }
        return parts.Count == 0 ? "(空)" : string.Join(",", parts);
    }

    private static string CallName(byte call)
    {
        if (Enum.IsDefined(typeof(RpcCalls), call)) return ((RpcCalls)call).ToString();
        if (Enum.IsDefined(typeof(CustomRPC), (int)call)) return ((CustomRPC)call).ToString();
        return call.ToString();
    }

    // そのNetIdが見た目用ダミー・プレイヤー・その他のどれか。withName のときはプレイヤー名も付ける
    private static string Owner(uint netId, bool withName)
    {
        foreach (var cno in CustomNetObject.AllObjects)
            if (cno?.PlayerControl != null && cno.PlayerControl.NetId == netId) return $"ダミー({cno.GetType().Name})";
        foreach (var pc in PlayerControl.AllPlayerControls)
        {
            if (pc == null) continue;
            var who = withName ? $"({pc.PlayerId}:{pc.Data?.PlayerName})" : "";
            if (pc.NetId == netId) return "プレイヤー" + who;
            if (pc.NetTransform != null && pc.NetTransform.NetId == netId) return "プレイヤー移動" + who;
            if (pc.MyPhysics != null && pc.MyPhysics.NetId == netId) return "プレイヤー物理" + who;
        }
        if (GameData.Instance != null)
            foreach (var info in GameData.Instance.AllPlayers)
                if (info != null && info.NetId == netId) return "プレイヤー情報";
        if (ShipStatus.Instance != null && ShipStatus.Instance.NetId == netId) return "マップ";
        return withName ? $"不明(NetId{netId})" : "その他";
    }

    // 退出の処理が始まる前(MODの後始末の送信より前)に時刻を取る
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerLeft)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void OnPlayerLeftPrefix([HarmonyArgument(0)] ClientData data, [HarmonyArgument(1)] DisconnectReasons reason)
    {
        try
        {
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
            var now = Now;
            DisconnectForensics.OnLeave(now, data, reason);
            leaves.Enqueue((now, data?.PlatformData?.Platform.ToString() ?? "Unknown"));
            while (leaves.Count > 0 && now - leaves.Peek().Time > BurstWindow) leaves.Dequeue();
            if (leaves.Count >= BurstCount && now - lastDumpAt > 10)
            {
                lastDumpAt = now;
                Dump($"{leaves.Count}人が{BurstWindow}秒以内に抜けた", leaves.Peek().Time,
                    $"leave left={leaves.Count} plat={string.Join(".", leaves.Select(l => l.Platform))}");
                DisconnectForensics.Trigger(leaves.Peek().Time, $"{leaves.Count}人が{BurstWindow}秒以内に抜けた");
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"一斉切断の記録に失敗: {ex.GetType().Name}", "TrafficDump");
        }
    }

    // ホスト自身の接続が切れたとき(自分で抜けた・部屋を閉じた等の普通の終わり方は除く)
    [HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.DisconnectInternal)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void DisconnectInternalPrefix(InnerNetClient __instance, [HarmonyArgument(0)] DisconnectReasons reason)
    {
        try
        {
            if (__instance == null || __instance != AmongUsClient.Instance || !__instance.AmHost) return;
            if (reason is DisconnectReasons.ExitGame or DisconnectReasons.Destroy) return;
            var now = Now;
            if (now - lastDumpAt <= 10) return;
            lastDumpAt = now;
            Dump($"ホスト自身が切断 理由:{reason}", now, $"host_dc reason={reason}");
            DisconnectForensics.Trigger(now, $"ホスト自身が切断 理由:{reason}");
        }
        catch (Exception ex)
        {
            Logger.Warn($"ホスト切断の記録に失敗: {ex.GetType().Name}", "TrafficDump");
        }
    }

    // firstAt = 1人目が抜けた時刻。その前に何があったかを中心に出す
    public static void Dump(string reason, double firstAt, string reportHead)
    {
        List<Entry> all;
        string voteSummary;
        lock (gate)
        {
            all = entries.ToList();
            voteSummary = voteTraffic.Describe(firstAt);
        }
        var before = all.Where(e => e.Time < firstAt).ToList();
        var after = all.Count - before.Count;
        string Keys(Entry e) => e.Received ? DescribeReceived(e.Raw) : e.Keys;

        try { NoteForBugReport(reportHead, before, firstAt, Keys); }
        catch (Exception ex) { Logger.Warn($"バグ報告用の要約に失敗: {ex.GetType().Name}", "TrafficDump"); }

        var sent = before.Where(e => !e.Received).ToList();
        var recv = before.Where(e => e.Received).ToList();
        Logger.Info($"==== 通信記録 ({reason}) 1人目が抜ける前{KeepSeconds}秒: 送信{sent.Count}件/{sent.Sum(e => e.Length)}B 受信{recv.Count}件/{recv.Sum(e => e.Length)}B 抜けた後{after}件 ====", "TrafficDump");
        if (voteSummary != null) Logger.Info(voteSummary, "TrafficDump");
        if (before.Count == 0) return;

        // 1秒ごとの件数(1人目が抜けた時刻から数えて、古い順)
        var perSecond = new StringBuilder();
        for (var s = 8; s >= 1; s--)
        {
            var inSec = before.Where(e => firstAt - e.Time <= s && firstAt - e.Time > s - 1).ToList();
            var so = inSec.Where(e => !e.Received).ToList();
            var ri = inSec.Where(e => e.Received).ToList();
            perSecond.Append($"[-{s}秒 送{so.Count}件/{so.Sum(e => e.Length)}B 受{ri.Count}件/{ri.Sum(e => e.Length)}B] ");
        }
        Logger.Info(perSecond.ToString(), "TrafficDump");

        // 中身の種類ごとの件数(多い順)
        void Kinds(string label, List<Entry> list, int take)
        {
            var kinds = list.SelectMany(e => Keys(e).Split(','))
                .GroupBy(k => k)
                .Select(g => (key: g.Key, count: g.Count()))
                .OrderByDescending(x => x.count)
                .Take(take);
            foreach (var (key, count) in kinds) Logger.Info($"  {label} {count}件  {key}", "TrafficDump");
        }
        Kinds("送", sent, 15);
        Kinds("受", recv, 25);

        // 大きかったもの
        foreach (var e in before.OrderByDescending(e => e.Length).Take(5))
            Logger.Info($"  大: {(e.Received ? "受" : "送")} {e.Length}B {e.Option} -{firstAt - e.Time:0.00}秒 {Trim(Keys(e))}", "TrafficDump");

        // 1人目が抜ける直前の中身を順番に(移動の通知は多すぎるので除く)
        var last = before.Where(e => firstAt - e.Time <= 3)
            .Select(e => (e, k: Keys(e)))
            .Where(x => !x.k.StartsWith("Data>プレイヤー移動"))
            .TakeLast(50);
        foreach (var (e, k) in last)
            Logger.Info($"  直前: -{firstAt - e.Time:0.000}秒 {(e.Received ? "受" : "送")} {e.Length}B {e.Option} {Trim(k)}", "TrafficDump");
        Logger.Info("==== 通信記録ここまで ====", "TrafficDump");
    }

    // バグ報告フォームで送られるログ(BugReportRoundLog)に、名前を含まない短い要約を残す。
    // 他のホストの部屋で起きた一斉切断も、報告が届けば傾向を比べられるようにするため。
    // 入れるのは件数・バイト数・通信の種類(英字の番号名)・機種だけ。
    private static void NoteForBugReport(string head, List<Entry> before, double firstAt, Func<Entry, string> keys)
    {
        var recent = before.Where(e => firstAt - e.Time <= 2).ToList();
        var sent = recent.Where(e => !e.Received).ToList();
        var recv = recent.Where(e => e.Received).ToList();
        BugReportRoundLog.Note($"traffic {head}");
        BugReportRoundLog.Note($"traffic_2s sent={sent.Count}n.{sent.Sum(e => e.Length)}B recv={recv.Count}n.{recv.Sum(e => e.Length)}B");
        string Top(List<Entry> list) => string.Join(" ", list
            .SelectMany(e => keys(e).Split(','))
            .Select(KindCode)
            .Where(k => k != "Data")
            .GroupBy(k => k)
            .OrderByDescending(g => g.Count())
            .Take(4)
            .Select(g => $"{g.Key}={g.Count()}"));
        BugReportRoundLog.Note($"traffic_sent {Top(sent)}");
        BugReportRoundLog.Note($"traffic_recv {Top(recv)}");
    }

    // 「RPC SnapTo>プレイヤー>全員」→「RPC_SnapTo」のように英字だけの種類名にする
    private static string KindCode(string part)
    {
        var head = part.Split('>')[0];
        return head switch
        {
            "退出通知" => "Leave",
            "参加通知" => "Join",
            "キック通知" => "Kick",
            "(空)" => "Empty",
            _ => head.Replace(' ', '_'),
        };
    }

    private static string Trim(string s) => s.Length <= 300 ? s : s[..300] + "…";
}
