using HarmonyLib;

using TownOfHost.Roles.Core;

using UnityEngine;



namespace TownOfHost.Patches

{

    [HarmonyPatch(typeof(ChatBubble), nameof(ChatBubble.SetName))]

    class ChatBubbleSetNamePatch

    {

        public static void Postfix(ChatBubble __instance, ref Color color)

        {

            color = Palette.White;

            // ロビーの名前の飾り (二つ名など) は色の付いた文字なので、外してから見る (付いた人の吹き出しがシステムメッセージの形になるのを防ぐ)
            var IsSystemMeg = TownOfHost.Modules.LobbyTitles.WithoutLobbyMarks(__instance.NameText.text).IsSystemMessage();

            if (GameStates.IsInGame)

            {

                if (!__instance.playerInfo._object) return;

                if (__instance.TextArea.text != string.Empty && __instance.TextArea.text.Length <= 0 && Utils.IsRestriction()) //投票通知ではないなら

                {

                    if (__instance.playerInfo._object.PlayerId == PlayerControl.LocalPlayer.PlayerId)

                    {

                        var role = PlayerControl.LocalPlayer.GetMisidentify(out var missr) ? missr : PlayerControl.LocalPlayer.GetCustomRole();

                        color = UtilsRoleText.GetRoleColor(role);

                        if (PlayerControl.LocalPlayer.Is(CustomRoles.Amnesia))

                        {

                            color = PlayerControl.LocalPlayer.Is(CustomRoleTypes.Impostor) ? UtilsRoleText.GetRoleColor(CustomRoles.Impostor) : (PlayerControl.LocalPlayer.Is(CustomRoleTypes.Crewmate) ? UtilsRoleText.GetRoleColor(CustomRoles.Crewmate) : ModColors.NeutralGray);

                        }

                        __instance.NameText.text = Utils.ColorString(UtilsRoleText.GetRoleColor(role), PlayerControl.LocalPlayer.Data.GetLogPlayerName());

                        return;

                    }

                    __instance.NameText.text = __instance.playerInfo.GetLogPlayerName().RemoveColorTags().ApplyNameColorData(PlayerControl.LocalPlayer, __instance.playerInfo._object, true);

                    return;

                }

            }

            if (IsSystemMeg)

            {

                __instance.SetLeft();

                __instance.SetCosmetics(__instance.playerInfo);

            }

            else if (__instance.TextArea.text != string.Empty)//投票通知じゃない

            {

                __instance.NameText.text = __instance.playerInfo.GetLogPlayerName().RemoveColorTags().ApplyNameColorData(PlayerControl.LocalPlayer, __instance.playerInfo._object, true);

            }

        }

    }

}

