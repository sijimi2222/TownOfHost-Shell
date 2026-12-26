using UnityEngine;

namespace TownOfHost.Modules.Island;

// 温泉街ステージのサボの決まりだけ (tests/Island.Tests で確かめる)。
// 「源泉があふれる」はスケルドのリアクター、落盤は酸素の通信をそのまま使い、見た目と結果だけを変える。
internal static class IslandRules
{
    internal const float TideSeconds = 120f;
    internal const float CollapseSeconds = 60f;
    internal const float WaterSpeed = 0.6f;      // 体の3分の1より深い水の中を歩く速さ (倍)
    internal const float UnderBlackout = 0.6f;   // 停電中、地下はさらに見えにくい (倍)
    internal const float BodyHeight = 1.05f;     // 立っている人の高さ
    internal const float SlowDepth = BodyHeight / 3f; // ここまで浸かったら遅くなる
    internal const float DeepLevel = 1f;         // 水面がこれより上なら、人も水の中に見える
    private const float WaterStart = 0.03f, WaterEnd = 1.35f;

    /// <summary>水面の高さ (0 = 水なし)。始めは低い所の水たまりだけで、つながって床が全部かくれ、最後は背より深くなる</summary>
    internal static float WaterLevel(float countdown)
    {
        float t = 1f - Mathf.Clamp01(countdown / TideSeconds);
        return WaterStart + (WaterEnd - WaterStart) * t * (0.75f + 0.25f * t);
    }

    /// <summary>落盤でふさがる入口。console は岩の番号 (0 と 1)、open は開いたままの入口</summary>
    internal static int BlockedEntrance(int console, int open) => (open + 1 + console) % IslandMap.Entrances.Length;

    /// <summary>この入口を岩がふさいでいるか。cleared は岩ごとの、どかし終わったか</summary>
    internal static bool IsBlocked(int entrance, int open, bool cleared0, bool cleared1)
        => entrance == BlockedEntrance(0, open) && !cleared0 || entrance == BlockedEntrance(1, open) && !cleared1;

    /// <summary>
    /// マップ選びの絵の、使う範囲と細かさ。元の絵と同じ大きさ (width × height) で出るようにする。
    /// fill なら枠いっぱいになるよう真ん中を切り抜き、そうでなければ全体が枠に収まるようにする
    /// </summary>
    internal static (Rect Area, float Pixels) Fit(int imageWidth, int imageHeight, float width, float height, bool fill)
    {
        float across = imageWidth / width, down = imageHeight / height;
        if (!fill) return (new Rect(0f, 0f, imageWidth, imageHeight), across > down ? across : down);
        float pixels = across < down ? across : down, w = width * pixels, h = height * pixels;
        return (new Rect((imageWidth - w) / 2f, (imageHeight - h) / 2f, w, h), pixels);
    }

    /// <summary>サボの残り時間が終わったか。使っていない時は大きい数か NaN が入っている</summary>
    internal static bool TimeUp(float countdown) => !float.IsNaN(countdown) && countdown <= 0f;
}
