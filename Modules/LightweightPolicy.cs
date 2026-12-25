namespace TownOfHost.Modules;

/// <summary>軽くする処理の判定だけ (ゲーム本体に触らないので、テストからそのまま使える)</summary>
internal static class LightweightPolicy
{
    /// <summary>ほかの窓を見ている間のフレーム数</summary>
    public const int BackgroundFps = 30;

    /// <summary>フレーム数を落とすか。試合中と開始の秒読み中は落とさない</summary>
    public static bool ShouldCapFps(bool enabled, bool focused, bool inMatch, bool countDown)
        => enabled && !focused && !inMatch && !countDown;

    /// <summary>落とした後のフレーム数 (0以下は上限なし。もともと30以下ならそのまま)</summary>
    public static int CappedFps(int current) => current <= 0 || current > BackgroundFps ? BackgroundFps : current;

    /// <summary>待機スレッドを何本にするか。変えなくてよい時は -1</summary>
    public static int WorkerCount(int current, int want) => want <= 0 || current <= want ? -1 : want;
}

/// <summary>使っていないメモリを返す時を決める。止まっても困らない時 (試合の外) だけ</summary>
internal sealed class MemoryTrimSchedule
{
    const float BootDelay = 20f, AfterMatchDelay = 8f, BackgroundDelay = 30f;
    float dueAt = -1f, unfocusedSince = -1f;
    bool booted, wasInMatch, backgroundDone;

    /// <summary>毎フレーム呼ぶ。今返してよい時だけ true</summary>
    public bool Step(float now, bool focused, bool inMatch, bool countDown)
    {
        if (!booted && now > BootDelay && !inMatch) { booted = true; dueAt = now; }
        if (wasInMatch && !inMatch) dueAt = now + AfterMatchDelay;
        wasInMatch = inMatch;

        if (focused) { unfocusedSince = -1f; backgroundDone = false; }
        else
        {
            if (unfocusedSince < 0f) unfocusedSince = now;
            if (!backgroundDone && !inMatch && now - unfocusedSince > BackgroundDelay) { backgroundDone = true; dueAt = now; }
        }

        if (dueAt < 0f || now < dueAt) return false;
        dueAt = -1f;
        return !inMatch && !countDown;
    }
}
