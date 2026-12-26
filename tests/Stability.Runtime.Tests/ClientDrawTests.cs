using System.Linq;
using System.Collections.Generic;
using TownOfHost;
using TownOfHost.Modules;
using UnityEngine;

namespace TownOfHost.Modules
{
    internal static class ClientMode { internal static bool Active; }
    internal static class ClientDraw
    {
        internal const byte Everyone = byte.MaxValue;
        internal static readonly List<(string Op, ushort Id, byte Viewer, ClientLook Look, Vector2 Pos)> Log = new();
        private static ushort last;
        internal static ushort NewId() => ++last;
        internal static readonly HashSet<byte> Covered = new();
        internal static bool Covers(byte player) => Covered.Contains(player);
        internal static void Show(ushort id, byte viewer, ClientLook look, Vector2 pos) => Log.Add(("show", id, viewer, look, pos));
        internal static void Move(ushort id, byte viewer, Vector2 pos) => Log.Add(("move", id, viewer, default, pos));
        internal static void Remove(ushort id, byte viewer) => Log.Add(("remove", id, viewer, default, default));
    }
}

namespace UnityEngine
{
    public static class Time { public static float fixedTime; }
    public static class Mathf { public static int RoundToInt(float value) => (int)System.MathF.Round(value); }
}

namespace TownOfHost.Roles.Core
{
    public class RoleBase { public PlayerControl Player; }
    public static class RoleStub
    {
        public static readonly Dictionary<PlayerControl, RoleBase> Roles = new();
        public static readonly HashSet<PlayerControl> Dead = new();
        public static RoleBase GetRoleClass(this PlayerControl player) => Roles.GetValueOrDefault(player);
        public static bool IsAlive(this PlayerControl player) => !Dead.Contains(player);
    }
}

partial class Program
{
    class Drawing : CustomNetObject
    {
        public bool Allowed = true, ThrowDraw; public byte Viewer = ClientDraw.Everyone; public int Created, DrawnCalls, Failed;
        protected override bool CanCreate => Allowed;
        protected override bool ClientDrawn => true;
        protected override byte ClientViewer => Viewer;
        protected override void OnCreated() => Created++;
        protected override void OnCreateFailed() => Failed++;
        protected override void OnDrawn() { DrawnCalls++; if (ThrowDraw) throw new System.InvalidOperationException("synthetic"); }
        public void Spawn(Vector2 at) => CreateNetObject(at);
        public void End() => EndDraw();
        public void OldCalls() { SetName("x"); SetAppearance(1); SnapToPosition(new(9, 9)); }
    }

