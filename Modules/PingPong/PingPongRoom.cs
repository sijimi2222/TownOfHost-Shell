using System;
using System.Collections.Generic;
using Hazel;
using UnityEngine;

namespace TownOfHost.Modules.PingPong;

// 卓球台の通信。審判はホスト1人で、参加者は「座る・立つ・打った・返せなかった」をホストだけに送る。
// 球は打った時の1回だけ送り、途中の動きは全員の画面で同じ式から計算する。
// ホストが台の様子を知らせてこない部屋 (MOD の無いホストや古い版) には何も送らず、CPU との練習だけになる。
internal static class PingPongRoom
{
    private enum Message : byte { State, Ball, Sit, Leave, Shoot, Miss, Ask }

    private const float TellEvery = 0.15f, LookEvery = 1f, AskEvery = 4f, WatchDistance = 5f;
    private const int MaxWatchers = 6;

    internal static Replica Table { get; private set; } = new();
    /// <summary>ホストが台の様子を知らせてきた部屋か</summary>
    internal static bool Known { get; private set; }

    private static readonly HashSet<int> told = new();
    private static Referee referee;
    private static bool dirty;
    private static float toldAt, lookedAt, askedAt;
    private static int asked;

    internal static double Now => Time.realtimeSinceStartup;
    internal static byte Me => PlayerControl.LocalPlayer == null ? PingPongRules.Nobody : PlayerControl.LocalPlayer.PlayerId;
    internal static int MySide => Table.State.SideOf(Me);

    internal static void Reset()
    {
        Table = new Replica();
        Known = dirty = false;
        referee = null;
        told.Clear();
        toldAt = lookedAt = 0f;
        askedAt = Time.time;
        asked = 0;
    }

    // ---- 遊ぶ人から ----

    internal static void Sit(int wish)
    {
        if (!Known) return;
        if (AmongUsClient.Instance.AmHost) referee?.Sit(Me, wish, Now);
        else Send(AmongUsClient.Instance.HostId, Message.Sit, writer => writer.Write((byte)wish));
    }

    internal static void Leave()
    {
        if (!Known || AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null) return;
        if (AmongUsClient.Instance.AmHost) referee?.Leave(Me);
        else Send(AmongUsClient.Instance.HostId, Message.Leave, null);
    }

    internal static void Shoot(Shot shot)
    {
        if (AmongUsClient.Instance.AmHost) { referee?.Shoot(Me, shot, Now); return; }
        Table.Hear(shot, Now); // 自分の画面では、返事を待たずに飛ばす
        Send(AmongUsClient.Instance.HostId, Message.Shoot, writer => Write(writer, shot));
    }

    internal static void Miss(int number)
    {
        if (AmongUsClient.Instance.AmHost) referee?.Miss(Me, number, Now);
        else Send(AmongUsClient.Instance.HostId, Message.Miss, writer => writer.Write((ushort)number));
    }

    // ---- ホスト ----

    internal static void Tick()
    {
        if (!AmongUsClient.Instance.AmHost) { referee = null; Ask(); return; }
        if (referee == null)
        {
            referee = new Referee();
            referee.Changed += state => { Table.Hear(state, Now); dirty = true; };
            referee.Shown += Show;
            Table = new Replica();
            Known = dirty = true;
            told.Clear();
        }
        for (int side = 0; side < 2; side++)
        {
            byte seat = referee.State.Seat(side);
            if (seat != PingPongRules.Nobody && Find(seat) == null) referee.Leave(seat);
        }
        referee.Tick(Now);
        if (dirty && Time.time - toldAt >= TellEvery)
        {
            dirty = false;
            toldAt = Time.time;
            told.Clear();
            lookedAt = 0f;
        }
        if (Time.time - lookedAt < LookEvery && lookedAt > 0f) return;
        lookedAt = Time.time;
        // まだ今の様子を知らない、同じ版の MOD の人だけに知らせる
        foreach (var client in AmongUsClient.Instance.allClients.ToArray())
        {
            if (client == null || client.Character == null || client.Id == AmongUsClient.Instance.ClientId) continue;
            if (!SameMod(client.Character.PlayerId) || !told.Add(client.Id)) continue;
            Send(client.Id, Message.State, writer => Write(writer, referee.State));
        }
    }

