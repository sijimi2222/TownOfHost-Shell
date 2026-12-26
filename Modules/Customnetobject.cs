using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.InnerNet.GameDataMessages;
using Hazel;
using InnerNet;
using UnityEngine;

namespace TownOfHost.Modules;

public class CustomNetObject
{
    public static readonly List<CustomNetObject> AllObjects = new();
    private static int MaxId = -1;

    private static readonly Queue<Action> SpawnQueue = new();
    private static readonly Queue<Action> VisualSpawnQueue = new();
    private static bool visualCoolingDown;
    private static bool IsSpawning = false;
    private static uint spawnGeneration;
    // Includes queued/partially constructed objects, before AllObjects registration.
    private static readonly HashSet<CustomNetObject> OwnedObjects = new();
    private static AmongUsClient sessionClient;
    private static int sessionGame;
    private AmongUsClient spawnClient;
    private int spawnGame;
    private uint objectGeneration;
    private bool bound, retired, failureNotified, spawnPublishAttempted;
    private static bool CurrentSpawn(uint generation, AmongUsClient client, int game)
        => generation == spawnGeneration && client != null && client == AmongUsClient.Instance
            && client.AmHost && client.AmConnected && client.GameId == game
            && client.GameState == AmongUsClient.GameStates.Started && !GameStates.IsEnded;

    private bool CanTransmit => !retired && (bound
        ? CurrentSpawn(objectGeneration, spawnClient, spawnGame)
        : CurrentSpawn(spawnGeneration, AmongUsClient.Instance, AmongUsClient.Instance?.GameId ?? 0));

    private bool spawnAssignmentsComplete;
    protected int Id;
    public PlayerControl PlayerControl;
    public Vector2 Position;

    protected virtual bool IsDynamic => false;
    protected virtual bool CanCreate => true;
    protected virtual bool DelayPlayerIdReset => false;
    // Opt-in for Nova's large visual pool. Other CNO consumers keep their existing cadence/envelopes.
    protected virtual bool BatchSpawnAssignments => false;
    protected virtual float SpawnInterval => 0.4f;

    // ===== クライアントモード (全員が Shell を入れている部屋) =====
    // 絵で出せる役は ClientDrawn を true にする。その時は体を作らず、OnCreated の代わりに OnDrawn が呼ばれる。
    // ホストモードでは Drawn が必ず false なので、今までの処理と通信は変わらない。
    protected virtual bool ClientDrawn => false;
    protected virtual byte ClientViewer => ClientDraw.Everyone;
    protected virtual void OnDrawn() { }
    protected bool Drawn { get; private set; }
    private ushort drawId;
    private ClientLook drawnLook;
    private Vector2 drawnAt;

    /// <summary>絵を出す・変える・動かす。クライアントモードで出していなければ何もせず false</summary>
    public bool DrawAt(ClientLook look, Vector2 position)
    {
        if (!Drawn) return false;
        if (retired || !CanTransmit) return true;
        if (look.Follow == ClientLook.Nobody) Position = position;
        if (look != drawnLook) ClientDraw.Show(drawId, ClientViewer, look, position);
        else if ((position - drawnAt).sqrMagnitude > 0.0001f) ClientDraw.Move(drawId, ClientViewer, position);
        else return true;
        drawnLook = look;
        drawnAt = position;
        return true;
    }

    /// <summary>who に付いて動く絵を出す。offset は体の位置からのずれ</summary>
    public bool DrawOn(ClientLook look, PlayerControl who, Vector2 offset)
        => Drawn && (who == null || DrawAt(look with { Follow = who.PlayerId }, offset));

    /// <summary>絵を消す (もう一度 DrawAt すれば出せる)</summary>
    protected void EndDraw()
    {
        if (drawnLook.Art == ClientArt.None) return;
        drawnLook = default;
        ClientDraw.Remove(drawId, ClientViewer);
    }

    private void StartDrawing(Vector2 position)
    {
        Drawn = true;
        drawId = ClientDraw.NewId();
        Position = position;
        ++MaxId;
        Id = MaxId;
        if (MaxId == int.MaxValue) MaxId = -1;
        AllObjects.Add(this);
        if (!CanCreate) { Despawn(); return; }
        try { OnDrawn(); }
        catch (Exception e)
        {
            Logger.Error(e.ToString(), "CNO.OnDrawn");
            FailCreation();
        }
    }

