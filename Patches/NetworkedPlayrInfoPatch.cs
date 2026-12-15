using HarmonyLib;

namespace TownOfHost.Patches;

[HarmonyPatch(typeof(NetworkedPlayerInfo), nameof(NetworkedPlayerInfo.Serialize))]
class GameDataSerializePatch
{
    public static int SerializeMessageCount;
    public static bool DontTouch;

    public static bool Prefix(NetworkedPlayerInfo __instance, ref bool __result, [HarmonyArgument(1)] bool initialState)
    {
        // ロビーのコマンド隠しの間は、全員への配りを本人と他の客で送り分ける (生成の時の書き出しは止めない)
        if (SerializeMessageCount == 0 && !initialState && TownOfHost.Modules.ChatShield.TrySplitBroadcast(__instance))
        {
            __instance.ClearDirtyBits();
            __result = false;
            return false;
        }
        if (AmongUsClient.Instance == null || !GameStates.InGame)
        {
            __result = true;
            return true;
        }
        if (DontTouch)
        {
            __instance.ClearDirtyBits();
            __result = false;
            return false;
        }
        if (SerializeMessageCount > 0)
        {
            __result = true;
            return true;
        }
        if (Options.CurrentGameMode != CustomGameMode.Standard || !GameStates.IsMeeting || GameStates.ExiledAnimate || AntiBlackout.IsCached)
        {
            return true;
        }

        __instance.ClearDirtyBits();
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(NetworkedPlayerInfo), nameof(NetworkedPlayerInfo.MarkDirty))]
class NetworkedPlayerInfoMarkDirtyPatch
{
    public static bool Prefix() => GameDataSerializePatch.DontTouch is false;
}