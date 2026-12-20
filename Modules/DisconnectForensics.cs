using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Hazel;
using InnerNet;
using UnityEngine;

namespace TownOfHost.Modules;

// 一斉切断の詳しい記録(ホスト本人のPCだけ。バグ報告には入れない)。
// 直近90秒のホストの送信を「時刻・宛先・中身(16進)」ごと、受信を「時刻・送り主のNetId」ごとに覚えておき、
// 一斉切断を見つけたら5秒待ってから Logs/Disconnects/ にファイルで書き出す(このフォルダーは自動で消さない)。
// 抜けた人と残った人で「ホストから届いたもの」「最後にホストへ届いた時刻」を比べられるようにする。
// 送る内容・受け取る内容は一切変えない(見るだけ)。時刻は SendTrafficRecorder の時計を使う。
internal static class DisconnectForensics
{
    private const double KeepSeconds = 90;
    private const int MaxSends = 40000;
    private const int MaxReceives = 60000;
    private const int MaxHexBytes = 2048;
    private const float WriteDelay = 5f;

    private sealed class Sent
    {
        public double Time;
        public SendOption Option;
        public int Length;
        public string Keys;
        public string Targets;   // "全員" か 1人あての ClientId(複数なら "," 区切り)
        public byte[] Bytes;
    }

    private readonly struct Received
    {
        public readonly double Time;
        public readonly byte Top;
        public readonly byte Sub;
        public readonly uint NetId;
        public readonly byte Call;
        public readonly int Length;
        public Received(double time, byte top, byte sub, uint netId, byte call, int length)
        { Time = time; Top = top; Sub = sub; NetId = netId; Call = call; Length = length; }
    }

    private sealed class Leave
    {
        public double Time;
        public int ClientId;
        public int PlayerId = -1;
        public string Name;
        public string Platform;
        public string Role;
        public string Reason;
    }

    private sealed class Person
    {
        public int ClientId;
        public int PlayerId = -1;
        public string Name;
        public string Platform;
        public string Role;
    }

    private static readonly object gate = new();
    private static readonly Queue<Sent> sends = new();
    private static readonly Queue<Received> receives = new();
    private static readonly List<Leave> leaves = new();
    // 抜けた後は ClientData から引けないので、NetId → 持ち主を最後に見た状態で覚えておく
    private static readonly Dictionary<uint, Person> owners = new();
    private static double voteAt = double.NaN;
    private static double pendingFirstAt = double.NaN;
    private static string pendingReason;
    private static bool failed;

    private static bool Enabled => !Main.IsAndroid() && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;

    internal static void BeginVoteResult(double now)
    {
        try { if (Enabled) RefreshOwners(); } catch (Exception ex) { Fail("持ち主の確認", ex); }
        lock (gate) voteAt = now;
    }

    internal static void ResetVote()
    {
        lock (gate) voteAt = double.NaN;
    }

    // 送信(ゲームの流れの中で呼ばれる)
    internal static void OnSend(double now, MessageWriter msg, string keys)
    {
        try
        {
            if (!Enabled || msg == null) return;
            var bytes = msg.ToByteArray(false);
            var e = new Sent { Time = now, Option = msg.SendOption, Length = msg.Length, Keys = keys, Targets = TargetsOf(bytes), Bytes = bytes };
            lock (gate)
            {
                sends.Enqueue(e);
                while (sends.Count > 0 && (sends.Count > MaxSends || now - sends.Peek().Time > KeepSeconds)) sends.Dequeue();
            }
        }
        catch (Exception ex) { Fail("送信", ex); }
    }

    // 受信(通信の裏側の流れで呼ばれるので、Unityの物には触らない)
    internal static void OnReceive(double now, byte top, byte sub, uint netId, byte call, int length)
    {
        try
        {
            if (Main.IsAndroid()) return;
            lock (gate)
            {
                receives.Enqueue(new Received(now, top, sub, netId, call, length));
                while (receives.Count > 0 && (receives.Count > MaxReceives || now - receives.Peek().Time > KeepSeconds)) receives.Dequeue();
            }
        }
        catch (Exception ex) { Fail("受信", ex); }
    }

