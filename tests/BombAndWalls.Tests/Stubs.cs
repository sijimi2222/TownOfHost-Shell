global using static TownOfHost.Translator;
using TownOfHost;
using TownOfHost.Roles.Core;
using UnityEngine;

namespace AmongUs.GameOptions { public enum RoleTypes { Crewmate, Impostor } public interface IGameOptions { } }
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude => x * x + y * y; public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector2 normalized { get { var m = magnitude; return m > 1e-5f ? new(x / m, y / m) : new(0, 0); } }
        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, float s) => new(a.x * s, a.y * s);
    }
    public static class Mathf
    {
        public const float PI = MathF.PI, Deg2Rad = PI / 180f, Rad2Deg = 180f / PI;
        public static float Cos(float n) => MathF.Cos(n); public static float Sin(float n) => MathF.Sin(n); public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        public static float Abs(float n) => MathF.Abs(n); public static float Max(float a, float b) => MathF.Max(a, b);
        public static int CeilToInt(float n) => (int)MathF.Ceiling(n); public static int RoundToInt(float n) => (int)MathF.Round(n);
        public static float MoveTowardsAngle(float a, float b, float d) => b; public static float DeltaAngle(float a, float b) => b;
    }
    public static class Time { public static float fixedDeltaTime = .1f, time; }
    public class Transform { public Vector2 position; }
}
namespace Hazel
{
    public class MessageWriter { public void Write(object v) { } }
    public class MessageReader { public int ReadInt32() => 0; public byte ReadByte() => 0; }
}
public class RoomArea { public bool OverlapPoint(Vector2 p) => true; }
public class PlainShipRoom { public RoomArea roomArea = new(); }
public class Vent { public Transform transform = new(); }
public class ShipStatus { public static ShipStatus Instance = new(); public PlainShipRoom[] AllRooms = { new() }; public Vent[] AllVents = Array.Empty<Vent>(); }
public static class Constants { public const int ShipOnlyMask = 1, ShipAndObjectsMask = 3, ShipAndAllObjectsMask = 7; }
public static class PhysicsHelpers
{
    // 壁の線: 層(1=壁 2=物 4=背の低い物)と両端
    public static readonly List<(int Layer, Vector2 A, Vector2 B)> Walls = new();
    public static bool AnyNonTriggersBetween(Vector2 from, Vector2 dir, float length, int mask)
    {
        var d = dir * length;
        foreach (var (layer, a, b) in Walls)
        {
            if ((layer & mask) == 0) continue;
            var e = b - a; var den = d.x * e.y - d.y * e.x; if (den == 0) continue;
            var p = a - from; var t = (p.x * e.y - p.y * e.x) / den; var u = (p.x * d.y - p.y * d.x) / den;
            if (t is >= 0 and <= 1 && u is >= 0 and <= 1) return true;
        }
        return false;
    }
}
public class Animations { public bool IsPlayingAnyLadderAnimation() => false; }
public class PlayerPhysics { public Animations Animations = new(); }
public class Cosmetics { public bool FlipX; }
public class NetworkedPlayerInfo { public bool Disconnected; }
public class PlayerControl
{
    public byte PlayerId; public bool Alive = true, inVent, onLadder, inMovingPlat; public NetworkedPlayerInfo Data = new();
    public Transform transform = new(); public PlayerPhysics MyPhysics = new(); public Cosmetics cosmetics = new();
}
namespace TownOfHost.Roles.Core
{
    public enum From { TownOfHost_Shell }
    public enum HasTask { False }
    public class SimpleRoleInfo
    {
        public string RoleColor = "";
        public Action Setup;
        public static SimpleRoleInfo Create(Type t, Func<PlayerControl, RoleBase> f, CustomRoles r, Func<AmongUs.GameOptions.RoleTypes> n, CustomRoleTypes c, int id, Action setup, string alias, string color, (int, int) sort, bool desync, CountTypes countType, From from, bool isNewRole) => new() { Setup = setup };
    }
    public class RoleAbilityContext { readonly RoleBase r; public RoleAbilityContext(RoleBase r) => this.r = r; public bool IsCurrent => true; public bool CanAct => r.Player.IsAlive(); }
    public class RoleBase
    {
        public PlayerControl Player;
        public RoleBase(SimpleRoleInfo i, PlayerControl p, Func<HasTask> t) { Player = p; CustomRoleManager.AllActiveRoles[p.PlayerId] = this; }
        public bool Is(PlayerControl p) => p.PlayerId == Player.PlayerId;
        protected Sender CreateSender() => new();
        public virtual void OnFixedUpdate(PlayerControl p) { } public virtual void OnStartMeeting() { } public virtual void OnDestroy() { }
        public virtual void OnReportDeadBody(PlayerControl p, NetworkedPlayerInfo n) { }
        public virtual string GetProgressText(bool comms = false, bool GameLog = false) => "";
        public virtual string GetLowerText(PlayerControl a, PlayerControl b = null, bool c = false, bool d = false) => "";
        public virtual void ReceiveRPC(Hazel.MessageReader r) { }
    }
    public class Sender : IDisposable { public Hazel.MessageWriter Writer = new(); public void Dispose() { } }
    public class MurderInfo { public PlayerControl K, T; public bool IsSuicide, DoKill = true; public (PlayerControl, PlayerControl) AttemptTuple => (K, T); }
    public static class CustomRoleManager
    {
        public static readonly Dictionary<byte, RoleBase> AllActiveRoles = new(); public static readonly List<byte> Killed = new();
        // 本物と同じく、もう死んでいる人はキルできない(CheckForInvalidMurdering のキルボタンの確認)
        public static bool OnCheckMurder(PlayerControl k, PlayerControl t, PlayerControl ak, PlayerControl at, bool force, bool noAbility, int power, CustomDeathReason r)
        { if (!k.Alive || !t.Alive) return false; t.Alive = false; Killed.Add(t.PlayerId); return true; }
    }
}
namespace TownOfHost.Roles.Core.Interfaces { public interface IKiller { } }
namespace TownOfHost.Roles.Impostor
{
    public class FireworkTile { public bool Failed, Created; public void Hide() { } public void Despawn() { } public bool DrawOn(TownOfHost.Modules.ClientLook l, PlayerControl p, Vector2 o) => true; public void Show(string s, Vector2 p) { } public void MoveTo(Vector2 p) { } }
}
namespace TownOfHost.Modules { public static class Unused { } }
namespace TownOfHost
{
    public enum CustomRoles { BombPasser } public enum CustomRoleTypes { Neutral } public enum CountTypes { Crew } public enum CustomDeathReason { Bombed }
    public enum CustomWinner { Default, None, Draw, BombPasser }
    public enum OptionFormat { Seconds, Players, Multiplier }
    public record struct Rule(float A, float B, float C);
    public class OptionItem { public float Value; public OptionItem SetValueFormat(OptionFormat f) => this; public float GetFloat() => Value; public int GetInt() => (int)Value; }
    public static class Made { public static readonly Dictionary<int, OptionItem> Items = new(); public static OptionItem Add(int id, float v) => Items[id] = new() { Value = v }; }
    public static class FloatOptionItem { public static OptionItem Create(SimpleRoleInfo i, int id, object n, Rule r, float v, bool f) => Made.Add(id, v); }
    public static class IntegerOptionItem { public static OptionItem Create(SimpleRoleInfo i, int id, object n, Rule r, int v, bool f) => Made.Add(id, v); }
    public static class SoloWinOption { public static void Create(SimpleRoleInfo i, int id, int defo) { } }
    public static class CustomWinnerHolder { public static CustomWinner WinnerTeam; public static HashSet<byte> NeutralWinnerIds = new(); public static bool ResetAndSetAndChWinner(CustomWinner w, byte id) { WinnerTeam = w; return true; } }
    public class NormalOptions { public float PlayerSpeedMod = 1f; public byte MapId = 99; }
    public static class Main { public static readonly Dictionary<byte, float> AllPlayerSpeed = new(); public static NormalOptions NormalOptions = new(); }
    public static class PlayerCatch
    {
        public static readonly List<PlayerControl> All = new(); public static IEnumerable<PlayerControl> AllAlivePlayerControls => All.Where(p => p.Alive);
        public static PlayerControl GetPlayerById(byte id) => All.FirstOrDefault(p => p.PlayerId == id);
    }
    public static class RandomSpawn
    {
        public class SpawnMap { public Dictionary<string, Vector2> Positions = new(); }
        public class SkeldSpawnMap : SpawnMap { } public class MiraHQSpawnMap : SpawnMap { } public class PolusSpawnMap : SpawnMap { } public class AirshipSpawnMap : SpawnMap { } public class FungleSpawnMap : SpawnMap { }
    }
    public static class Ext
    {
        public static bool IsAlive(this PlayerControl p) => p.Alive; public static Vector2 GetTruePosition(this PlayerControl p) => p.transform.position;
        public static void RpcSnapToForced(this PlayerControl p, Vector2 v) => p.transform.position = v; public static void MarkDirtySettings(this PlayerControl p) { } public static void SetKillCooldown(this PlayerControl p) { }
        public static string GetNameWithRole(this PlayerControl p) => ""; public static string RemoveHtmlTags(this string s) => s; public static string GetLogPlayerName(this NetworkedPlayerInfo p) => "";
    }
    public static class Logger { public static void Info(string a, string b) { } }
    public static class Utils { public static string ColorString(string c, string s) => s; }
    public static class UtilsNotifyRoles { public static void NotifyRoles(bool OnlyMeName = false, PlayerControl SpecifySeer = null) { } }
    public static class Translator { public static string GetString(string s) => s; }
}
