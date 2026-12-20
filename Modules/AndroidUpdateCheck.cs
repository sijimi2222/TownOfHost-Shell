#if SHELL_ANDROID
using System;
using HarmonyLib;
using UnityEngine.Networking;

namespace TownOfHost.Modules;

// Android 版の更新の確認 (2026-12-20)。PC 版の ModUpdater.CheckRelease は Android では何もしないので、ここで確認する。
// GitHub の最新の Release を1回だけ見て、今より新しい版でランチャーの APK が載っていれば「アップデート」ボタンを出す。
// 画面を止めないよう UnityWebRequest で裏で取り、毎フレームの LateUpdate で結果を見る (許可制の確認と同じやり方)。
// 送るのは User-Agent だけ。失敗したときはボタンを出さないだけで、何も止めない。
// クラスにも [HarmonyPatch] が無いと、PatchAll がメソッドのパッチを拾わない
[HarmonyPatch]
internal static class AndroidUpdateCheck
{
    const string LatestUrl = "https://api.github.com/repos/sijimi2222/TownOfHost-Shell/releases/latest";
    const float TimeoutSeconds = 20f;

    enum State { NotStarted, Checking, Done }
    static State state = State.NotStarted;
    static UnityWebRequest request;
    static float startedAt;

    [HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate)), HarmonyPostfix]
    static void LateUpdatePostfix()
    {
        if (state == State.Done) return;
        if (state == State.NotStarted)
        {
            Start();
            return;
        }
        Poll();
    }

    static void Start()
    {
        state = State.Checking;
        try
        {
            request = UnityWebRequest.Get(LatestUrl);
            request.SetRequestHeader("User-Agent", "TownOfHost-Shell Updater");
            request.SetRequestHeader("Accept", "application/vnd.github+json");
            request.timeout = (int)TimeoutSeconds;
            request.SendWebRequest();
            startedAt = UnityEngine.Time.realtimeSinceStartup;
        }
        catch (Exception ex)
        {
            Finish();
            Logger.Warn($"更新を確認できません : {ex.GetType().Name}", "AndroidUpdateCheck");
        }
    }

    static void Poll()
    {
        if (request == null) { Finish(); return; }
        if (!request.isDone)
        {
            if (UnityEngine.Time.realtimeSinceStartup - startedAt < TimeoutSeconds + 5f) return;
            try { request.Abort(); } catch { }
            Finish();
            Logger.Warn("更新の確認が時間切れになりました", "AndroidUpdateCheck");
            return;
        }
        try
        {
            if (request.isNetworkError || request.isHttpError || request.responseCode != 200)
            {
                Logger.Warn($"更新を確認できません : {request.responseCode}", "AndroidUpdateCheck");
                return;
            }
            if (!ShellReleaseMetadata.TryRead(request.downloadHandler.text, "Android", out var latest))
            {
                Logger.Warn("最新の Release に Android 版の APK がありません", "AndroidUpdateCheck");
                return;
            }
            ModUpdater.latestVersion = latest.Version;
            ModUpdater.latestTitle = latest.Title;
            ModUpdater.downloadUrl = latest.DownloadUrl;
            bool forceUpdate = latest.Body.Contains("IsforceUpdate");
            ModUpdater.hasUpdate = latest.Version.CompareTo(Main.ShellVersion) > 0
                || (forceUpdate && latest.Version.CompareTo(Main.ShellVersion) != 0);
            ModUpdater.isChecked = true;
            ModUpdater.isBroken = false;
            ModUpdater.ApplyReleaseBody(latest.Body);
            Logger.Info($"最新の版 : {latest.Version} (今の版 {Main.ShellVersion}) 更新 : {ModUpdater.hasUpdate}", "AndroidUpdateCheck");
            ShowButtons();
        }
        catch (Exception ex)
        {
            Logger.Warn($"更新の確認の結果を読めません : {ex.GetType().Name}", "AndroidUpdateCheck");
        }
        finally
        {
            Finish();
        }
    }

    // メインメニューを開いている間に結果が出たとき。メニューを開き直したときは ModUpdater.StartPostfix が同じ値で出し直す
    static void ShowButtons()
    {
        if (!ModUpdater.hasUpdate) return;
        try
        {
            var update = MainMenuManagerPatch.UpdateButton;
            if (update?.Button != null)
            {
                update.Button.gameObject.SetActive(true);
                update.Label.text = $"{Translator.GetString("updateButton")}\n{ModUpdater.latestTitle}";
            }
            MainMenuManagerPatch.UpdateButton2?.Button?.gameObject.SetActive(true);
        }
        catch (Exception ex)
        {
            Logger.Warn($"アップデートボタンを出せません : {ex.GetType().Name}", "AndroidUpdateCheck");
        }
    }

    static void Finish()
    {
        try { request?.Dispose(); } catch { }
        request = null;
        state = State.Done;
    }
}
#endif