    public void Despawn()
    {
        // Retire first: callbacks, repeated cleanup and reentrant failure handlers cannot respawn it.
        if (retired) return;
        retired = true;
#if SHELL_DEBUG_CONTROLLER
        using var debugTraffic = TownOfHost.Development.ShellDebugTraffic.Begin(this, "remove");
#endif
        var client = bound ? spawnClient : AmongUsClient.Instance;
        var capturedPC = PlayerControl;
        bool canSend = bound
            ? spawnPublishAttempted && CurrentSpawn(objectGeneration, client, spawnGame)
            : CurrentSpawn(spawnGeneration, client, client?.GameId ?? 0);
        try
        {
            if (capturedPC != null && canSend)
            {
                var writer = MessageWriter.Get(SendOption.Reliable);
                try
                {
                    writer.StartMessage(5); writer.Write(client.GameId);
                    writer.StartMessage(5); writer.WritePacked(capturedPC.NetId);
                    writer.EndMessage(); writer.EndMessage();
                    client.SendOrDisconnect(writer);
                }
                finally { writer.Recycle(); }
            }
        }
        catch (Exception e) { Logger.Error(e.GetType().Name, "CNO.Despawn"); }
        finally
        {
            if (Drawn)
            {
                try { EndDraw(); }
                catch (Exception e) { Logger.Error(e.GetType().Name, "CNO.Despawn.Draw"); }
            }
            // Local ownership cleanup must not depend on a live connection/current host.
            if (capturedPC != null)
            {
                try { capturedPC.gameObject.SetActive(false); } catch { }
                try { PlayerControl.AllPlayerControls.Remove(capturedPC); }
                catch (Exception e) { Logger.Error(e.GetType().Name, "CNO.Despawn.Players"); }
                RemoveDummyGameData(capturedPC);
                try { if (client != null) client.RemoveNetObject(capturedPC); }
                catch (Exception e) { Logger.Error(e.GetType().Name, "CNO.Despawn.Local"); }
                try { UnityEngine.Object.Destroy(capturedPC.gameObject); }
                catch (Exception e) { Logger.Error(e.GetType().Name, "CNO.Despawn.Destroy"); }
            }
            AllObjects.Remove(this);
            OwnedObjects.Remove(this);
        }
    }

    private static void RemoveDummyGameData(PlayerControl pc)
    {
        try
        {
            var players = GameData.Instance?.AllPlayers;
            if (players == null || pc == null) return;
            for (int i = players.Count - 1; i >= 0; i--)
                if (players[i] != null && players[i].PlayerId == 254 && players[i].Object == pc)
                    players.RemoveAt(i);
        }
        catch (Exception e) { Logger.Error(e.GetType().Name, "CNO.Despawn.GameData"); }
    }

    private void FailCreation()
    {
        if (retired) return;
        if (!failureNotified)
        {
            failureNotified = true;
            try { OnCreateFailed(); }
            catch (Exception e) { Logger.Error(e.GetType().Name, "CNO.CreateFailed"); }
        }
        Despawn();
    }

    protected void Hide(PlayerControl player)
    {
        if (!CanTransmit) return;

        if (player.AmOwner)
        {
            var hiddenPlayer = PlayerControl;
            var client = AmongUsClient.Instance;
            int game = client.GameId;
            uint generation = spawnGeneration;
            _ = new LateTask(() =>
            {
                if (!CurrentSpawn(generation, client, game) || !hiddenPlayer || PlayerControl != hiddenPlayer) return;
                try { hiddenPlayer.transform.FindChild("Names").FindChild("NameText_TMP").gameObject.SetActive(false); }
                catch { }
                hiddenPlayer.Visible = false;
            }, 0.1f, "CNO.Hide.Local", true);
            return;
        }

        MessageWriter writer = MessageWriter.Get(SendOption.Reliable);
        try
        {
        writer.StartMessage(6);
        writer.Write(AmongUsClient.Instance.GameId);
        writer.WritePacked(player.OwnerId);
        writer.StartMessage(5);
        writer.WritePacked(PlayerControl.NetId);
        writer.EndMessage();
        writer.EndMessage();
        AmongUsClient.Instance.SendOrDisconnect(writer);
        }
        finally { writer.Recycle(); }
    }

