using System;
using System.Collections.Generic;
using System.Linq;
using Hazel;
using UnityEngine;
using TownOfHost.Attributes;
using TownOfHost.Roles.AddOns.Crewmate;
using TownOfHost.Roles.AddOns.Common;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Crewmate;
using TownOfHost.Roles.Impostor;
using TownOfHost.Roles.Neutral;

namespace TownOfHost.Modules;

// クライアントモードの「スマホ」(2026-12-29 ユーザー指示)。会議中に、個人トークとグループトークができる。
// ・だれと話せるかは、前からある秘匿チャットの設定 (インポスターなど) と「個人メッセージを有効にする」で決まる
// ・ホストが全部を決めて、1人ずつに「見えるグループ」と届いた文だけを送る。関係ない人の画面には何も送らない
// ・ホストモードではスマホは出さない。個人秘匿モードの一覧に並べるグループだけを知らせる (PhoneChat.HostMode.cs)
internal static partial class PhoneChat
{
    private enum Op : byte { State, Send, Message, Groups }

    private const float CheckInterval = 0.5f;
    private const int StatesAtOnce = 4;

    // ---- 自分の画面の分 ----
    internal static readonly PhoneLog Log = new();
    internal static PhoneState State { get; private set; }
    /// <summary>この会議でスマホが使えるか。使える間は、チャット画面の個人秘匿モードのボタンは出さない</summary>
    internal static bool Shown => State is { Any: true } && GameStates.IsMeeting;
    /// <summary>画面を描き直す目印</summary>
    internal static int Revision { get; private set; }

    // ---- ホストの分 ----
    private static readonly Dictionary<byte, string> sent = new();
    private static readonly Dictionary<byte, float> lastSaid = new();
    private static float nextCheck;

    [GameModuleInitializer]
    public static void Init()
    {
        Log.Clear();
        EndMeeting();
    }

    internal static void EndMeeting()
    {
        State = null;
        side = Array.Empty<PhoneThread>();
        sent.Clear();
        lastSaid.Clear();
        nextCheck = 0f;
        Revision++;
        PhoneChatView.Close();
    }

    internal static bool CanTalk(MeetingHud meeting)
        => meeting != null && meeting.state is MeetingHud.MeetingStates.Discussion or MeetingHud.MeetingStates.NotVoted or MeetingHud.MeetingStates.Voted;

    /// <summary>ホストが、秘匿の文をスマホに回す時か</summary>
    internal static bool Serving => ClientMode.Active && GameStates.IsMeeting && !GameStates.ExiledAnimate;

    internal static bool Accepts(byte callId) => callId == (byte)CustomRPC.PhoneChat && ClientMode.RoomActive;

    // ---- だれがどのグループか ----

    private sealed record Circle(PhoneThread Thread, List<byte> Speakers, bool Blocked);

    private static bool Present(PlayerControl pc) => pc != null && pc.Data != null && !pc.Data.Disconnected;

