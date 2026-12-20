#if SHELL_ANDROID
using System;
using System.Text.Json;
using HarmonyLib;
using InnerNet;
using UnityEngine.Networking;
#endif

namespace TownOfHost.Modules;

// PC版とAndroid版の両方から呼べる入口。PC版では使われない (Main.IsAndroid() が偽) ので常に不許可を返す
internal static class AndroidHostGate
{
    internal static bool IsAllowed
#if SHELL_ANDROID
        => !AndroidHostPermission.Enabled || AndroidHostPermission.IsAllowed;
#else
        => false;
#endif
}

#if SHELL_ANDROID

// Android版のホスト許可制 (2026-12-20)。許可されたフレンドコードだけが部屋を立てられる (フリープレイは対象外)。
// 許可サーバー (tools/host-permission) に問い合わせ、「許可」と返ったときだけ通す。
// 未ログイン・確認中・通信の失敗・想定外の応答はすべて不許可として扱う。
// ・部屋作成の確定ボタン (CreateGameOptions.Confirm) で止める
// ・それでもホストになった場合 (作成の別経路・ホストの引き継ぎ) は部屋から抜ける
// クラスにも [HarmonyPatch] が無いと、PatchAll がメソッドのパッチを拾わない
[HarmonyPatch]
internal static class AndroidHostPermission
{
    // 許可制は保留中 (2026-12-20 ユーザー指示「制限のやつは保留(削除はしないで) 普通に誰でも部屋立てれるようにしていいよ」)。
    // false の間は誰でも部屋を立てられ、許可サーバーへの問い合わせもしない。再開するときは true に戻す
    internal static readonly bool Enabled = false;

    internal const string Endpoint = "https://toh-shell-host-permission.toh-shell.workers.dev/v1/host-permission";
    const float TimeoutSeconds = 20f;
    const float PermissionLifetimeSeconds = 60f;

    enum State { NotChecked, Checking, Allowed, Denied }
    static State state = State.NotChecked;
    static string checkedFriendCode = "";
    static UnityWebRequest request;
    static float startedAt;
    static float allowedUntil;

    static string lastFriendCodeIssue = "";
    static string CurrentFriendCode()
    {
        string issue;
        try
        {
            var eos = EOSManager.Instance;
            if (eos == null) issue = "EOSManager なし";
            else
            {
                var code = eos.FriendCode;
                if (!string.IsNullOrEmpty(code)) return code;
                issue = "フレンドコードが空";
            }
        }
        catch (Exception ex) { issue = ex.GetType().Name; }
        if (issue != lastFriendCodeIssue)
        {
            lastFriendCodeIssue = issue;
            Logger.Info($"フレンドコードを取れません : {issue}", "AndroidHostPermission");
        }
        return "";
    }

    internal static bool IsAllowed
    {
        get
        {
            Poll();
            var friendCode = CurrentFriendCode();
            return state == State.Allowed
                && friendCode != "" && friendCode == checkedFriendCode
                && UnityEngine.Time.realtimeSinceStartup < allowedUntil;
        }
    }

    static bool IsChecking
    {
        get
        {
            Poll();
            return state == State.Checking;
        }
    }

    internal static void StartCheck()
    {
        if (state == State.Checking) return;
        var friendCode = CurrentFriendCode();
        if (friendCode == "") return;
        if (state == State.Allowed && friendCode == checkedFriendCode
            && UnityEngine.Time.realtimeSinceStartup < allowedUntil) return;
        checkedFriendCode = friendCode;
        try
        {
            request = UnityWebRequest.Get(Endpoint);
            request.SetRequestHeader("User-Agent", "TownOfHost-Shell HostPermission");
            request.SetRequestHeader("X-Friend-Code", friendCode);
            request.timeout = (int)TimeoutSeconds;
            request.SendWebRequest();
            startedAt = UnityEngine.Time.realtimeSinceStartup;
            state = State.Checking;
            Logger.Info("ホストの許可を確認します", "AndroidHostPermission");
        }
        catch (Exception ex)
        {
            DisposeRequest();
            state = State.Denied;
            Logger.Warn($"ホストの許可を確認できません : {ex.GetType().Name}", "AndroidHostPermission");
        }
    }