    protected virtual void OnFixedUpdate()
    {
        if (!IsDynamic) return;
        try
        {
            if (!AmongUsClient.Instance.AmHost) return;
            ushort num = (ushort)(PlayerControl.NetTransform.lastSequenceId + 2U);
            MessageWriter mw = AmongUsClient.Instance.StartRpcImmediately(
                PlayerControl.NetTransform.NetId, 21, SendOption.None);
            NetHelpers.WriteVector2(Position, mw);
            mw.Write(num);
            AmongUsClient.Instance.FinishRpcImmediately(mw);
        }
        catch { }
    }

    // ホストの服の名前・帽子・ペットなどの値を直接書き換えて戻すと、そのたびにゲーム側の文字列が新しく作られ、
    // ゲーム側のメモリ管理から見えずに回収されて、後でその値を読んだ時にゲームごと落ちる (2026-12-12 の落ちの原因と同じ種類)。
    // そこで SetVisualName と同じく、別の服を丸ごと作って一時的に差し替える (値の書き換えはしない)。
    protected void SetAppearance(int colorId, string skinId = "", string hatId = "", string petId = "", string visorId = "", string displayName = null)
    {
        if (PlayerControl == null || !CanTransmit) return;

        var capturedPC = PlayerControl;
        var host = PlayerControl.LocalPlayer;
        var data = host == null ? null : host.Data;
        if (data == null) return;
        var outfits = data.Outfits;
        var original = outfits[PlayerOutfitType.Default];
        if (original == null) return;
        var visual = BuildOutfit(displayName == null ? original.PlayerName : NonEmptyName(displayName), colorId, hatId ?? "", petId ?? "", skinId ?? "", visorId ?? "");

        using var sender = CustomRpcSender.Create("CNO.SetAppearance", SendOption.Reliable);
        MessageWriter writer = sender.stream;
        sender.StartMessage();

        try
        {
            outfits[PlayerOutfitType.Default] = visual;

            writer.StartMessage(1);
            writer.WritePacked(data.NetId);
            data.Serialize(writer, false);
            writer.EndMessage();

            try { capturedPC.Shapeshift(host, false); }
            catch (Exception e) { Logger.Error(e.ToString(), "CNO.SetAppearance.Shapeshift"); }

            sender.StartRpc(capturedPC.NetId, RpcCalls.Shapeshift)
                .WriteNetObject(host)
                .Write(false)
                .EndRpc();
        }
        finally
        {
            outfits[PlayerOutfitType.Default] = original;
            GC.KeepAlive(original); GC.KeepAlive(visual);
        }

        writer.StartMessage(1);
        writer.WritePacked(data.NetId);
        data.Serialize(writer, false);
        writer.EndMessage();

        sender.EndMessage();
        sender.SendMessage();
        GC.KeepAlive(original); GC.KeepAlive(visual);
    }

    // 本編の PlayerOutfit.Serialize と同じ並び (名前・色・帽子/ペット/スキン/バイザー/ネームプレート・5つの番号) を読み込ませて服を作る。
    // Deserialize はゲーム側の処理で値を入れるので、MOD から文字列の値を書き換えない
    static NetworkedPlayerInfo.PlayerOutfit BuildOutfit(string name, int colorId, string hat, string pet, string skin, string visor)
    {
        var visual = new NetworkedPlayerInfo.PlayerOutfit();
        var buffer = MessageWriter.Get(SendOption.Reliable);
        try
        {
            buffer.Write(name ?? ""); buffer.WritePacked(colorId);
            buffer.Write(hat ?? ""); buffer.Write(pet ?? ""); buffer.Write(skin ?? ""); buffer.Write(visor ?? ""); buffer.Write("");
            for (int i = 0; i < 5; i++) buffer.Write((byte)0);
            var reader = MessageReader.Get(buffer.ToByteArray(false));
            try { visual.Deserialize(reader); }
            finally { reader.Recycle(); }
        }
        finally { buffer.Recycle(); }
        return visual;
    }

