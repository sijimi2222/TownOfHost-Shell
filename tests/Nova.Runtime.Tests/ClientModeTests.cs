using TownOfHost;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Impostor;
using UnityEngine;

namespace TownOfHost.Modules
{
    // 本物は Unity の部品を使うので、出したかどうかだけを数える代役にする
    internal static class ClientMode { public static bool Active; }
    internal sealed class NovaBeamVisual { public readonly Nova Nova; public bool Gone; public NovaBeamVisual(Nova nova) => Nova = nova; }
    internal static class ClientVisuals { public static readonly List<NovaBeamVisual> All = new(); public static void Add(NovaBeamVisual v) => All.Add(v); }
}

static partial class Program
{
    static void ClientModeTests()
    {
        void Case(string name, Action action) => Test("client mode: " + name, () =>
        {
            ClientVisuals.All.Clear(); ClientMode.Active = true; ClientAim.Clear();
            try { action(); } finally { ClientMode.Active = false; ClientAim.Clear(); }
        });
        Nova Ready() { var n = N(); Tick(0, n); Check(Get<bool>(n, "TilesReady"), "not ready at once"); return n; }

        Case("a full shot makes no dummy and still kills", () =>
        {
            var n = Ready(); var hit = P(2, x: 5); var safe = P(3, x: -5);
            Check(!Press(n)); Check(Get<bool>(n, "charging")); Eq(Nova.VisualPhase.Charge, n.CurrentVisualPhase);
            Lock(n); Eq(Nova.VisualPhase.Locked, n.CurrentVisualPhase);
            Fire(n); Eq(Nova.VisualPhase.Beam, n.CurrentVisualPhase);
            Check(!hit.IsAlive() && safe.IsAlive(), "hit area changed");
            Eq(0, CustomNetObject.AllObjects.Count); Eq(0, CustomNetObject.VisualAttempts); Eq(1, ClientVisuals.All.Count);
            Tick(Time.time + 1.6f, n); Eq(Nova.VisualPhase.None, n.CurrentVisualPhase);
        });
        Case("the mouse or finger turns the beam at once, and locking keeps it", () =>
        {
            var n = Ready(); var above = P(2, y: 5); var side = P(3, x: 5);
            Eq(0, ClientAim.Wants); ClientAim.Angle = 90; Press(n); Tick(Time.time + .1f, n);
            Check(ClientAim.Wants > 0 && ClientAim.Style == AimStyle.Hidden); Check(Math.Abs(Get<float>(n, "angle") - 90) < .01f, "angle " + Get<float>(n, "angle"));
            Lock(n); ClientAim.Angle = 0; Fire(n);
            Check(!above.IsAlive() && side.IsAlive(), "beam did not follow the aim");
        });
        Case("state reaches another client and draws there", () =>
        {
            var n = Ready(); n.Player.transform.position = new(3, 4); Press(n);
            var packet = Sender.Packets.Last(); Eq(18, packet.Length);
            var anchor = n.VisualAnchor;
            AmongUsClient.Instance.AmHost = false; ClientMode.Active = false; ClientVisuals.All.Clear();
            var remote = N(5); remote.ReceiveRPC(new(packet.Skip(1).ToArray()));
            Eq(Nova.VisualPhase.Charge, remote.CurrentVisualPhase); Eq(1, ClientVisuals.All.Count);
            Eq(anchor.x, remote.VisualAnchor.x); Eq(anchor.y, remote.VisualAnchor.y);
            remote.OnFixedUpdate(remote.Player); Eq(Nova.VisualPhase.Charge, remote.CurrentVisualPhase);
        });
        Case("broken position is ignored", () =>
        {
            AmongUsClient.Instance.AmHost = false; ClientMode.Active = false; var n = N();
            var writer = new Hazel.MessageWriter();
            writer.Write(true); writer.Write(false); writer.Write(false); writer.Write(0f); writer.Write((byte)1);
            writer.Write((byte)1); writer.Write(float.NaN); writer.Write(1f);
            n.ReceiveRPC(new(writer.ToByteArray(false))); Eq(0, ClientVisuals.All.Count); Eq(Nova.VisualPhase.None, n.CurrentVisualPhase);
        });
        foreach (string end in new[] { "report", "meeting", "destroy", "death" }) Case("drawing ends on " + end, () =>
        {
            var n = Ready(); Press(n);
            if (end == "report") n.OnReportDeadBody(null, null);
            if (end == "meeting") n.OnStartMeeting();
            if (end == "destroy") n.OnDestroy();
            if (end == "death") { n.Player.Data.IsDead = true; n.OnDead(n.Player); }
            Eq(Nova.VisualPhase.None, n.CurrentVisualPhase); Eq(1.25f, TownOfHost.Main.AllPlayerSpeed[1]);
        });
        Test("host mode never draws locally and keeps the old packet", () =>
        {
            ClientVisuals.All.Clear(); var n = N(); Start(n);
            Eq(9, Sender.Packets.Last().Length); Eq(0, ClientVisuals.All.Count); Eq(Nova.VisualPhase.None, n.CurrentVisualPhase);
            Check(CustomNetObject.AllObjects.Count > 0, "dummies missing");
        });
    }
}
