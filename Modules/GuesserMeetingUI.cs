using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using TownOfHost.Roles.AddOns.Common;
using TownOfHost.Roles.AddOns.Impostor;
using TownOfHost.Roles.AddOns.Neutral;
using TownOfHost.Roles.Core;
using static TownOfHost.Translator;
using Object = UnityEngine.Object;

namespace TownOfHost.Modules;

// MODを入れているゲッサー向けの、会議画面から撃てる画面。
// EHR (Endless Host Roles) の GuessManager の会議画面UIを参考にした。
// 撃つ処理そのものは今までのチャットコマンド「/cmd /bt 番号 役職」と同じものをホストで動かす
// (ホストは直接、ほかの人はホストにだけ届く RequestCommandProcessing で送る)ので、判定や回数制限は変わらない。
[HarmonyPatch]
public static class GuesserMeetingUI
{
    private const int PerPage = 40;
    private const int Columns = 5;
    private static readonly CustomRoleTypes[] Tabs = [CustomRoleTypes.Crewmate, CustomRoleTypes.Impostor, CustomRoleTypes.Madmate, CustomRoleTypes.Neutral];

    private static GameObject panel;
    private static readonly List<GameObject> targetButtons = new();
    private static readonly Dictionary<CustomRoleTypes, List<GameObject>> roleButtons = new();
    private static readonly Dictionary<CustomRoleTypes, SpriteRenderer> tabRenderers = new();
    private static SpriteRenderer prevPage, nextPage;
    private static CustomRoleTypes currentTab = CustomRoleTypes.Crewmate;
    private static int page = 1;
    private static Transform selectedRole;