    // 試合から戻る順番によっては、ホストの知らせがこちらのロビーより先に来て消える。その時だけ聞き直す
    private static void Ask()
    {
        if (Known || asked >= 5 || Time.time - askedAt < AskEvery) return;
        askedAt = Time.time;
        var host = AmongUsClient.Instance.GetHost();
        if (host == null || host.Character == null || !SameMod(host.Character.PlayerId)) return;
        asked++;
        Send(AmongUsClient.Instance.HostId, Message.Ask, null);
    }

    private static void Show(Shot shot)
    {
        Table.Hear(shot, Now);
        int watchers = 0;
        foreach (var client in AmongUsClient.Instance.allClients.ToArray())
        {
            if (client == null || client.Character == null || client.Id == AmongUsClient.Instance.ClientId || !SameMod(client.Character.PlayerId)) continue;
            // 遊んでいる2人には必ず、見ているだけの人には台の近くにいる時だけ送る
            if (referee.State.SideOf(client.Character.PlayerId) < 0
                && (watchers >= MaxWatchers || !PingPongTable.Near(client.Character.GetTruePosition(), WatchDistance) || watchers++ < 0)) continue;
            Send(client.Id, Message.Ball, writer => { writer.Write((byte)shot.Side); Write(writer, shot); });
        }
    }

    internal static PlayerControl Find(byte id)
    {
        foreach (var player in PlayerControl.AllPlayerControls)
            if (player != null && player.PlayerId == id && player.Data != null && !player.Data.Disconnected) return player;
        return null;
    }

    private static bool SameMod(byte id) => Main.playerVersion.TryGetValue(id, out var version)
        && version.forkId == Main.ForkId && version.version == Main.version;

    // ---- 通信 ----

    internal static void Receive(PlayerControl from, MessageReader reader, bool fromHost)
    {
        if (from == null || LobbyBehaviour.Instance == null) return;
        var message = (Message)reader.ReadByte();
        if (AmongUsClient.Instance.AmHost)
        {
            if (referee == null || !SameMod(from.PlayerId)) return;
            switch (message)
            {
                case Message.Sit: referee.Sit(from.PlayerId, reader.ReadByte(), Now); break;
                case Message.Leave: referee.Leave(from.PlayerId); break;
                case Message.Shoot:
                    if (!referee.Shoot(from.PlayerId, ReadShot(reader, referee.State.SideOf(from.PlayerId)), Now)) dirty = true; // ずれている人に今の様子を教え直す
                    break;
                case Message.Ask: told.Remove(from.GetClientId()); break;
                case Message.Miss: referee.Miss(from.PlayerId, reader.ReadUInt16(), Now); break;
            }
            return;
        }
        if (!fromHost) return;
        switch (message)
        {
            case Message.State:
                Table.Hear(new TableState(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), (Phase)reader.ReadByte(), reader.ReadUInt16(), reader.ReadUInt16()), Now);
                Known = true;
                break;
            case Message.Ball:
                var shot = ReadShot(reader, reader.ReadByte());
                if (PingPongRules.Valid(shot)) Table.Hear(shot, Now);
                break;
        }
    }

    private static void Send(int client, Message message, Action<MessageWriter> body)
    {
        var writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.PingPong, SendOption.Reliable, client);
        writer.Write((byte)message);
        body?.Invoke(writer);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    private static void Write(MessageWriter writer, TableState state)
    {
        writer.Write(state.Seat0); writer.Write(state.Seat1);
        writer.Write(state.Score0); writer.Write(state.Score1);
        writer.Write(state.Server); writer.Write((byte)state.Phase);
        writer.Write(state.Number); writer.Write(state.Rally);
    }

    private static void Write(MessageWriter writer, Shot shot)
    {
        writer.Write((ushort)shot.Number);
        writer.Write(shot.From); writer.Write(shot.To); writer.Write(shot.Time);
    }

    private static Shot ReadShot(MessageReader reader, int side)
    {
        int number = reader.ReadUInt16();
        return new Shot(side, number, reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }
}