    static void ClientDrawTests()
    {
        void Case(string name, System.Action action) => Test("client draw: " + name, () =>
        {
            Peers(9); ClientMode.Active = true; ClientDraw.Log.Clear();
            try { action(); } finally { ClientMode.Active = false; }
        });
        var star = new ClientLook(ClientArt.Star);
        Case("no dummy, no vanilla packet, position kept", () =>
        {
            int sends = AmongUsClient.Sends, players = PlayerControl.AllPlayerControls.Count;
            var d = new Drawing(); d.Spawn(new(1, 2));
            Check(d.DrawnCalls == 1 && d.Created == 0 && d.PlayerControl == null && d.Position.x == 1 && d.Position.y == 2);
            Check(d.DrawAt(star, new(3, 4)) && d.Position.x == 3); d.OldCalls();
            Check(d.Position.x == 3);
            Advance(3); d.Despawn(); d.Despawn(); Advance(3);
            Check(AmongUsClient.Sends == sends && PlayerControl.AllPlayerControls.Count == players && !CustomNetObject.AllObjects.Contains(d));
            Check(ClientDraw.Log.Select(l => l.Op).SequenceEqual(new[] { "show", "remove" }));
        });
        Case("same picture only moves, small moves are skipped", () =>
        {
            var d = new Drawing(); d.Spawn(new(0, 0));
            d.DrawAt(star, new(0, 0)); d.DrawAt(star, new(0, 0)); d.DrawAt(star, new(0.005f, 0)); d.DrawAt(star, new(1, 0)); d.DrawAt(star with { Angle = 5 }, new(1, 0));
            Check(ClientDraw.Log.Select(l => l.Op).SequenceEqual(new[] { "show", "move", "show" }));
            d.End(); d.End(); d.DrawAt(star, new(1, 0));
            Check(ClientDraw.Log.Select(l => l.Op).SequenceEqual(new[] { "show", "move", "show", "remove", "show" }));
            Check(ClientDraw.Log.Select(l => l.Id).Distinct().Count() == 1); d.Despawn();
        });
        Case("following keeps the stored position", () =>
        {
            var d = new Drawing(); d.Spawn(new(5, 5));
            Check(d.DrawOn(star, new PlayerControl { PlayerId = 3 }, new(0, 1)) && d.DrawOn(star, null, new(0, 1)));
            Check(d.Position.x == 5 && ClientDraw.Log.Single().Look.Follow == 3); d.Despawn();
        });
        Case("private picture is only for its viewer", () =>
        {
            var d = new Drawing { Viewer = 4 }; d.Spawn(new(0, 0)); d.DrawAt(star, new(1, 1)); d.DrawAt(star, new(2, 2)); d.Despawn();
            Check(ClientDraw.Log.Count == 3 && ClientDraw.Log.All(l => l.Viewer == 4));
        });
        Case("refused or failed drawing is cleaned up", () =>
        {
            var no = new Drawing { Allowed = false }; no.Spawn(new(0, 0)); Check(no.DrawnCalls == 0 && !CustomNetObject.AllObjects.Contains(no));
            var bad = new Drawing { ThrowDraw = true }; bad.Spawn(new(0, 0)); Check(bad.Failed == 1 && !CustomNetObject.AllObjects.Contains(bad));
            Check(bad.DrawAt(star, new(1, 1)) && ClientDraw.Log.Count == 0);
        });
        Case("game reset removes everything", () =>
        {
            var d = new Drawing(); d.Spawn(new(0, 0)); d.DrawAt(star, new(1, 1)); CustomNetObject.Reset();
            Check(!CustomNetObject.AllObjects.Contains(d) && ClientDraw.Log[^1].Op == "remove");
        });
        // 絵だけを足す物 (ClientEffect)
        void Frames(float seconds) { for (float t = 0; t < seconds; t += 0.02f) { Time.fixedTime += 0.02f; ClientEffect.Tick(); } }
        string Ops() => string.Join(",", ClientDraw.Log.Select(l => l.Op));
        Case("effect follows the state and removes itself", () =>
        {
            Vector2 at = new(1, 1); bool on = true; int before = CustomNetObject.AllObjects.Count;
            ClientEffect.Show(() => on ? (star, at) : null, 4);
            Check(Ops() == "show" && ClientDraw.Log[0].Viewer == 4);
            Frames(1); Check(Ops() == "show"); at = new(2, 1); Frames(0.1f); Check(Ops() == "show,move");
            on = false; Frames(0.1f); Check(Ops() == "show,move,remove" && CustomNetObject.AllObjects.Count == before);
        });
        Case("flash ends by time, nothing for an empty or failing state", () =>
        {
            int before = CustomNetObject.AllObjects.Count;
            ClientEffect.Flash(star, new(1, 1), 0.4f); Frames(0.3f); Check(Ops() == "show"); Frames(0.2f); Check(Ops() == "show,remove");
            ClientDraw.Log.Clear(); ClientEffect.Show(() => null); ClientEffect.Show(() => throw new System.InvalidOperationException("synthetic"));
            Check(ClientDraw.Log.Count == 0 && CustomNetObject.AllObjects.Count == before);
        });
        Case("beam ends with the role, the player or the meeting", () =>
        {
            foreach (int end in new[] { 0, 1, 2, 3 })
            {
                ClientDraw.Log.Clear();
                var player = new PlayerControl { PlayerId = 6 }; var role = new TownOfHost.Roles.Core.RoleBase { Player = player };
                TownOfHost.Roles.Core.RoleStub.Roles[player] = role; bool firing = false, done = false;
                ClientEffect.Follow(role, () => done ? default : firing ? ClientEffect.Beam(true, 2.6f, 0x00cfff) : ClientEffect.Charge(player, 2.6f, 0x00cfff, 3f));
                firing = true; Frames(0.1f);
                Check(Ops() == "show,show" && ClientDraw.Log.All(l => l.Look.Follow == 6));
                Check(ClientDraw.Log[0].Look is { Art: ClientArt.Charge, Number: 30, Angle: 0 } && ClientDraw.Log[1].Look is { Art: ClientArt.Beam, Size: 2.6f, Angle: 180 });
                if (end == 0) done = true; else if (end == 1) TownOfHost.Roles.Core.RoleStub.Dead.Add(player);
                else if (end == 2) TownOfHost.Roles.Core.RoleStub.Roles[player] = new(); else GameStates.IsMeeting = true;
                Frames(0.1f); GameStates.IsMeeting = false; Check(Ops() == "show,show,remove");
            }
        });
        Case("web stays through a meeting", () =>
        {
            bool on = true; ClientEffect.Show(() => on ? (new ClientLook(ClientArt.Web), new Vector2(1, 1)) : null);
            GameStates.IsMeeting = true; Frames(0.2f); GameStates.IsMeeting = false; Check(Ops() == "show"); on = false; Frames(0.1f); Check(Ops() == "show,remove");
        });
        Test("client draw: host mode makes no effect and keeps the text beam", () =>
        {
            Peers(3); ClientDraw.Log.Clear(); ClientDraw.Covered.Clear(); int before = CustomNetObject.AllObjects.Count, asked = 0;
            ClientEffect.Show(() => { asked++; return (star, new Vector2(1, 1)); }); ClientEffect.Flash(star, new(1, 1), 1f);
            var player = new PlayerControl { PlayerId = 6 };
            Check(asked == 0 && ClientDraw.Log.Count == 0 && CustomNetObject.AllObjects.Count == before && !ClientEffect.Covers(player) && !ClientEffect.Covers(null));
            ClientDraw.Covered.Add(6); Check(ClientEffect.Covers(player)); ClientDraw.Covered.Clear();
        });
        Test("client draw: host mode still makes a dummy", () =>
        {
            Peers(3); ClientDraw.Log.Clear(); int sends = AmongUsClient.Sends;
            var d = new Drawing(); d.Spawn(new(1, 1)); Advance(2);
            Check(d.Created == 1 && d.DrawnCalls == 0 && d.PlayerControl != null && AmongUsClient.Sends > sends);
            Check(!d.DrawAt(star, new(2, 2)) && !d.DrawOn(star, null, new(0, 0)) && ClientDraw.Log.Count == 0); d.Despawn();
        });
    }
}