    // 前からある秘匿チャット (/sc /lc /tc /cc /fc /rj) と同じ条件
    private static List<Circle> Circles()
    {
        var circles = new List<Circle>();
        var alive = PlayerCatch.AllPlayerControls.Where(pc => Present(pc) && pc.IsAlive() && !Monika.IsTrashed(pc)).ToList();

        Add(Options.ImpostorHideChat, CustomRoles.Impostor, pc => (pc.GetCustomRole().IsImpostor() || pc.Is(CustomRoles.Egoist))
            && !OneWolf.playerIdList.Contains(pc.PlayerId) && (pc.GetRoleClass() as Amnesiac)?.Realized != false);
        Add(Options.JackalHideChat, CustomRoles.Jackal, pc => pc.GetCustomRole() is CustomRoles.Jackal or CustomRoles.Jackaldoll or CustomRoles.JackalMafia
            or CustomRoles.JackalAlien or CustomRoles.JackalWolf or CustomRoles.JackalHadouHo or CustomRoles.Tama);
        Add(Options.OnmyojiHideChat, CustomRoles.Onmyoji, pc => pc.Is(CustomRoles.Onmyoji) || pc.Is(CustomRoles.Shikigami));
        Add(Options.PavlovHideChat, CustomRoles.PavlovDog, pc => pc.GetCustomRole() is CustomRoles.PavlovDog or CustomRoles.PavlovOwner);
        Add(Options.StandHideChat, CustomRoles.StandMaster, pc => pc.GetCustomRole() is CustomRoles.Stand or CustomRoles.StandMaster);
        Add(Options.RaccoonHideChat, CustomRoles.RaccoonParent, pc => pc.GetCustomRole() is CustomRoles.RaccoonParent or CustomRoles.RaccoonChild);
        Add(Options.ConnectingHideChat, CustomRoles.Connecting, pc => pc.Is(CustomRoles.Connecting) && !pc.Is(CustomRoles.WolfBoy));
        Add(Romeo.OptionCanUseChat, CustomRoles.Romeo, RomeoJuliet.IsPair);

        if (Options.LoversHideChat.GetBool())
        {
            foreach (var pair in alive.Where(pc => pc.IsLovers()).GroupBy(pc => pc.GetLoverRole()))
                if (pair.Key is not (CustomRoles.NotAssigned or CustomRoles.OneLove) && pair.Key.IsLovers())
                    Make(pair.Key, 0, pair.Select(pc => pc.PlayerId));
            if (Options.CupidHideChat.GetBool())
            {
                var cupids = alive.Where(pc => pc.Is(CustomRoles.Cupid)).Select(pc => pc.PlayerId).ToArray();
                var pair = circles.FirstOrDefault(circle => circle.Thread.Role == (int)CustomRoles.CupidLovers);
                if (pair != null) pair.Speakers.AddRange(cupids.Except(pair.Speakers));
                else if (cupids.Length > 0) Make(CustomRoles.CupidLovers, 0, cupids);
            }
        }
        if (Options.TwinsHideChat.GetBool())
        {
            foreach (var pc in alive)
            {
                if (Twins.TwinsList.TryGetValue(pc.PlayerId, out var other)) Join(CustomRoles.Twins, Math.Min(pc.PlayerId, other), pc.PlayerId);
                if (Triplets.TryGetMembers(pc.PlayerId, out var members)) Join(CustomRoles.Triplets, members.Min(), pc.PlayerId);
            }
        }
        if (Options.FreeterHideChat.GetBool())
            foreach (var pc in PlayerCatch.AllPlayerControls)
                if (Present(pc) && pc.Is(CustomRoles.Freeter) && pc.GetRoleClass() is Freeter freeter && freeter.GetBetTargetId != byte.MaxValue)
                    foreach (var member in alive)
                        if (member == pc || member.PlayerId == freeter.GetBetTargetId) Join(CustomRoles.Freeter, pc.PlayerId, member.PlayerId);
        return circles;

        void Add(OptionItem option, CustomRoles role, Func<PlayerControl, bool> member)
        {
            if (option?.GetBool() != true) return;
            var members = alive.Where(member).Select(pc => pc.PlayerId).ToArray();
            if (members.Length > 0) Make(role, 0, members);
        }
        // アサシンの会議の間は、インポスターだけが話せる (今までと同じ)
        Circle Make(CustomRoles role, byte key, IEnumerable<byte> members)
        {
            var circle = new Circle(new((int)role, key), members.ToList(), Assassin.NowUse && role != CustomRoles.Impostor);
            circles.Add(circle);
            return circle;
        }
        void Join(CustomRoles role, byte key, byte member)
        {
            var circle = circles.FirstOrDefault(circle => circle.Thread == new PhoneThread((int)role, key)) ?? Make(role, key, Array.Empty<byte>());
            if (!circle.Speakers.Contains(member)) circle.Speakers.Add(member);
        }
    }

    // 死んだ人は全部のグループを読める (今までと同じ)。まだ復活するかもしれない人には見せない
    private static bool Watches(PlayerControl viewer) => !viewer.IsAlive() && !Respawner.HideGhostRoles(viewer);