    // Nova's visual transaction never edits the borrowed host outfit or invokes local
    // Shapeshift on a dummy whose CachedPlayerData aliases the host. Vanilla still receives
    // the same temporary-info -> Shapeshift -> original-info sequence.
    protected void SetVisualName(string name)
    {
#if SHELL_DEBUG_CONTROLLER
        using var debugTraffic = TownOfHost.Development.ShellDebugTraffic.Name(this, name);
#endif
        var client = AmongUsClient.Instance;
        var host = global::PlayerControl.LocalPlayer;
        var dummy = PlayerControl;
        var data = host == null ? null : host.Data;
        if (!CanTransmit || data == null || dummy == null)
            throw new InvalidOperationException("Visual owner is unavailable");
        var outfits = data.Outfits;
        var original = outfits[PlayerOutfitType.Default];
        if (original == null) throw new InvalidOperationException("Default outfit is unavailable");
        // Native PlayerOutfit.Serialize/Deserialize layout verified against the current v19s binary:
        // name, packed color, hat/pet/skin/visor/nameplate, five sequence bytes.
        // Deserialize performs native managed-reference stores; no generated raw string field setters.
        var visual = new NetworkedPlayerInfo.PlayerOutfit();
        var buffer = MessageWriter.Get(SendOption.Reliable);
        try
        {
            buffer.Write(NonEmptyName(name)); buffer.WritePacked(0);
            for (int i = 0; i < 5; i++) buffer.Write("");
            for (int i = 0; i < 5; i++) buffer.Write((byte)0);
            var reader = MessageReader.Get(buffer.ToByteArray(false));
            try { visual.Deserialize(reader); }
            finally { reader.Recycle(); }
        }
        finally { buffer.Recycle(); }
        using var sender = CustomRpcSender.Create("CNO.VisualName", SendOption.Reliable);
        var writer = sender.stream;
        sender.StartMessage();
        try
        {
            outfits[PlayerOutfitType.Default] = visual;
            writer.StartMessage(1); writer.WritePacked(data.NetId); data.Serialize(writer, false); writer.EndMessage();
            sender.StartRpc(dummy.NetId, RpcCalls.Shapeshift).WriteNetObject(host).Write(false).EndRpc();
        }
        finally
        {
            outfits[PlayerOutfitType.Default] = original;
            GC.KeepAlive(original); GC.KeepAlive(visual);
        }
        writer.StartMessage(1); writer.WritePacked(data.NetId); data.Serialize(writer, false); writer.EndMessage();
        sender.EndMessage(); sender.SendMessage();
        GC.KeepAlive(original); GC.KeepAlive(visual);
    }

    // 参加者側ではダミーの Data がその参加者自身のデータを指したままになる (ID の割り当て中に MurderPlayer が読み込んで保存するため)。
    // SetName の命令はそのデータの名前を書き換えるので、空の名前を送ると参加者自身のデータが「不完全」になり、
    // 後から出たダミーの PlayerControl.ClientInitialize が待ち続けて、30秒で「Timeout while waiting for other player data」で切断される
    // (2026-12-20 Android 参加者で欲張りサンタのダミーにより再現、ゲーム本体の判定 IsIncomplete は名前が空なら真)。
    // 変身 (SetAppearance・SetVisualName) も参加者側では同じデータに衣装を書き込むので (PlayerControl.RawSetOutfit が Data.SetOutfit を呼ぶ)、同じ扱いにする。
    // 空の名前は、見えない1文字に置き換えて送る。
    private const string BlankName = "<size=0>.</size>";
    static string NonEmptyName(string name) => string.IsNullOrEmpty(name) ? BlankName : name;

