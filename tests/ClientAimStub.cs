// 狙いの代役。本物 (Modules/ClientMode/ClientAim.cs) は Unity の入力と通信を使うので、決めた向きを返すだけにする
using UnityEngine;

namespace TownOfHost.Modules
{
    internal static class ClientAim
    {
        public static float? Angle, Local;
        public static int Wants;
        public static AimStyle Style;
        internal static void Want(PlayerControl player, AimStyle style, System.Action press = null) { Wants++; Style = style; }
        internal static bool TryGet(PlayerControl player, out Vector2 direction) { direction = Direction(Angle ?? 0); return Angle != null; }
        internal static bool TryLocal(out float degrees) { degrees = Local ?? 0; return Local != null; }
        internal static Vector2 Direction(float degrees) => new(System.MathF.Cos(degrees * System.MathF.PI / 180f), System.MathF.Sin(degrees * System.MathF.PI / 180f));
        internal static float Degrees(Vector2 direction) => System.MathF.Atan2(direction.y, direction.x) * 180f / System.MathF.PI;
        public static void Clear() { Angle = Local = null; Wants = 0; Style = AimStyle.None; }
    }
}