    // ホストの GuessManager.GuesserMsg と同じ条件(ホストが改めて確かめるので、ここは見せるかどうかだけ)
    public static bool CanUseUI(PlayerControl pc)
    {
        if (pc == null || !pc.IsAlive() || !GameStates.IsInGame) return false;
        var role = pc.GetCustomRole();
        if (Guesser.IsBlockedTeller(role)) return false;
        return pc.Is(CustomRoles.Guesser)
            || pc.Is(CustomRoles.NiceGuesser)
            || pc.Is(CustomRoles.EvilGuesser)
            || pc.Is(CustomRoles.BetrayGuesser)
            || (pc.Is(CustomRoles.LastImpostor) && LastImpostor.giveguesser)
            || (pc.Is(CustomRoles.LastNeutral) && LastNeutral.GiveGuesser.GetBool())
            || (RoleAddAddons.GetRoleAddon(role, out var op, pc, subrole: CustomRoles.Guesser) && op.GiveGuesser.GetBool());
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start)), HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void MeetingStartPostfix(MeetingHud __instance)
    {
        try
        {
            ClosePanel(__instance);
            targetButtons.Clear();
            if (!CanUseUI(PlayerControl.LocalPlayer)) return;
            CreateTargetButtons(__instance);
        }
        catch (Exception ex)
        {
            Logger.Exception(ex, "GuesserMeetingUI");
        }
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Update)), HarmonyPostfix]
    private static void MeetingUpdatePostfix(MeetingHud __instance)
    {
        if (targetButtons.Count == 0) return;
        var canShoot = CanShootNow(__instance) && panel == null;
        foreach (var button in targetButtons)
        {
            if (button == null) continue;
            var pva = button.transform.parent?.GetComponent<PlayerVoteArea>();
            var target = pva == null ? null : PlayerCatch.GetPlayerById(pva.PlayerId);
            var show = canShoot && target != null && target.IsAlive();
            if (button.activeSelf != show) button.SetActive(show);
        }
        // 会議が結果発表に進んだら開いている画面を閉じる
        if (panel != null && !CanShootNow(__instance)) ClosePanel(__instance);
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.OnDestroy)), HarmonyPostfix]
    private static void MeetingDestroyPostfix()
    {
        panel = null;
        targetButtons.Clear();
        roleButtons.Clear();
        tabRenderers.Clear();
        prevPage = nextPage = null;
        selectedRole = null;
    }

    private static bool CanShootNow(MeetingHud meeting)
        => meeting != null
        && meeting.state is MeetingHud.MeetingStates.Discussion or MeetingHud.MeetingStates.NotVoted or MeetingHud.MeetingStates.Voted
        && CanUseUI(PlayerControl.LocalPlayer);

    private static void CreateTargetButtons(MeetingHud meeting)
    {
        var sprite = UtilsSprite.LoadSprite("TownOfHost.Resources.TOHhm.Label.GuessTarget.png", 150f);
        foreach (var pva in meeting.playerStates)
        {
            if (pva == null || pva.PlayerId == PlayerControl.LocalPlayer.PlayerId) continue;
            var template = pva.Buttons?.transform.Find("CancelButton");
            if (template == null) continue;
            var targetBox = Object.Instantiate(template.gameObject, pva.transform);
            targetBox.name = "GuesserShootButton";
            targetBox.transform.localPosition = new Vector3(-0.95f, 0.03f, -1.31f);
            var renderer = targetBox.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            var button = targetBox.GetComponent<PassiveButton>();
            button.OnClick.RemoveAllListeners();
            var targetId = pva.PlayerId;
            button.OnClick.AddListener(new Action(() => OpenPanel(meeting, targetId)));
            targetButtons.Add(targetBox);
        }
    }

    private static void OpenPanel(MeetingHud meeting, byte targetId)
    {
        if (panel != null || !CanShootNow(meeting)) return;
        var target = PlayerCatch.GetPlayerById(targetId);
        if (target == null || !target.IsAlive()) return;
        try
        {
            page = 1;
            selectedRole = null;
            roleButtons.Clear();
            tabRenderers.Clear();
            foreach (var pva in meeting.playerStates) if (pva != null) pva.gameObject.SetActive(false);

            var phone = GameObject.Find("PhoneUI");
            var container = phone != null ? Object.Instantiate(phone.transform, meeting.transform) : new GameObject("GuesserPanel").transform;
            if (phone == null) container.SetParent(meeting.transform);
            container.localPosition = new Vector3(0, 0, -200f);
            panel = container.gameObject;

            var firstPva = meeting.playerStates[0];
            var buttonTemplate = firstPva.transform.Find("votePlayerBase");
            var maskTemplate = firstPva.transform.Find("MaskArea");
            var smallTemplate = firstPva.Buttons.transform.Find("CancelButton");

            // 閉じるボタン
            var exitParent = new GameObject("GuesserExit").transform;
            exitParent.SetParent(container);
            var exit = Object.Instantiate(buttonTemplate, exitParent);
            exit.Find("ControllerHighlight")?.gameObject.SetActive(false);
            var exitMask = Object.Instantiate(maskTemplate, exitParent);
            exitMask.localScale = new Vector3(2.88f, 0.8f, 1f);
            exitMask.localPosition = new Vector3(0f, 0f, 1f);
            exit.GetComponent<SpriteRenderer>().sprite = smallTemplate.GetComponent<SpriteRenderer>().sprite;
            exitParent.localPosition = new Vector3(3.88f, 2.12f, -200f);
            exitParent.localScale = new Vector3(0.22f, 0.9f, 1f);
            exitParent.SetAsFirstSibling();
            SetOnClick(exit, () => ClosePanel(meeting));

            // 対象の名前
            var title = MakeLabel(firstPva, container);
            title.text = $"{target.Data.PlayerName} の役職は？";
            title.color = Color.white;
            title.transform.localPosition = new Vector3(0f, 2.75f, -200f);

            // 陣営のタブ
            var tabIndex = 0;
            foreach (var type in Tabs)
            {
                var tabParent = new GameObject("GuesserTab").transform;
                tabParent.SetParent(container);
                var tab = Object.Instantiate(buttonTemplate, tabParent);
                tab.Find("ControllerHighlight")?.gameObject.SetActive(false);
                Object.Instantiate(maskTemplate, tabParent);
                tabParent.localPosition = new Vector3(-2.6f + tabIndex++ * 1.75f, 2.225f, -200f);
                tabParent.localScale = new Vector3(0.55f, 0.55f, 1f);
                var label = MakeLabel(firstPva, tab);
                label.text = GetString(type.ToString());
                label.color = type switch
                {
                    CustomRoleTypes.Crewmate => new Color32(140, 255, 255, 255),
                    CustomRoleTypes.Impostor => new Color32(255, 25, 25, 255),
                    CustomRoleTypes.Madmate => new Color32(255, 130, 30, 255),
                    _ => new Color32(255, 171, 27, 255),
                };
                tabRenderers[type] = tab.GetComponent<SpriteRenderer>();
                var t = type;
                SetOnClick(tab, () => { currentTab = t; page = 1; Refresh(); });
            }

            prevPage = MakePageButton(firstPva, container, buttonTemplate, maskTemplate, false);
            nextPage = MakePageButton(firstPva, container, buttonTemplate, maskTemplate, true);

            // 役職のボタン
            var counts = new Dictionary<CustomRoleTypes, int>();
            foreach (var role in GetGuessableRoles())
            {
                var type = role.GetCustomRoleTypes();
                if (!Tabs.Contains(type)) continue;
                counts.TryGetValue(type, out var n);
                counts[type] = n + 1;
                var slot = n % PerPage;

                var parent = new GameObject("GuesserRole").transform;
                parent.SetParent(container);
                var button = Object.Instantiate(buttonTemplate, parent);
                button.Find("ControllerHighlight")?.gameObject.SetActive(false);
                Object.Instantiate(maskTemplate, parent);
                parent.localPosition = new Vector3(-3.47f + 1.75f * (slot % Columns), 1.5f - 0.45f * (slot / Columns), -200f);
                parent.localScale = new Vector3(0.55f, 0.55f, 1f);
                var label = MakeLabel(firstPva, button);
                label.text = UtilsRoleText.GetRoleName(role);
                label.color = UtilsRoleText.GetRoleColor(role);

                if (!roleButtons.TryGetValue(type, out var list)) roleButtons[type] = list = new();
                list.Add(parent.gameObject);

                var r = role;
                var b = button;
                SetOnClick(button, () => OnRoleClick(meeting, targetId, r, b));
            }

            container.localScale *= 0.75f;
            // 自分の陣営と同じタブは当てにくいので、はじめは別の陣営を開く
            currentTab = PlayerControl.LocalPlayer.GetCustomRole().GetCustomRoleTypes() is CustomRoleTypes.Crewmate ? CustomRoleTypes.Impostor : CustomRoleTypes.Crewmate;
            Refresh();
        }
        catch (Exception ex)
        {
            Logger.Exception(ex, "GuesserMeetingUI");
            ClosePanel(meeting);
        }
    }

    private static void OnRoleClick(MeetingHud meeting, byte targetId, CustomRoles role, Transform button)
    {
        // 1回目で選択、同じボタンをもう一度押したら撃つ(押し間違い防止。EHRと同じ)
        if (selectedRole != button)
        {
            selectedRole = button;
            foreach (var list in roleButtons.Values)
                foreach (var go in list)
                {
                    if (go == null) continue;
                    var sr = go.GetComponentInChildren<SpriteRenderer>();
                    if (sr != null) sr.color = go.transform == button.parent ? new Color(1f, 0.85f, 0.3f) : Color.white;
                }
            return;
        }
        if (!CanShootNow(meeting)) { ClosePanel(meeting); return; }

        var text = $"/cmd /bt {targetId} {GetCommandRoleName(role)}";
        Logger.Info($"ゲッサー画面: {targetId} => {role}", "GuesserMeetingUI");
        ClosePanel(meeting);
        if (AmongUsClient.Instance.AmHost) GuessManager.GuesserMsg(PlayerControl.LocalPlayer, text);
        else ChatCommands.RequestCommandProcessingFromHost(text);
    }

    // ホストのチャットコマンドが同じ役職に読めるように、表示名で読めない役職は内部名で送る
    private static string GetCommandRoleName(CustomRoles role)
    {
        var name = GuessManager.ChangeNormal2Vanilla(role);
        if (UtilsRoleInfo.GetRoleByInputName(name, out var parsed, true) && parsed == role) return name;
        return role.ToString();
    }

    private static IEnumerable<CustomRoles> GetGuessableRoles()
    {
        yield return CustomRoles.Crewmate;
        yield return CustomRoles.Impostor;
        foreach (var role in CustomRolesHelper.AllStandardRoles)
        {
            if (role is CustomRoles.Crewmate or CustomRoles.Impostor or CustomRoles.GM) continue;
            if (role.IsSubRole() || !role.IsEnable()) continue;
            yield return role;
        }
    }

    private static void Refresh()
    {
        foreach (var (type, sr) in tabRenderers)
            if (sr != null) sr.color = type == currentTab ? Color.white : new Color(0.45f, 0.45f, 0.45f);

        var count = roleButtons.TryGetValue(currentTab, out var current) ? current.Count : 0;
        var maxPage = Math.Max(1, (count + PerPage - 1) / PerPage);
        page = Math.Clamp(page, 1, maxPage);
        foreach (var (type, list) in roleButtons)
            for (var i = 0; i < list.Count; i++)
                if (list[i] != null) list[i].SetActive(type == currentTab && i / PerPage == page - 1);

        if (prevPage != null) prevPage.transform.parent.gameObject.SetActive(page > 1);
        if (nextPage != null) nextPage.transform.parent.gameObject.SetActive(page < maxPage);
    }

    private static SpriteRenderer MakePageButton(PlayerVoteArea pva, Transform container, Transform buttonTemplate, Transform maskTemplate, bool isNext)
    {
        var parent = new GameObject(isNext ? "GuesserNext" : "GuesserPrev").transform;
        parent.SetParent(container);
        var button = Object.Instantiate(buttonTemplate, parent);
        button.Find("ControllerHighlight")?.gameObject.SetActive(false);
        Object.Instantiate(maskTemplate, parent);
        parent.localPosition = isNext ? new Vector3(3.535f, -2.2f, -200f) : new Vector3(-3.475f, -2.2f, -200f);
        parent.localScale = new Vector3(0.55f, 0.55f, 1f);
        var label = MakeLabel(pva, button);
        label.text = isNext ? "次へ ▶" : "◀ 前へ";
        label.color = Color.white;
        SetOnClick(button, () => { page += isNext ? 1 : -1; Refresh(); });
        return button.GetComponent<SpriteRenderer>();
    }

    private static TextMeshPro MakeLabel(PlayerVoteArea pva, Transform parent)
    {
        var label = Object.Instantiate(pva.NameText, parent);
        // 名前の下に付いている役職表示などの子は要らない
        for (var i = label.transform.childCount - 1; i >= 0; i--)
            Object.Destroy(label.transform.GetChild(i).gameObject);
        label.enabled = true;
        label.gameObject.SetActive(true);
        label.alignment = TextAlignmentOptions.Center;
        label.transform.localPosition = new Vector3(0f, 0f, label.transform.localPosition.z);
        label.transform.localScale *= 1.6f;
        label.autoSizeTextContainer = true;
        return label;
    }

    private static void SetOnClick(Transform button, Action action)
    {
        var passive = button.GetComponent<PassiveButton>();
        if (passive == null) return;
        passive.OnClick.RemoveAllListeners();
        passive.OnClick.AddListener(action);
    }

    private static void ClosePanel(MeetingHud meeting)
    {
        var wasOpen = panel != null;
        if (wasOpen) Object.Destroy(panel);
        panel = null;
        roleButtons.Clear();
        tabRenderers.Clear();
        prevPage = nextPage = null;
        selectedRole = null;
        // 開いていた時だけ、隠した会議の札を戻す
        if (wasOpen && meeting?.playerStates != null)
            foreach (var pva in meeting.playerStates) if (pva != null) pva.gameObject.SetActive(true);
    }
}