    // 退出(退出の処理より前に呼ぶ。この時点ならまだ名前や役職を引ける)
    internal static void OnLeave(double now, ClientData data, DisconnectReasons reason)
    {
        try
        {
            if (!Enabled || data == null) return;
            RefreshOwners();
            var pc = data.Character;
            var leave = new Leave
            {
                Time = now,
                ClientId = data.Id,
                PlayerId = pc != null ? pc.PlayerId : -1,
                Name = pc?.Data?.PlayerName ?? data.PlayerName ?? "",
                Platform = data.PlatformData?.Platform.ToString() ?? "Unknown",
                Role = pc != null ? RoleOf(pc) : "",
                Reason = reason.ToString(),
            };
            lock (gate)
            {
                leaves.Add(leave);
                leaves.RemoveAll(l => now - l.Time > KeepSeconds);
            }
        }
        catch (Exception ex) { Fail("退出", ex); }
    }

    // 一斉切断を見つけたとき。少し待って、抜けた後の様子も入れて書き出す
    internal static void Trigger(double firstAt, string reason)
    {
        try
        {
            if (Main.IsAndroid()) return;
            RefreshOwners();
            if (!double.IsNaN(pendingFirstAt)) return;
            pendingFirstAt = firstAt;
            pendingReason = reason;
            _ = new LateTask(WritePending, WriteDelay, "DisconnectForensics", true);
        }
        catch (Exception ex) { Fail("書き出しの予約", ex); }
    }

    private static void WritePending()
    {
        var firstAt = pendingFirstAt;
        var reason = pendingReason;
        pendingFirstAt = double.NaN;
        try
        {
            var folder = Directory.CreateDirectory($"{Application.persistentDataPath}/TownOfHost-Shell/Logs/Disconnects");
            var stamp = DateTime.Now.ToString("yyyy-MM-dd_HH.mm.ss");
            var path = Path.Combine(folder.FullName, $"disconnect-{stamp}.txt");
            File.WriteAllText(path, Build(firstAt, reason), new UTF8Encoding(false));
            Logger.Info($"一斉切断の詳しい記録を保存: Logs/Disconnects/disconnect-{stamp}.txt", "DisconnectForensics");
            try { UtilsOutputLog.CopyLog(folder.FullName); }
            catch (Exception ex) { Logger.Warn($"ログ全体のコピーに失敗: {ex.GetType().Name}", "DisconnectForensics"); }
        }
        catch (Exception ex) { Fail("書き出し", ex); }
    }

