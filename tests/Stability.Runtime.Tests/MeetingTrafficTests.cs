using Hazel;
using TownOfHost;
using TownOfHost.Modules;

namespace TownOfHost.Modules
{
    public static class MeetingVoteManager
    {
        public readonly record struct VoteResult(NetworkedPlayerInfo Exiled, bool IsTie, byte OverrideExiled, ushort OverruleNonce);
    }
    public enum CustomRPC : byte { SyncModSystem = 252 }
    public static class RPC { public enum ModSystem { SyncVoteResult = 42 } }
    public static class MeetingTestClients
    {
        public static bool IsModClient(this PlayerControl player) => player.gameObject.name == "Shell";
        public static TestClient GetClient(this PlayerControl player) => player.OwnerId == -2 ? null : new(player.OwnerId);
        public record TestClient(int Id);
    }
}

public class MeetingHud
{
    public uint NetId = 123;
    public int Calls;
    public VoterState[] Local;
    public readonly record struct VoterState(byte VoterId, byte VotedForId)
    {
        public void Serialize(MessageWriter w) { w.Write(VoterId); w.Write(VotedForId); }
    }

    public void VotingComplete(VoterState[] states, NetworkedPlayerInfo exiled, bool tie, bool overruled, ushort nonce)
    {
        if (exiled != null || !tie || overruled || nonce != 0) throw new Exception("host blackout handling changed");
        Calls++;
        Local = states;
    }
}

partial class Program
{
    static void MeetingTrafficTests()
    {
        Test("15 players: one reliable result, no custom vote RPC to vanilla peers", () =>
        {
            PlayerCatch.AllPlayerControls.Add(PlayerControl.LocalPlayer);
            for (int i = 2; i <= 15; i++) PlayerCatch.AllPlayerControls.Add(new() { OwnerId = i });
            var hud = new MeetingHud();
            var votes = new[] { new MeetingHud.VoterState(4, 2), new MeetingHud.VoterState(4, 2), new MeetingHud.VoterState(7, 253) };
            var result = new MeetingVoteManager.VoteResult(new() { PlayerId = 2 }, false, 2, 513);
            MeetingResultSender.SendModSummary(result, "private");
            MeetingResultSender.Complete(hud, votes, result);
            Check(hud.Calls == 1 && hud.Local == votes);
            Check(MessageWriter.Created.Single().Option == SendOption.Reliable);
            Check(AmongUsClient.Packets.Single().SequenceEqual(new[] {
                "start:5","write:Int32:7","start:2","packed:123","write:Byte:23","packed:3",
                "write:Byte:4","write:Byte:2","write:Byte:4","write:Byte:2","write:Byte:7","write:Byte:253",
                "write:Byte:2","write:Boolean:False","write:Boolean:True","write:UInt16:513","end","end"
            }));
        });
        foreach (bool tie in new[] { false, true })
            Test($"no exile and tie={tie} preserved for peers", () =>
            {
                var hud = new MeetingHud();
                MeetingResultSender.Complete(hud, Array.Empty<MeetingHud.VoterState>(), new(null, tie, 255, 0));
                Check(AmongUsClient.Packets.Single().Skip(5).SequenceEqual(new[] {
                    "packed:0","write:Byte:255","write:Boolean:" + tie,"write:Boolean:False","write:UInt16:0","end","end"
                }));
                Check(hud.Calls == 1);
            });
        Test("only connected Shell peers receive the summary once; no invalid id broadcast", () =>
        {
            foreach (int id in new[] { 1, 2, 3, 3, 4, 5, 6, -1, -2 })
            {
                var player = new PlayerControl { OwnerId = id, notRealPlayer = id == 5, AmOwner = id == 6 };
                player.Data.Disconnected = id == 4;
                if (id != 2) player.gameObject.name = "Shell";
                PlayerCatch.AllPlayerControls.Add(player);
            }
            MeetingResultSender.SendModSummary(new(null, false, 255, 0), "summary");
            Check(MessageWriter.Created.Single().Option == SendOption.None);
            Check(AmongUsClient.Packets.Single().SequenceEqual(new[] {
                "start:6","write:Int32:7","packed:3","start:2","packed:100","write:Byte:252","write:Int32:42",
                "write:Byte:255","write:Boolean:False","write:Byte:255","write:UInt16:0","write:String:summary","end","end"
            }));
        });
        Test("voting send failure never replays or double recycles", () =>
        {
            AmongUsClient.ThrowSend = true;
            try { MeetingResultSender.Complete(new(), Array.Empty<MeetingHud.VoterState>(), new(null, false, 255, 0)); }
            catch (InvalidOperationException) { }
            Check(AmongUsClient.Sends == 1 && MessageWriter.Created.Single().Recycles == 1);
        });
        Test("14 viewers x 7 refreshes with 7 name changes: no empty packets", () =>
        {
            for (int tick = 0; tick < 7; tick++)
                for (int id = 2; id <= 15; id++)
                {
                    CustomRpcSender sender = null;
                    if (id == tick + 2) CustomRpcSenderExtensions.QueueRoleName(ref sender, id, 70, "name");
                    sender?.SendMessage();
                }
            Check(AmongUsClient.Sends == 7 && MessageWriter.Created.Count == 7);
            for (int i = 0; i < 7; i++)
                Check(AmongUsClient.Packets[i].SequenceEqual(new[] {
                    "start:6","write:Int32:7","packed:" + (i + 2),"start:2","packed:70","write:Byte:6",
                    "write:UInt32:70","write:String:name","write:Boolean:True","end","end"
                }));
        });
        Test("name packets keep recipient, order and split boundaries", () =>
        {
            CustomRpcSender sender = null;
            CustomRpcSenderExtensions.QueueRoleName(ref sender, 9, 12, "<size=0>");
            CustomRpcSenderExtensions.QueueRoleName(ref sender, 9, 13, "second");
            sender.SendMessage();
            sender = null;
            CustomRpcSenderExtensions.QueueRoleName(ref sender, 9, 14, "third");
            sender.SendMessage();
            Check(AmongUsClient.Packets.Count == 2 && AmongUsClient.Packets.All(x => x[2] == "packed:9"));
            Check(AmongUsClient.Packets[0].Where(x => x.StartsWith("write:String:")).SequenceEqual(new[] { "write:String:<size=0>", "write:String:second" }));
            Check(AmongUsClient.Packets[1].Contains("write:String:third"));
        });
        Test("vote traffic at +48.01s survives short log rollover and excludes cleanup", () =>
        {
            var window = new VoteTrafficWindow();
            Check(window.Describe(51) == null);
            window.Begin(100);
            window.Record(99.9, false, true, false, 800);
            window.Record(100.1, false, true, false, 60);
            window.Record(100.4, true, true, false, 250);
            window.Record(104, false, false, true, 10);
            window.Record(104.2, false, false, false, 99);
            window.Record(148.02, false, true, false, 999);
            Check(window.Describe(148.01) == "vote_ms=48010 whole_s=48 first_s=1n/60B rel=1 peak=2@4s rel_peak=1@0s max_bytes=99 empty=1 no_rx_s=47");
            Check(window.Describe(156.45).StartsWith("vote_ms=56450 "));
            Check(window.Describe(176) == null);
            window.Begin(200);
            Check(window.Describe(203).Contains("first_s=0n/0B"));
            window.Reset();
            Check(window.Describe(204) == null);
        });
    }
}
