using System;
using System.Collections.Generic;
using Hazel;
using UnityEngine;

namespace TownOfHost.Modules;

// 役の絵を、ホストから各自の画面へ送る (クライアントモードだけ)。CustomNetObject から使う。
// 中身の形を変えたら ClientMode.Protocol を上げる。
internal static class ClientDraw
{
    internal const byte Everyone = byte.MaxValue;
    private const int MaxCommands = 30; // 1回の通信に入れる数 (1つ最大20バイトほど)
    private const int NumberShift = 1000;

    private static readonly Dictionary<int, ClientDrawQueue> waiting = new();
    private static readonly Dictionary<ushort, RoleVisual> shown = new();
    private static ushort lastId;

    internal static ushort NewId()
    {
        unchecked { lastId++; }
        return lastId == 0 ? ++lastId : lastId;
    }

    // ===== ホスト =====
    /// <param name="viewer">見せる人。Everyone なら全員</param>
    internal static void Show(ushort id, byte viewer, ClientLook look, Vector2 position)
    {
        if (SeenHere(viewer)) ApplyShow(id, look, position);
        QueueFor(viewer)?.Show(id, look, position.x, position.y);
    }

    internal static void Move(ushort id, byte viewer, Vector2 position)
    {
        if (SeenHere(viewer)) ApplyMove(id, position);
        QueueFor(viewer)?.Move(id, position.x, position.y);
    }

    internal static void Remove(ushort id, byte viewer)
    {
        if (SeenHere(viewer)) ApplyRemove(id);
        QueueFor(viewer)?.Remove(id);
    }

    private static bool SeenHere(byte viewer)
        => viewer == Everyone || PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.PlayerId == viewer;

    // 見せる相手が1人の絵は、その人にだけ送る (ほかの人の端末には届かない)
    private static ClientDrawQueue QueueFor(byte viewer)
    {
        int client = -1;
        if (viewer != Everyone)
        {
            if (SeenHere(viewer)) return null;
            var player = PlayerCatch.GetPlayerById(viewer);
            client = player == null ? -1 : player.GetClientId();
            if (client < 0) return null;
        }
        if (!waiting.TryGetValue(client, out var queue)) waiting[client] = queue = new();
        return queue;
    }

    /// <summary>毎フレーム。たまった変更をまとめて送る</summary>
    internal static void Flush()
    {
        if (waiting.Count == 0) return;
        var client = AmongUsClient.Instance;
        bool canSend = client != null && client.AmHost && client.AmConnected && GameStates.InGame
            && PlayerControl.LocalPlayer != null && PlayerCatch.AnyModClient();
        foreach (var (target, queue) in waiting)
        {
            while (canSend && queue.Count > 0)
            {
                var writer = client.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.ClientModeDraw, SendOption.Reliable, target);
                var commands = queue.Take(MaxCommands);
                writer.Write((byte)commands.Length);
                foreach (var command in commands) Write(writer, command);
                client.FinishRpcImmediately(writer);
            }
            queue.Clear();
        }
        waiting.Clear();
    }

    private static void Write(MessageWriter writer, ClientDrawQueue.Command command)
    {
        writer.Write((byte)command.Op);
        writer.Write(command.Id);
        if (command.Op == ClientDrawQueue.Op.Remove) return;
        NetHelpers.WriteVector2(new Vector2(command.X, command.Y), writer);
        if (command.Op == ClientDrawQueue.Op.Move) return;
        var look = command.Look;
        writer.Write((byte)look.Art);
        writer.Write(look.Size);
        writer.Write((ushort)(Mathf.Repeat(look.Angle, 360f) * 100f));
        writer.Write(look.Color);
        writer.Write((ushort)Mathf.Clamp(look.Number + NumberShift, 0, ushort.MaxValue));
        writer.Write(look.Flag);
        writer.Write(look.Follow);
    }

    // ===== 参加者 =====
    internal static void Receive(MessageReader reader, bool fromHost)
    {
        if (!fromHost || AmongUsClient.Instance.AmHost) return;
        int count = reader.ReadByte();
        for (int i = 0; i < count; i++)
        {
            var op = (ClientDrawQueue.Op)reader.ReadByte();
            ushort id = reader.ReadUInt16();
            if (op == ClientDrawQueue.Op.Remove) { ApplyRemove(id); continue; }
            var position = NetHelpers.ReadVector2(reader);
            if (op == ClientDrawQueue.Op.Move) { ApplyMove(id, position); continue; }
            var art = (ClientArt)reader.ReadByte();
            float size = reader.ReadSingle(), angle = reader.ReadUInt16() / 100f;
            uint color = reader.ReadUInt32();
            int number = reader.ReadUInt16() - NumberShift;
            bool flag = reader.ReadBoolean();
            ApplyShow(id, new ClientLook(art, size, angle, color, number, flag, reader.ReadByte()), position);
        }
    }

    // ===== 各自の画面 =====
    /// <summary>この人に、波動砲の絵が付いているか</summary>
    internal static bool Covers(byte playerId)
    {
        foreach (var visual in shown.Values)
            if (!visual.Gone && visual.Covers(playerId)) return true;
        return false;
    }
    private static void ApplyShow(ushort id, ClientLook look, Vector2 position)
    {
        if (shown.TryGetValue(id, out var visual) && !visual.Gone && visual.Art == look.Art) { visual.Set(look, position); return; }
        ApplyRemove(id);
        // 絵を作れなくても、役の処理や同じ通信のほかの絵を止めない
        try { visual = new RoleVisual(look, position); }
        catch (Exception e) { Logger.Exception(e, "ClientDraw"); return; }
        shown[id] = visual;
        ClientVisuals.Add(visual);
    }

    private static void ApplyMove(ushort id, Vector2 position)
    {
        if (shown.TryGetValue(id, out var visual) && !visual.Gone) visual.MoveTo(position);
    }

    private static void ApplyRemove(ushort id)
    {
        if (shown.Remove(id, out var visual)) visual.Finish();
    }
}
