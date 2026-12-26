using System.Reflection;
using Hazel;
using TownOfHost;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Crewmate;
using UnityEngine;

internal static class Program
{
    static int passed, failed;
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static void Test(string name, Action run)
    {
        ClientMode.Active = false; Time.time = 0f; GameStates.IsInTask = true; GameStates.IsMeeting = false;
        AmongUsClient.Instance = new(); RoleBase.Sent.Clear(); TownOfHost.Main.AllPlayerSpeed.Clear();
        for (int i = 0; i < 16; i++) StepInPlace.Stop((byte)i);
        try { run(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception e) { failed++; Console.WriteLine($"FAIL {name}: {(e.InnerException ?? e).Message}"); }
    }
    static (Sage, PlayerControl) New(byte id = 3)
    {
        Sage.RoleInfo.Setup();
        var player = new PlayerControl { PlayerId = id }; player.transform.position = new(2f, 1f, .5f);
        var role = new Sage(player);
        typeof(Sage).GetField("cooldownTimer", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(role, 0f);
        return (role, player);
    }
    // 1回分: 足踏みの処理 → 物理で進む → 役の処理
    static void Tick(Sage role, PlayerControl p)
    {
        StepInPlace.Hold(p.MyPhysics);
        var v = p.MyPhysics.body.velocity; p.transform.position = new(p.transform.position.x + v.x * .02f, p.transform.position.y, p.transform.position.z);
        Time.time += .02f; role?.OnFixedUpdate(p);
    }

    static void Main_()
    {
        Test("host mode keeps the old barrier and message", () =>
        {
            var (role, p) = New(); role.ActivateBarrier();
            Check(!StepInPlace.Holds(3), "steps in host mode");
            Check(RoleBase.Sent.Count == 1 && RoleBase.Sent[0].Option == SendOption.None && RoleBase.Sent[0].Writer.Values.Count == 5, "message changed");
            Tick(role, p); Check(p.MyPhysics.body.velocity.x == 0f, "moves in host mode");
            int snaps = AmongUsClient.Instance.Snaps; p.transform.position = new(2.5f, 1f, 0f); role.OnFixedUpdate(p);
            Check(AmongUsClient.Instance.Snaps == snaps + 1 && p.transform.position.x == 2f, "not pulled back");
        });
        Test("client mode walks without moving, facing the same way", () =>
        {
            foreach (bool left in new[] { false, true })
            {
                ClientMode.Active = true; var (role, p) = New(); p.cosmetics.FlipX = left; role.ActivateBarrier();
                p.transform.position = new(2f, 1f, .5f); int snaps = AmongUsClient.Instance.Snaps;
                for (int i = 0; i < 100; i++)
                {
                    Tick(role, p);
                    Check(p.MyPhysics.body.velocity.x == (left ? -1f : 1f), "no walking");
                    Check(MathF.Abs(p.transform.position.x - 2f) < .03f && p.transform.position.z == .5f, "moved");
                }
                Check(AmongUsClient.Instance.Snaps == snaps, "sends a position every tick");
                role.OnDestroy(); RoleBase.Sent.Clear();
            }
        });
        Test("the walk ends with the barrier and leaves no speed", () =>
        {
            ClientMode.Active = true; var (role, p) = New(); role.ActivateBarrier();
            for (int i = 0; i < 260; i++) Tick(role, p);
            Check(!StepInPlace.Holds(3) && p.MyPhysics.body.velocity.x == 0f, "still walking");
            Check(RoleBase.Sent.Count == 2 && RoleBase.Sent.All(s => s.Option == SendOption.Reliable), "end not sent reliably");
        });
        Test("a participant starts and stops from the host's messages", () =>
        {
            ClientMode.Active = true; var (host, hp) = New(); host.ActivateBarrier(); host.OnStartMeeting();
            var on = RoleBase.Sent[0].Writer.Values; var off = RoleBase.Sent[1].Writer.Values;
            ClientMode.Active = false; AmongUsClient.Instance.AmHost = false;
            var (role, p) = New(5); p.transform.position = new(2.3f, 1f, .5f);
            role.ReceiveRPC(new MessageReader(on)); Tick(null, p);
            Check(StepInPlace.Holds(5) && MathF.Abs(p.transform.position.x - 2f) < .03f, "not started");
            role.ReceiveRPC(new MessageReader(off)); Check(!StepInPlace.Holds(5) && p.MyPhysics.body.velocity.x == 0f, "not stopped");
        });
        Test("a participant in a host mode room never steps", () =>
        {
            var (host, _) = New(); host.ActivateBarrier(); var (role, _) = New(5);
            role.ReceiveRPC(new MessageReader(RoleBase.Sent[0].Writer.Values)); Check(!StepInPlace.Holds(5), "stepped");
        });
        Test("a lost ending cannot lock the player", () =>
        {
            ClientMode.Active = true; var (role, p) = New(); role.ActivateBarrier();
            for (int i = 0; i < 320; i++) Tick(null, p);
            Check(!StepInPlace.Holds(3) && p.MyPhysics.body.velocity.x == 0f, "locked forever");
        });
        Test("death, meetings and leaving the task phase stop the walk", () =>
        {
            foreach (var stop in new Action<PlayerControl>[] { p => p.Alive = false, _ => GameStates.IsMeeting = true, _ => GameStates.IsInTask = false })
            {
                ClientMode.Active = true; GameStates.IsMeeting = false; GameStates.IsInTask = true;
                var (role, p) = New(); role.ActivateBarrier(); Tick(null, p); stop(p); Tick(null, p);
                Check(!StepInPlace.Holds(3) && p.MyPhysics.body.velocity.x == 0f, "still walking");
            }
        });
        Test("other players and the next game's player are not touched", () =>
        {
            ClientMode.Active = true; var (role, p) = New(); role.ActivateBarrier();
            var other = new PlayerControl { PlayerId = 4 }; StepInPlace.Hold(other.MyPhysics); Check(other.MyPhysics.body.velocity.x == 0f, "other walks");
            var next = new PlayerControl { PlayerId = 3 }; StepInPlace.Hold(next.MyPhysics); Check(next.MyPhysics.body.velocity.x == 0f && !StepInPlace.Holds(3), "next game's player walks");
        });
    }
    static void Main()
    {
        Main_();
        Console.WriteLine($"RESULT {passed} passed, {failed} failed"); Environment.ExitCode = failed == 0 ? 0 : 1;
    }
}
