using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TownOfHost.Modules;

// その場で足踏みさせる (クライアントモードだけ)。賢者ステップで使う。
// 歩く速さを与えながら位置を戻し続けると、進まずに歩く動きだけが出る。各自の画面で全員分を動かす。
// 考え方は SuperNewRoles (GPL-3.0) の WiseManAbility を参考にした。
internal static class StepInPlace
{
    private const float WalkSpeed = 1f; // 歩く動きが出る速さ。向きの判定にも使われる
    private const float Grace = 1f;     // 終わりの知らせが遅れても、これ以上は止めておかない

    private sealed record Step(PlayerControl Player, Vector2 At, float Velocity, float Until);
    private static readonly Dictionary<byte, Step> steps = new();

    /// <summary>今向いている方へ足踏みを始める</summary>
    internal static void Start(PlayerControl player, Vector2 at, float seconds)
        => steps[player.PlayerId] = new(player, at, player.cosmetics.FlipX ? -WalkSpeed : WalkSpeed, Time.time + seconds + Grace);

    internal static void Stop(byte playerId)
    {
        // 与えた速さを残すと、その後に滑ってしまう
        if (steps.Remove(playerId, out var step) && step.Player != null) step.Player.MyPhysics.body.velocity = Vector2.zero;
    }

    internal static bool Holds(byte playerId) => steps.ContainsKey(playerId);

    internal static void Hold(PlayerPhysics physics)
    {
        if (steps.Count == 0) return;
        var player = physics.myPlayer;
        if (player == null || !steps.TryGetValue(player.PlayerId, out var step)) return;
        // 前の試合の同じ番号の人の分は、使わずに捨てる
        if (step.Player != player) { steps.Remove(player.PlayerId); return; }
        if (Time.time > step.Until || !player.IsAlive() || !GameStates.IsInTask || GameStates.IsMeeting)
        {
            Stop(player.PlayerId);
            return;
        }
        physics.body.velocity = new Vector2(step.Velocity, 0f);
        player.transform.position = new Vector3(step.At.x, step.At.y, player.transform.position.z);
    }

    // 歩く動きは、この中で今の速さを見て決まる。前後の両方で入れて、位置の同期に消されないようにする
    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.FixedUpdate))]
    private static class PhysicsPatch
    {
        public static void Prefix(PlayerPhysics __instance) => Hold(__instance);
        public static void Postfix(PlayerPhysics __instance) => Hold(__instance);
    }
}