    protected void SetName(string name)
    {
        if (PlayerControl == null || !CanTransmit) return;
        name = NonEmptyName(name);

        if (PlayerControl.cosmetics?.nameText != null)
            PlayerControl.cosmetics.nameText.text = name;

        MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(
            PlayerControl.NetId, (byte)RpcCalls.SetName, SendOption.Reliable);
        writer.Write(PlayerControl.Data.NetId);
        writer.Write(name);
        writer.Write(false);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    protected void SnapToPosition(Vector2 position)
    {
#if SHELL_DEBUG_CONTROLLER
        using var debugTraffic = TownOfHost.Development.ShellDebugTraffic.Begin(this, "move");
#endif
        if (PlayerControl == null || !CanTransmit) return;
        Position = position;

        try { PlayerControl.NetTransform.SnapTo(position); }
        catch { }

        ushort sid = (ushort)(PlayerControl.NetTransform.lastSequenceId + 100U);
        MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(
            PlayerControl.NetTransform.NetId, (byte)RpcCalls.SnapTo, SendOption.Reliable);
        NetHelpers.WriteVector2(position, writer);
        writer.Write(sid);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    protected void CreateNetObject(Vector2 position)
    {
        var client = AmongUsClient.Instance;
        if (retired || bound || client == null || !CurrentSpawn(spawnGeneration, client, client.GameId)) return;
        if (sessionClient != null && (sessionClient != client || sessionGame != client.GameId)) ResetSpawnState();
        sessionClient = client; sessionGame = client.GameId;
        bound = true; spawnClient = client; spawnGame = client.GameId; objectGeneration = spawnGeneration;
        OwnedObjects.Add(this);
        if (ClientDrawn && ClientMode.Active) { StartDrawing(position); return; }
        uint generation = spawnGeneration;
        int game = client.GameId;
        var queue = BatchSpawnAssignments ? VisualSpawnQueue : SpawnQueue;
        queue.Enqueue(() =>
        {
            if (!retired && CurrentSpawn(generation, client, game) && CanCreate) DoCreate(position);
            else { Despawn(); IsSpawning = false; ProcessQueue(); }
        });
        ProcessQueue();
    }

    private static void ProcessQueue()
    {
        if (IsSpawning) return;
        // Mandatory/legacy effects are never held behind Nova's cosmetic pacing interval.
        var queue = SpawnQueue.Count > 0 ? SpawnQueue : !visualCoolingDown ? VisualSpawnQueue : null;
        if (queue == null || queue.Count == 0) return;
        IsSpawning = true;
        var action = queue.Dequeue();
        try
        {
            action();
        }
        catch (Exception e)
        {
            Logger.Error(e.ToString(), "CNO.Spawn");
            IsSpawning = false;
            ProcessQueue();
        }
    }

    public static void ResetSpawnState()
    {
        unchecked { spawnGeneration++; }
        SpawnQueue.Clear();
        VisualSpawnQueue.Clear();
        visualCoolingDown = false;
        IsSpawning = false;
        sessionClient = null;
        // Generation already invalidated: this is strictly local cleanup.
        foreach (var obj in OwnedObjects.ToArray()) obj.Despawn();
        OwnedObjects.Clear();
    }

    private void DoCreate(Vector2 position)
    {
        try { DoCreateCore(position); }
        catch { FailCreation(); throw; }
    }

    private void DoCreateCore(Vector2 position)
    {
#if SHELL_DEBUG_CONTROLLER
        using var debugTraffic = TownOfHost.Development.ShellDebugTraffic.Begin(this, "spawn");
#endif
        var spawnClient = AmongUsClient.Instance;
        int spawnGame = spawnClient.GameId;
        uint generation = spawnGeneration;
        PlayerControl = UnityEngine.Object.Instantiate(
            AmongUsClient.Instance.PlayerPrefab, Vector2.zero, Quaternion.identity);
        PlayerControl.PlayerId = 254;
        PlayerControl.isNew = false;
        PlayerControl.notRealPlayer = true;

        try { PlayerControl.NetTransform.SnapTo(new Vector2(50f, 50f)); }
        catch { }

        AmongUsClient.Instance.NetIdCnt += 1U;

        MessageWriter msg = MessageWriter.Get(SendOption.Reliable);
        try
        {
        msg.StartMessage(5);
        msg.Write(AmongUsClient.Instance.GameId);
        msg.StartMessage(4);
        SpawnGameDataMessage item = AmongUsClient.Instance.CreateSpawnMessage(PlayerControl, -2, SpawnFlags.None);
        item.SerializeValues(msg);
        msg.EndMessage();

        for (uint i = 1; i <= 3; ++i)
        {
            msg.StartMessage(4);
            msg.WritePacked(2U);
            msg.WritePacked(-2);
            msg.Write((byte)SpawnFlags.None);
            msg.WritePacked(1);
            msg.WritePacked(AmongUsClient.Instance.NetIdCnt - i);
            msg.StartMessage(1);
            msg.EndMessage();
            msg.EndMessage();
        }

        msg.EndMessage();
        spawnPublishAttempted = true;
        AmongUsClient.Instance.SendOrDisconnect(msg);
        // 一斉切断の調査用 (原因は SetName の空の名前。SetName の説明を参照)
        Logger.Info($"CNO_SPAWN type={GetType().Name} netId={PlayerControl.NetId} phase={(GameStates.IsMeeting ? "meeting" : GameStates.IsInTask ? "task" : "other")}", "CNO");
        }
        finally { msg.Recycle(); }

        if (retired || !CurrentSpawn(generation, spawnClient, spawnGame)) { Despawn(); return; }
        if (PlayerControl.AllPlayerControls.Contains(PlayerControl))
            PlayerControl.AllPlayerControls.Remove(PlayerControl);

        PlayerControl.cosmetics.colorBlindText.color = Color.clear;

        Position = position;
        ++MaxId;
        Id = MaxId;
        if (MaxId == int.MaxValue) MaxId = -1;

        AllObjects.Add(this);

        var capturedPC = PlayerControl;
        var capturedSelf = this;

        _ = new LateTask(() =>
        {
            if (!CurrentSpawn(generation, spawnClient, spawnGame) || retired || !capturedPC || !capturedSelf.CanCreate) { capturedSelf.Despawn(); return; }
#if SHELL_DEBUG_CONTROLLER
            using var debugTraffic = TownOfHost.Development.ShellDebugTraffic.Begin(capturedSelf, "assignment");
#endif
            var localHost = PlayerControl.LocalPlayer;
            if (localHost == null || localHost.Data == null) { Logger.Warn($"CNO_ASSIGN_SKIPPED type={capturedSelf.GetType().Name} netId={capturedPC.NetId} reason=no_host_data", "CNO"); return; }
            CustomRpcSender sender = null;
            int pending = 0;
            var assigned = new List<string>();
            var skipped = new List<string>();
            try
            {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (retired || !CurrentSpawn(generation, spawnClient, spawnGame) || !capturedSelf.CanCreate) return;
                if (pc == null || pc.Data == null || pc.Data.Disconnected || pc.AmOwner)
                {
                    if (pc != null && !pc.AmOwner) skipped.Add($"{pc.PlayerId}:{(pc.Data == null ? "nodata" : "dc")}");
                    continue;
                }
                assigned.Add($"{pc.PlayerId}/{pc.OwnerId}");

                sender ??= CustomRpcSender.Create("CNO.AssignId", SendOption.Reliable);
                MessageWriter writer = sender.stream;
                sender.StartMessage(pc.OwnerId);

                writer.StartMessage(1);
                writer.WritePacked(capturedPC.NetId);
                writer.Write(pc.PlayerId);
                writer.EndMessage();

                sender.StartRpc(capturedPC.NetId, RpcCalls.MurderPlayer)
                    .WriteNetObject(capturedPC)
                    .Write((int)MurderResultFlags.FailedError)
                    .EndRpc();

                if (!capturedSelf.DelayPlayerIdReset)
                {
                    writer.StartMessage(1);
                    writer.WritePacked(capturedPC.NetId);
                    writer.Write((byte)254);
                    writer.EndMessage();
                }

                sender.EndMessage();
                // Complete GameDataTo envelopes retain each recipient and the original RPC ordering.
                // 2026-11-25: ノヴァだけ最大8人分を1パケットにまとめて送っていたが、15人部屋でホストが
                // サーバーに「Hacking」で切断された直前の処理がこれだったため、他の役と同じ1人ずつの送信に戻す。
                if (++pending >= 1)
                {
                    sender.SendMessage(); sender.Dispose(); sender = null; pending = 0;
                }
            }

            if (pending > 0) sender.SendMessage();
            Logger.Info($"CNO_ASSIGN type={capturedSelf.GetType().Name} netId={capturedPC.NetId} sent={string.Join(",", assigned)} skipped={string.Join(",", skipped)}", "CNO");
            }
            finally { sender?.Dispose(); }

            capturedPC.CachedPlayerData = localHost.Data;
            capturedSelf.spawnAssignmentsComplete = true;
        }, 0.1f, "CNO.AssignId", true);

        if (DelayPlayerIdReset)
        {
            _ = new LateTask(() =>
            {
                if (!CurrentSpawn(generation, spawnClient, spawnGame) || retired || !capturedPC || !AllObjects.Contains(capturedSelf) || !capturedSelf.CanCreate) return;
                foreach (var pc in PlayerCatch.AllPlayerControls)
                {
                    if (retired || !CurrentSpawn(generation, spawnClient, spawnGame) || !capturedSelf.CanCreate) return;
                    if (pc == null || pc.AmOwner || pc.Data == null || pc.Data.Disconnected) continue;
                    var sender = CustomRpcSender.Create("CNO.Text.ResetId", SendOption.Reliable);
                    sender.StartMessage(pc.OwnerId);
                    sender.stream.StartMessage(1);
                    sender.stream.WritePacked(capturedPC.NetId);
                    sender.stream.Write((byte)254);
                    sender.stream.EndMessage();
                    sender.EndMessage(); sender.SendMessage();
                }
            }, 1.1f, "CNO.Text.ResetId", true);
        }

        _ = new LateTask(() =>
        {
            // A retired session must never release another session's in-flight spawn.
            if (!CurrentSpawn(generation, spawnClient, spawnGame)) { capturedSelf.Despawn(); return; }
            try
            {
                if (retired || !capturedPC || !capturedSelf.CanCreate) capturedSelf.Despawn();
                else if (capturedSelf.BatchSpawnAssignments && !capturedSelf.spawnAssignmentsComplete)
                { capturedSelf.FailCreation(); }
                else capturedSelf.OnCreated();
            }
            catch (Exception e)
            {
                Logger.Error(e.ToString(), "CNO.OnCreated");
                capturedSelf.FailCreation();
            }

            RemoveDummyGameData(capturedPC);

            if (CurrentSpawn(generation, spawnClient, spawnGame))
            {
                float pause = Math.Max(0f, capturedSelf.SpawnInterval - 0.4f);
                if (capturedSelf.BatchSpawnAssignments && pause > 0f)
                {
                    visualCoolingDown = true;
                    _ = new LateTask(() =>
                    {
                        if (!CurrentSpawn(generation, spawnClient, spawnGame)) return;
                        visualCoolingDown = false;
                        ProcessQueue();
                    }, pause, "CNO.SpawnNext", true);
                }
                IsSpawning = false;
                ProcessQueue();
            }
        }, 0.4f, "CNO.OnCreated", true);
    }

    protected virtual void OnCreated() { }
    protected virtual void OnCreateFailed() { }

    public virtual void OnMeeting()
    {
        Despawn();
    }

    public static void FixedUpdate()
    {
        var client = AmongUsClient.Instance;
        if (client == null || !CurrentSpawn(spawnGeneration, client, client.GameId)
            || (sessionClient != null && (sessionClient != client || sessionGame != client.GameId)))
        { Reset(); return; }
        foreach (var cno in AllObjects.ToArray())
            if (cno != null && !cno.retired) cno.OnFixedUpdate();
    }

    public static CustomNetObject Get(int id)
        => AllObjects.FirstOrDefault(x => x.Id == id);

    public static CustomNetObject GetKillableTarget(PlayerControl killer, float range = 1.5f)
    {
        if (killer == null) return null;
        var pos = killer.GetTruePosition();
        return AllObjects
            .Where(o => o is IKillableDummy)
            .OrderBy(o => Vector2.Distance(pos, o.Position))
            .FirstOrDefault(o => Vector2.Distance(pos, o.Position) <= range);
    }

    public static void Reset()
    {
        try
        {
            ResetSpawnState();
            foreach (var obj in AllObjects.ToArray())
                obj?.Despawn();
            AllObjects.Clear();
        }
        catch (Exception e) { Logger.Error(e.ToString(), "CNO.Reset"); }
    }
}

public interface IKillableDummy
{
    void OnKilled(PlayerControl killer);
}