    static void Poll()
    {
        if (state != State.Checking) return;
        if (request == null)
        {
            state = State.Denied;
            return;
        }
        var timedOut = !request.isDone;
        if (timedOut)
        {
            if (UnityEngine.Time.realtimeSinceStartup - startedAt < TimeoutSeconds + 5f) return;
            try { request.Abort(); } catch { }
        }
        var allowed = false;
        try
        {
            if (!timedOut && !request.isNetworkError && !request.isHttpError
                && request.responseCode == 200 && CurrentFriendCode() == checkedFriendCode)
            {
                using var document = JsonDocument.Parse(request.downloadHandler.text);
                allowed = document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("allowed", out var value)
                    && value.ValueKind == JsonValueKind.True;
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"ホストの許可の応答を読めません : {ex.GetType().Name}", "AndroidHostPermission");
        }
        DisposeRequest();
        allowedUntil = allowed ? UnityEngine.Time.realtimeSinceStartup + PermissionLifetimeSeconds : 0f;
        state = allowed ? State.Allowed : State.Denied;
        Logger.Info($"ホストの許可 : {(allowed ? "許可" : "不許可")}", "AndroidHostPermission");
        // 作成画面を開いたまま結果が出た場合に、「ゲーム作成」ボタンの表示を合わせる
        try { CreateGameOptionsUpdateServerText.Prefix(); } catch { }
    }

    static void DisposeRequest()
    {
        try { request?.Dispose(); } catch { }
        request = null;
    }

    static string BlockedMessage => IsChecking
        ? "ホストの許可を確認しています。少し待ってから、もう一度お試しください。"
        : CurrentFriendCode() == ""
            ? "Android版で部屋を立てるには、ログインしたうえで許可が必要です。"
            : "このアカウントは、Android版で部屋を立てる許可がありません。";

    static void ShowMessage(string text)
    {
        try { DestroyableSingleton<DisconnectPopup>.Instance.ShowCustom(text); }
        catch (Exception ex) { Logger.Warn($"お知らせを出せません : {ex.GetType().Name}", "AndroidHostPermission"); }
    }

    static bool IsHostingOnline(InnerNetClient client)
        => client != null && client.NetworkMode != NetworkModes.FreePlay;

    // ログイン・アカウント変更・許可の期限切れを検知して確認する
    [HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate)), HarmonyPostfix]
    static void LateUpdatePostfix()
    {
        if (!Enabled) return;
        var friendCode = CurrentFriendCode();
        if (friendCode != checkedFriendCode)
        {
            DisposeRequest();
            checkedFriendCode = "";
            allowedUntil = 0f;
            state = State.NotChecked;
        }

        Poll();
        if (friendCode == "") return;
        if (state == State.NotChecked || (state == State.Allowed && !IsAllowed))
            StartCheck();
    }

    [HarmonyPatch(typeof(CreateGameOptions), nameof(CreateGameOptions.Confirm)), HarmonyPrefix]
    static bool ConfirmPrefix()
    {
        if (!Enabled || IsAllowed) return true;
        var message = BlockedMessage;
        if (state != State.Checking) StartCheck();
        Logger.Info("許可がないので部屋の作成を止めました", "AndroidHostPermission");
        ShowMessage(message);
        return false;
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameCreated)), HarmonyPostfix]
    static void OnGameCreatedPostfix(AmongUsClient __instance) => LeaveIfNotAllowed(__instance, "作成");

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnBecomeHost)), HarmonyPostfix]
    static void OnBecomeHostPostfix(AmongUsClient __instance) => LeaveIfNotAllowed(__instance, "引き継ぎ");

    static void LeaveIfNotAllowed(AmongUsClient client, string reason)
    {
        if (!Enabled || !IsHostingOnline(client) || IsAllowed) return;
        var gameId = client.GameId;
        var message = BlockedMessage;
        Logger.Info($"許可がないのにホストになったので抜けます ({reason})", "AndroidHostPermission");
        _ = new LateTask(() =>
        {
            if (AmongUsClient.Instance == client && client.GameId == gameId
                && IsHostingOnline(client) && client.AmHost && !IsAllowed)
                client.ExitGame(DisconnectReasons.ExitGame);
        }, 0.1f, "AndroidHostPermissionLeave", true);
        _ = new LateTask(() => ShowMessage(message), 1.5f, "AndroidHostPermissionNotice", true);
    }
}
#endif