    private static string Build(double firstAt, string reason)
    {
        List<Sent> sentList;
        List<Received> recvList;
        List<Leave> leaveList;
        Dictionary<uint, Person> ownerMap;
        double vote;
        lock (gate)
        {
            sentList = sends.ToList();
            recvList = receives.ToList();
            leaveList = leaves.ToList();
            ownerMap = new Dictionary<uint, Person>(owners);
            vote = voteAt;
        }
        string Rel(double t) => $"{t - firstAt:+0.000;-0.000;0.000}";
        Person OwnerOf(uint netId) => ownerMap.TryGetValue(netId, out var p) ? p : null;

        var sb = new StringBuilder();
        sb.AppendLine("==== TOH-Shell 一斉切断の詳しい記録 ====");
        sb.AppendLine($"保存: {DateTime.Now:yyyy-MM-dd HH:mm:ss}  理由: {reason}");
        sb.AppendLine($"MOD: v{Main.PluginShowVersion}  Among Us: {Application.version}  マップ: {(ShipStatus.Instance ? ShipStatus.Instance.name : "-")}  場面: {(GameStates.IsMeeting ? "会議" : GameStates.IsInTask ? "タスク" : GameStates.IsLobby ? "ロビー" : "その他")}");
        sb.AppendLine($"時刻はすべて「1人目が抜けた時刻」からの秒。投票結果: {(double.IsNaN(vote) ? "記録なし" : Rel(vote))}");
        sb.AppendLine();

        // 人ごとの比較(抜けた人と残った人)
        var people = new Dictionary<int, (Person P, Leave L)>();
        foreach (var p in ownerMap.Values) if (p.ClientId >= 0 && !people.ContainsKey(p.ClientId)) people[p.ClientId] = (p, null);
        foreach (var l in leaveList)
        {
            var p = people.TryGetValue(l.ClientId, out var x) ? x.P : new Person { ClientId = l.ClientId, PlayerId = l.PlayerId, Name = l.Name, Platform = l.Platform, Role = l.Role };
            people[l.ClientId] = (p, l);
        }
        var hostId = AmongUsClient.Instance ? AmongUsClient.Instance.ClientId : -1;
        var rxByClient = recvList.Where(r => r.NetId != 0).GroupBy(r => OwnerOf(r.NetId)?.ClientId ?? -1).ToDictionary(g => g.Key, g => g.ToList());
        var toClient = new Dictionary<int, List<Sent>>();
        foreach (var s in sentList)
            if (s.Targets != "全員")
                foreach (var id in s.Targets.Split(',').Select(t => int.TryParse(t, out var v) ? v : -1))
                    (toClient.TryGetValue(id, out var list) ? list : toClient[id] = new List<Sent>()).Add(s);

        sb.AppendLine("---- 人ごと (抜けた時刻 / ホストに最後に届いた時刻 / 直前15秒に届いた件数 -15..-1 / ホストから1人あてに届いた件数) ----");
        foreach (var (p, l) in people.Values.OrderBy(v => v.L == null ? 1 : 0).ThenBy(v => v.L?.Time ?? 0))
        {
            if (p.ClientId == hostId) continue;
            rxByClient.TryGetValue(p.ClientId, out var rx);
            rx ??= new List<Received>();
            var before = rx.Where(r => r.Time < firstAt).ToList();
            var last = before.Count > 0 ? Rel(before.Max(r => r.Time)) : "なし";
            var perSec = string.Join(" ", Enumerable.Range(1, 15).Reverse().Select(s => before.Count(r => firstAt - r.Time <= s && firstAt - r.Time > s - 1)));
            toClient.TryGetValue(p.ClientId, out var direct);
            var directBefore = direct?.Count(s => s.Time < firstAt) ?? 0;
            var state = l == null ? "残った" : $"抜けた {Rel(l.Time)} ({l.Reason})";
            sb.AppendLine($"Client{p.ClientId} P{p.PlayerId} {p.Name} [{p.Platform}] {p.Role} | {state} | 最後の受信 {last} | {perSec} | 1人あて {directBefore}件");
        }
        sb.AppendLine();

        // 抜けた人にだけ届いて、残った人には届いていない種類
        var leftIds = leaveList.Select(l => l.ClientId).ToHashSet();
        var stayIds = people.Keys.Where(id => !leftIds.Contains(id) && id != hostId).ToHashSet();
        if (leftIds.Count > 0 && stayIds.Count > 0)
        {
            static IEnumerable<string> KindsOf(IEnumerable<Sent> list) => list.SelectMany(s => s.Keys.Split(',')).Distinct();
            var leftKinds = KindsOf(leftIds.SelectMany(id => toClient.TryGetValue(id, out var v) ? v : new List<Sent>()).Where(s => s.Time < firstAt)).ToHashSet();
            var stayKinds = KindsOf(stayIds.SelectMany(id => toClient.TryGetValue(id, out var v) ? v : new List<Sent>()).Where(s => s.Time < firstAt)).ToHashSet();
            sb.AppendLine("---- 抜けた人にだけ1人あてで届いた種類 ----");
            foreach (var k in leftKinds.Except(stayKinds)) sb.AppendLine($"  {k}");
            sb.AppendLine("---- 残った人にだけ1人あてで届いた種類 ----");
            foreach (var k in stayKinds.Except(leftKinds)) sb.AppendLine($"  {k}");
            sb.AppendLine();
        }

        // NetId の持ち主(受信の送り主を引くため)
        sb.AppendLine("---- NetId の持ち主 ----");
        foreach (var kv in ownerMap.OrderBy(kv => kv.Key)) sb.AppendLine($"  NetId{kv.Key} = Client{kv.Value.ClientId} P{kv.Value.PlayerId} {kv.Value.Name}");
        sb.AppendLine();

        // ホストの送信をすべて(宛先・中身つき)
        sb.AppendLine($"---- ホストの送信 {sentList.Count}件 (時刻 / 送り方 / 長さ / 宛先 / 種類 / 中身16進) ----");
        foreach (var s in sentList)
        {
            var hex = s.Bytes.Length <= MaxHexBytes ? Convert.ToHexString(s.Bytes) : Convert.ToHexString(s.Bytes, 0, MaxHexBytes) + "…";
            sb.AppendLine($"{Rel(s.Time)} {s.Option} {s.Length}B to={s.Targets} {s.Keys} | {hex}");
        }
        sb.AppendLine();

        // 受信(移動の通知は件数が多いので、人ごとの表で見る。それ以外を時刻順に)
        sb.AppendLine("---- ホストの受信 (移動以外) ----");
        foreach (var r in recvList)
        {
            if (r.Top is 5 or 6 && r.Sub == 1 && IsMovement(r.NetId)) continue;
            var who = OwnerOf(r.NetId);
            var whoText = r.NetId == 0 ? "" : who == null ? $"NetId{r.NetId}" : $"NetId{r.NetId}(Client{who.ClientId} {who.Name})";
            var kind = r.Top is 5 or 6
                ? r.Sub switch { 1 => "Data", 2 => $"RPC {CallName(r.Call)}", 4 => "Spawn", 5 => "Despawn", _ => $"Sub{r.Sub}" }
                : r.Top switch { 4 => "退出通知", 7 => "参加通知", 11 => "キック通知", _ => $"Tag{r.Top}" };
            sb.AppendLine($"{Rel(r.Time)} {(r.Top == 6 ? "1人あて" : "全員")} {r.Length}B {kind} {whoText}");
        }
        sb.AppendLine("==== ここまで ====");
        return sb.ToString();
    }

