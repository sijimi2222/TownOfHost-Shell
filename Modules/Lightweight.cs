#if !SHELL_ANDROID
using System;
using System.Runtime.InteropServices;
using HarmonyLib;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

namespace TownOfHost.Modules;

// CPU とメモリを軽くする (Windows だけ)。考え方は TOH-L (haru03741-glitch/TownOfHost_L、GPL-3.0) の
// BackgroundFps・MemoryTrim・UnityAllocatorSetup を参考にした。
// ・待機スレッド: Unity は CPU のコアの数だけ作業用スレッドを立てて待たせ続ける (16コアで15本)。2026-12-25 の実測で、
//   ゲーム全体の CPU の約4割がこの15本だった。TOH-L は起動の設定ファイルを差し替えて減らしているが、
//   ここでは Unity の JobsUtility で実行中に減らす (ゲームのファイルには触らない)
// ・ほかの窓を見ている間、メニューとロビーだけ 30fps にする (試合中は変えない)
// ・ロビーに戻った時などに、使っていないメモリを Windows へ返す
[HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
internal static class Lightweight
{
    const string Tag = "Lightweight";

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr process);

    static readonly MemoryTrimSchedule trim = new();
    static bool workersDone, failed, capped;
    static int savedFps, savedVSync;

    static void Postfix()
    {
        if (failed) return;
        try
        {
            if (!workersDone) { workersDone = true; LimitWorkers(); }

            bool enabled = Main.LightInBackground?.Value == true;
            bool focused = Application.isFocused;
            bool inMatch = GameStates.IsInGame || (AmongUsClient.Instance != null && AmongUsClient.Instance.IsGameStarted);
            // ほかの窓を見ている時だけ GameStartManager を見に行く
            bool countDown = !focused && GameStates.IsCountDown;

            UpdateFps(LightweightPolicy.ShouldCapFps(enabled, focused, inMatch, countDown));
            if (trim.Step(Time.realtimeSinceStartup, focused, inMatch, countDown) && enabled && !GameStates.IsCountDown) TrimMemory();
        }
        catch (Exception e)
        {
            failed = true; // 軽くするだけの処理なので、失敗したら二度と動かさない
            Logger.Warn($"軽くする処理を止めました: {e.Message}", Tag);
        }
    }

    static void LimitWorkers()
    {
        try
        {
            int before = JobsUtility.JobWorkerCount;
            int want = LightweightPolicy.WorkerCount(before, Main.JobWorkerLimit?.Value ?? 0);
            if (want < 0) { Logger.Info($"待機スレッド {before} 本のまま", Tag); return; }
            // JobWorkerCount へ書くと Method not found になる (範囲外の時のエラー文を作る命令が今の環境に無い。2026-12-25 のログ)。
            // その中身と同じ命令を直接呼ぶ。範囲は上の WorkerCount で守っている
            JobsUtility.SetJobQueueMaximumActiveThreadCount(want);
            Logger.Info($"待機スレッド {before} 本 → {JobsUtility.JobWorkerCount} 本", Tag);
        }
        catch (Exception e) { Logger.Warn($"待機スレッドを減らせませんでした: {e.Message}", Tag); }
    }

    static void UpdateFps(bool want)
    {
        if (want == capped) return;
        if (want)
        {
            savedFps = Application.targetFrameRate;
            savedVSync = QualitySettings.vSyncCount;
            // 垂直同期が入っていると targetFrameRate が効かないので、その間だけ切る
            if (savedVSync != 0) QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = LightweightPolicy.CappedFps(savedFps);
        }
        else
        {
            Application.targetFrameRate = savedFps;
            if (savedVSync != 0) QualitySettings.vSyncCount = savedVSync;
        }
        capped = want;
    }

    static void TrimMemory()
    {
        GC.Collect(2, GCCollectionMode.Optimized, false);
        EmptyWorkingSet(GetCurrentProcess());
        Logger.Info("使っていないメモリを Windows へ返しました", Tag);
    }
}
#endif