    // グループの人の一覧に名前を出してよいか。お互いを知らない役 (エゴイスト・キューピッドなど) は出さない
    private static bool Knows(PlayerControl viewer, byte id, Circle circle)
    {
        if (viewer.PlayerId == id || !viewer.IsAlive()) return true;
        var member = PlayerCatch.GetPlayerById(id);
        return !Hidden(viewer) && !Hidden(member) && circle.Thread.Role != (int)CustomRoles.Freeter;

        static bool Hidden(PlayerControl pc) => pc == null || pc.GetCustomRole() is CustomRoles.Egoist or CustomRoles.Cupid
            || pc.GetCustomRole().GetRoleInfo()?.IsCantSeeTeammates == true;
    }

    private static PhoneState StateFor(PlayerControl viewer, List<Circle> circles)
    {
        bool trashed = Monika.IsTrashed(viewer), watches = Watches(viewer);
        var groups = trashed ? Array.Empty<PhoneGroup>() : circles.Where(circle => watches || circle.Speakers.Contains(viewer.PlayerId))
            .Select(circle => new PhoneGroup(circle.Thread, !circle.Blocked && circle.Speakers.Contains(viewer.PlayerId),
                circle.Speakers.Where(id => Knows(viewer, id, circle)).ToArray())).ToArray();
        return new(UtilsGameLog.day, !trashed && Options.OptionGameChatHideChat.GetBool(), groups);
    }

    /// <summary>会議中、毎フレーム。中身が変わった人にだけ送り直す</summary>
    internal static void HostTick()
    {
        if (!Serving || Time.time < nextCheck) return;
        nextCheck = Time.time + CheckInterval;
        var circles = Circles();
        int left = StatesAtOnce;
        foreach (var viewer in PlayerCatch.AllPlayerControls)
        {
            if (!Present(viewer)) continue;
            var state = StateFor(viewer, circles);
            var signature = state.Signature;
            if (sent.TryGetValue(viewer.PlayerId, out var before) ? before == signature : !state.Any) continue;
            if (viewer == PlayerControl.LocalPlayer) Take(state);
            else
            {
                if (left-- <= 0) { nextCheck = Time.time + 0.1f; return; } // 一度に送りすぎない
                Send(viewer, writer => Write(writer, state));
            }
            sent[viewer.PlayerId] = signature;
        }
    }

    // ---- 送る・届ける ----

    /// <summary>自分が打った文</summary>
    internal static void Say(PhoneThread thread, string text)
    {
        text = PhoneChatRules.Clean(text);
        if (text == "" || PlayerControl.LocalPlayer == null || AmongUsClient.Instance == null) return;
        if (AmongUsClient.Instance.AmHost) { Relay(PlayerControl.LocalPlayer, thread, text); return; }
        var writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.PhoneChat, SendOption.Reliable, AmongUsClient.Instance.HostId);
        writer.Write((byte)Op.Send);
        Write(writer, thread);
        writer.Write(text);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    /// <summary>いつものチャットで打った「/sc 本文」なども、クライアントモードではスマホに回す (ホストだけ)</summary>
    internal static bool TakeCommand(PlayerControl from, string text)
    {
        if (!Serving || from == null || !PhoneChatRules.TryCommand(text, out var kind, out var body)) return false;
        var circle = Circles().FirstOrDefault(circle => circle.Speakers.Contains(from.PlayerId) && KindOf((CustomRoles)circle.Thread.Role) == kind);
        if (circle != null) Relay(from, circle.Thread, PhoneChatRules.Clean(body));
        return true;
    }

    /// <summary>ロミオとジュリエットの /rj</summary>
    internal static void SayPair(PlayerControl from, string text) => Relay(from, new((int)CustomRoles.Romeo, 0), PhoneChatRules.Clean(text));