    // 移動(CustomNetworkTransform)の NetId かどうか
    private static readonly HashSet<uint> movementIds = new();
    private static bool IsMovement(uint netId)
    {
        lock (gate) return movementIds.Contains(netId);
    }

    // NetId → 持ち主。ゲームの流れの中で呼ぶ
    private static void RefreshOwners()
    {
        var map = new Dictionary<uint, Person>();
        var moves = new HashSet<uint>();
        foreach (var pc in PlayerControl.AllPlayerControls)
        {
            if (pc == null) continue;
            var client = AmongUsClient.Instance?.allClients?.ToArray()?.FirstOrDefault(c => c?.Character == pc);
            var p = new Person
            {
                ClientId = pc.OwnerId,
                PlayerId = pc.PlayerId,
                Name = pc.Data?.PlayerName ?? "",
                Platform = client?.PlatformData?.Platform.ToString() ?? "",
                Role = RoleOf(pc),
            };
            if (CustomNetObject.AllObjects.Any(c => c?.PlayerControl == pc)) { p.Name = "(ダミー)"; p.Role = "ダミー"; }
            map[pc.NetId] = p;
            if (pc.NetTransform != null) { map[pc.NetTransform.NetId] = p; moves.Add(pc.NetTransform.NetId); }
            if (pc.MyPhysics != null) map[pc.MyPhysics.NetId] = p;
        }
        lock (gate)
        {
            foreach (var kv in map) owners[kv.Key] = kv.Value;
            foreach (var id in moves) movementIds.Add(id);
        }
    }

    private static string RoleOf(PlayerControl pc)
    {
        try { return pc.GetCustomRole().ToString(); }
        catch { return ""; }
    }

    // 送ったメッセージの宛先(1人あてなら ClientId)
    private static string TargetsOf(byte[] bytes)
    {
        var ids = new List<string>();
        var all = false;
        var reader = MessageReader.Get(bytes);
        try
        {
            while (reader.Position < reader.Length)
            {
                var top = reader.ReadMessage();
                if (top.Tag == 6) { top.ReadInt32(); ids.Add(top.ReadPackedInt32().ToString()); }
                else all = true;
            }
        }
        finally { reader.Recycle(); }
        if (all || ids.Count == 0) return "全員";
        return string.Join(",", ids.Distinct());
    }

    private static string CallName(byte call)
    {
        if (Enum.IsDefined(typeof(RpcCalls), call)) return ((RpcCalls)call).ToString();
        if (Enum.IsDefined(typeof(CustomRPC), (int)call)) return ((CustomRPC)call).ToString();
        return call.ToString();
    }

    private static void Fail(string what, Exception ex)
    {
        if (failed) return;
        failed = true;
        Logger.Warn($"詳しい記録({what})に失敗: {ex.GetType().Name}", "DisconnectForensics");
    }
}
