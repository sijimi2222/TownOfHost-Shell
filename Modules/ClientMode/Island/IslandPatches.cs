using HarmonyLib;
using UnityEngine;

namespace TownOfHost.Modules.Island;

// 温泉街ステージだけで動く、ゲーム側へのつなぎ込み。使っていない試合では、どれもすぐに抜ける。
[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.Start))]
internal static class IslandBuildPatch
{
    public static void Postfix() => IslandStage.TryBuild();
}

[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.CalculateLightRadius))]
internal static class IslandBlackoutPatch
{
    // 停電中、地下はさらに暗い (インポスターは変わらない)
    public static void Postfix([HarmonyArgument(0)] NetworkedPlayerInfo info, ref float __result)
    {
        if (!IslandStage.Active || info == null || info.IsDead || info.Object == null || info.Role == null || info.Role.IsImpostor) return;
        if (IslandMap.IsUnder(info.Object.GetTruePosition()) && Utils.IsActive(SystemTypes.Electrical)) __result *= IslandRules.UnderBlackout;
    }
}

[HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.FixedUpdate))]
internal static class IslandWaterSpeedPatch
{
    public static void Postfix(PlayerPhysics __instance)
    {
        if (!IslandStage.Active || !__instance.AmOwner || __instance.myPlayer == null || !IslandStage.InWater(__instance.myPlayer)) return;
        __instance.body.velocity *= IslandRules.WaterSpeed;
    }
}

[HarmonyPatch(typeof(MapBehaviour), nameof(MapBehaviour.Show))]
internal static class IslandMapPatch
{
    public static void Postfix(MapBehaviour __instance)
    {
        if (IslandStage.Active) IslandMapView.Open(__instance);
    }
}

[HarmonyPatch(typeof(TranslationController), nameof(TranslationController.GetString), typeof(SystemTypes))]
internal static class IslandRoomNamePatch
{
    public static void Postfix([HarmonyArgument(0)] SystemTypes room, ref string __result)
    {
        if (IslandStage.Active) __result = IslandStage.RoomName(room) ?? __result;
    }
}

[HarmonyPatch(typeof(ReactorTask), nameof(ReactorTask.AppendTaskText))]
internal static class IslandTideTextPatch
{
    public static bool Prefix([HarmonyArgument(0)] Il2CppSystem.Text.StringBuilder sb)
    {
        if (!IslandStage.Active) return true;
        sb.AppendLine(IslandStage.TideText());
        return false;
    }
}

[HarmonyPatch(typeof(NoOxyTask), nameof(NoOxyTask.AppendTaskText))]
internal static class IslandCollapseTextPatch
{
    public static bool Prefix([HarmonyArgument(0)] Il2CppSystem.Text.StringBuilder sb)
    {
        if (!IslandStage.Active) return true;
        sb.AppendLine(IslandStage.CollapseText());
        return false;
    }
}
