// Sage.cs と StepInPlace.cs (どちらも本物) を動かすための、Unity とゲームの代わり
using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Roles.Core;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => new();
        public static float Distance(Vector2 a, Vector2 b) => MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 v) => new(v.x, v.y);
        public static implicit operator Vector3(Vector2 v) => new(v.x, v.y, 0f);
    }
    public static class Time { public static float time, fixedDeltaTime = .02f; }
    public static class Mathf { public static float Max(float a, float b) => MathF.Max(a, b); }
    public class Transform { public Vector3 position; }
    public class Rigidbody2D { public Vector2 velocity; }
}
namespace HarmonyLib { public class HarmonyPatch : Attribute { public HarmonyPatch(params object[] args) { } } }
namespace Hazel
{
    public enum SendOption { None, Reliable }
    public class MessageWriter { public readonly List<object> Values = new(); public void Write(object v) => Values.Add(v); }
    public class MessageReader
    {
        readonly List<object> data; public int Position; public int Length => data.Count;
        public MessageReader(List<object> values) { data = values; }
        public bool ReadBoolean() => (bool)data[Position++];
        public float ReadSingle() => (float)data[Position++];
    }
    public static class NetHelpers { public static void WriteVector2(Vector2 v, MessageWriter w) => w.Write(v); }
}
namespace AmongUs.GameOptions
{
    public enum RoleTypes { Engineer }
    public enum FloatOptionNames { PlayerSpeedMod }
    public interface IGameOptions { }
}
public enum RpcCalls { SnapTo }
public class AmongUsClient
{
    public static AmongUsClient Instance = new(); public bool AmHost = true; public int Snaps;
    public MessageWriter StartRpcImmediately(uint id, byte call, SendOption option) => new();
    public void FinishRpcImmediately(MessageWriter w) => Snaps++;
}
public class NetTransform { public uint NetId; public ushort lastSequenceId; public PlayerControl Owner; public void SnapTo(Vector2 p) => Owner.transform.position = p; }
public class Cosmetics { public bool FlipX; }
public class PlayerPhysics { public PlayerControl myPlayer; public Rigidbody2D body = new(); public void FixedUpdate() { } }
public class PlayerData { public Outfit DefaultOutfit = new(); }
public class Outfit { public string PetId = "pet"; }
public class PlayerControl
{
    public byte PlayerId; public bool Alive = true; public PlayerData Data = new(); public Outfit CurrentOutfit = new();
    public Transform transform = new(); public Cosmetics cosmetics = new(); public PlayerPhysics MyPhysics = new(); public NetTransform NetTransform = new();
    public PlayerControl() { MyPhysics.myPlayer = this; NetTransform.Owner = this; }
}
namespace TownOfHost
{
    public enum CustomRoleTypes { Crewmate }
    public enum CustomRoles { Sage }
    public enum CustomDeathReason { Counter }
    public enum OptionFormat { Seconds }
    public record NumberRule(float Min, float Max, float Step);
    public class OptionItem { public float Value; public float GetFloat() => Value; public OptionItem SetValueFormat(OptionFormat f) => this; }
    public static class FloatOptionItem { public static OptionItem Create(SimpleRoleInfo i, int id, object name, NumberRule rule, float value, bool flag) => new() { Value = value }; }
    public class RealOptions { public float GetFloat(FloatOptionNames n) => 1.25f; }
    public static class Main { public const float MinSpeed = .0001f; public static Dictionary<byte, float> AllPlayerSpeed = new(); public static RealOptions RealOptionsData = new(); }
    public static class AURoleOptions { public static float EngineerCooldown, EngineerInVentMaxTime; }
    public static class GameStates { public static bool IsInTask = true, IsMeeting; }
    public class PlayerState { public CustomDeathReason DeathReason; public static PlayerState GetByPlayerId(byte id) => new(); }
    public class LateTask { public LateTask(Action a, float t, string n, bool log = false) { } }
    public static class Logger { public static void Info(string m, string t) { } public static void Error(string m, string t) { } }
    public static class UtilsGameLog { public static void AddGameLog(string a, string b) { } }
    public static class UtilsName { public static string GetPlayerColor(PlayerControl p) => "p"; }
    public static class UtilsNotifyRoles { public static void NotifyRoles(bool OnlyMeName = false) { } }
    public static class Ext
    {
        public static bool IsAlive(this PlayerControl p) => p?.Alive == true;
        public static void MarkDirtySettings(this PlayerControl p) { } public static void SyncSettings(this PlayerControl p) { }
        public static void RpcResetAbilityCooldown(this PlayerControl p) { } public static void RpcSetPet(this PlayerControl p, string s) { }
        public static void RpcMurderPlayerV2(this PlayerControl p, PlayerControl t) { } public static string GetLogPlayerName(this PlayerData d) => "p";
    }
}
namespace TownOfHost.Modules { internal static class ClientMode { internal static bool Active; } }
namespace TownOfHost.Patches
{
    public static class PetActionManager { public static bool AutoGrantPetEnabled; public static void Register(byte id, Action a) { } public static void Unregister(byte id) { } }
}
namespace TownOfHost.Roles.Core.Interfaces { }
namespace TownOfHost.Roles.Core
{
    public enum From { SuperNewRoles }
    public class SimpleRoleInfo
    {
        public Action Setup; public string RoleColorCode = "#fff";
        public static SimpleRoleInfo Create(Type t, Func<PlayerControl, RoleBase> f, CustomRoles r, Func<RoleTypes> b, CustomRoleTypes c, int id, Action setup, string alias, string color, (int, int) sort, From from) => new() { Setup = setup };
    }
    public class MurderInfo { public PlayerControl AttemptKiller; public bool DoKill = true; }
    public class Sender : IDisposable { public MessageWriter Writer = new(); public SendOption Option; public void Dispose() => RoleBase.Sent.Add(this); }
    public class RoleBase
    {
        public static List<Sender> Sent = new(); public PlayerControl Player;
        public RoleBase(SimpleRoleInfo i, PlayerControl p) { Player = p; }
        protected Sender CreateSender(SendOption option = SendOption.None) => new() { Option = option };
        public bool Is(PlayerControl p) => p == Player;
        public virtual bool CanClickUseVentButton => true;
        public virtual void Add() { } public virtual void OnDestroy() { } public virtual void ApplyGameOptions(IGameOptions o) { }
        public virtual bool OnEnterVent(PlayerPhysics p, int id) => true; public virtual void OnFixedUpdate(PlayerControl p) { }
        public virtual bool OnCheckMurderAsTarget(MurderInfo i) => true; public virtual void OnStartMeeting() { } public virtual void AfterMeetingTasks() { }
        public virtual string GetLowerText(PlayerControl a, PlayerControl b = null, bool isForMeeting = false, bool isForHud = false) => "";
        public virtual string GetProgressText(bool comms = false, bool GameLog = false) => ""; public virtual void ReceiveRPC(MessageReader r) { }
    }
}