    // ホスト: 送ってよい人かを確かめて、読んでよい人だけに届ける
    internal static void Relay(PlayerControl from, PhoneThread thread, string text)
    {
        if (!Serving || !CanTalk(MeetingHud.Instance) || !Present(from) || !from.IsAlive() || Monika.IsTrashed(from) || Roles.Impostor.MochiMaker.BlocksChat(from.PlayerId) || text == "") return;
        if (lastSaid.TryGetValue(from.PlayerId, out var last) && Time.time - last < PhoneChatRules.SendInterval * 0.5f) return;
        if (thread.IsPrivate)
        {
            var to = PlayerCatch.GetPlayerById(thread.Key);
            if (!Options.OptionGameChatHideChat.GetBool() || !Present(to) || to == from || !to.IsAlive()) return;
            lastSaid[from.PlayerId] = Time.time;
            Deliver(to, PhoneThread.With(from.PlayerId), from.PlayerId, text);
            Deliver(from, thread, from.PlayerId, text);
            PracticeDummy.Answer(from, to, text);
            return;
        }
        var circle = Circles().FirstOrDefault(circle => circle.Thread == thread);
        if (circle == null || circle.Blocked || !circle.Speakers.Contains(from.PlayerId)) return;
        lastSaid[from.PlayerId] = Time.time;
        foreach (var to in PlayerCatch.AllPlayerControls)
            if (Present(to) && (circle.Speakers.Contains(to.PlayerId) || Watches(to) && !Monika.IsTrashed(to)))
                Deliver(to, thread, from.PlayerId, text);
    }

    private static void Deliver(PlayerControl to, PhoneThread thread, byte sender, string text)
    {
        if (to == PlayerControl.LocalPlayer) { Hear(thread, sender, text); return; }
        Send(to, writer => { writer.Write((byte)Op.Message); Write(writer, thread); writer.Write(sender); writer.Write(text); });
    }

    private static void Send(PlayerControl to, Action<MessageWriter> body)
    {
        int client = to.GetClientId();
        if (client == -1) return;
        var writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.PhoneChat, SendOption.Reliable, client);
        body(writer);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    // ---- 受け取る ----

    internal static void Receive(PlayerControl from, MessageReader reader, bool fromHost)
    {
        var op = (Op)reader.ReadByte();
        if (op == Op.Send)
        {
            if (!AmongUsClient.Instance.AmHost) return;
            var thread = ReadThread(reader);
            Relay(from, thread, PhoneChatRules.Clean(reader.ReadString()));
            return;
        }
        if (!fromHost || AmongUsClient.Instance.AmHost) return;
        if (op == Op.State)
        {
            int day = reader.ReadInt32();
            bool canPrivate = reader.ReadBoolean();
            var groups = new PhoneGroup[reader.ReadByte()];
            for (int i = 0; i < groups.Length; i++)
            {
                var thread = ReadThread(reader);
                bool canWrite = reader.ReadBoolean();
                var members = new byte[reader.ReadByte()];
                for (int j = 0; j < members.Length; j++) members[j] = reader.ReadByte();
                groups[i] = new(thread, canWrite, members);
            }
            Take(new(day, canPrivate, groups));
        }
        else if (op == Op.Groups)
        {
            var groups = new PhoneThread[reader.ReadByte()];
            for (int i = 0; i < groups.Length; i++) groups[i] = ReadThread(reader);
            side = groups;
        }
        else if (op == Op.Message)
        {
            var thread = ReadThread(reader);
            byte sender = reader.ReadByte();
            Hear(thread, sender, PhoneChatRules.Clean(reader.ReadString()));
        }
    }

    private static void Take(PhoneState state) { State = state; Revision++; }

    private static void Hear(PhoneThread thread, byte sender, string text)
    {
        bool mine = PlayerControl.LocalPlayer != null && sender == PlayerControl.LocalPlayer.PlayerId, seen = mine || PhoneChatView.IsReading(thread);
        Log.Add(thread, new(State?.Day ?? UtilsGameLog.day, sender, text), seen);
        Revision++;
        PhoneChatView.Arrive(thread, sender, text, seen);
    }

    private static void Write(MessageWriter writer, PhoneState state)
    {
        writer.Write((byte)Op.State);
        writer.Write(state.Day);
        writer.Write(state.CanPrivate);
        writer.Write((byte)state.Groups.Length);
        foreach (var group in state.Groups)
        {
            Write(writer, group.Thread);
            writer.Write(group.CanWrite);
            writer.Write((byte)group.Members.Length);
            foreach (var member in group.Members) writer.Write(member);
        }
    }

    private static void Write(MessageWriter writer, PhoneThread thread) { writer.Write(thread.Role); writer.Write(thread.Key); }
    private static PhoneThread ReadThread(MessageReader reader) { int role = reader.ReadInt32(); return new(role, reader.ReadByte()); }
}
