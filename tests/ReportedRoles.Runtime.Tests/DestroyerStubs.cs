using UnityEngine;

// Destroyer.cs (本物) を動かすための、Unity とゲームの代わり
namespace AmongUs.GameOptions { public enum FloatOptionNames { PlayerSpeedMod } }
namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public static Vector3 one => new(1, 1, 1); public static Vector3 operator *(Vector3 a, float s) => new(a.x * s, a.y * s, a.z * s); }
    public struct Rect { public Rect(float x, float y, float w, float h) { } }
    public class Object { public static void Destroy(object o) { } }
    public class ObjectTransform { public Vector3 position, localScale; }
    public class GameObject : Object { public ObjectTransform transform = new(); public int layer; public GameObject(string name) { } public T AddComponent<T>() where T : new() => new(); }
    public class SpriteRenderer { public Sprite sprite; }
    public class Texture2D { public Texture2D(int w, int h) { } public void SetPixels(Color[] c) { } public void Apply() { } }
    public class Sprite { public static Sprite Create(Texture2D t, Rect r, Vector2 p, float u) => new(); }
    public static class ColorUtility { public static string ToHtmlStringRGB(Color c) => "ffffff"; }
}
public static class Palette { public static Color[] PlayerColors = new Color[18]; }
namespace TownOfHost
{
    public class FloatValueRule
    {
        public float MinValue, MaxValue, Step;
        public FloatValueRule(float min, float max, float step) { MinValue = min; MaxValue = max; Step = step; }
        public virtual int RepeatIndex(int value) => value;
    }
    public class RealOptions { public float GetFloat(AmongUs.GameOptions.FloatOptionNames name) => 1f; }
    public class OverrideKilldistance { public static OverrideKilldistance Create(TownOfHost.Roles.Core.SimpleRoleInfo i, int offset) => new(); }
    public static class ReportDeadBodyPatch { public static Dictionary<byte, bool> IgnoreBodyids = new(); }
    public static class UtilsOption { public static void MarkEveryoneDirtySettings() { } }
    public static class DestroyerExt
    {
        public static Action OnMurder;
        public static void RpcMurderPlayerV2(this PlayerControl p, PlayerControl t) { t.Alive = false; OnMurder?.Invoke(); }
        public static void RpcSetColor(this PlayerControl p, byte c) { }
        public static void RawSetColor(this PlayerControl p, int c) { }
        public static void RpcSetHat(this PlayerControl p, string s) { }
        public static void RpcSetSkin(this PlayerControl p, string s) { }
        public static void RpcSetVisor(this PlayerControl p, string s) { }
        public static void RpcSetPet(this PlayerControl p, string s) { }
    }
}
