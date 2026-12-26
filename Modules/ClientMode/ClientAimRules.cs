using System;

namespace TownOfHost.Modules;

/// <summary>狙っている間に、本人の画面に出す物。通信で番号を送るので、途中に足さず最後に足す</summary>
internal enum AimStyle : byte
{
    None,   // 狙いは読まない (ボタンだけ見る)
    Hidden, // 狙いは読むが、絵は役が自分で出す
    Guide,  // 短い線。能力のクールダウン中は出さない
    Scope,  // 長い線と照準
    Weapon, // Guide と同じ線を、いつも出す (武器の絵も狙う方へ向ける役)
}

// 狙いの決まりだけ (tests/ClientMode.Tests で確かめる)
internal static class ClientAimRules
{
    internal const float SendInterval = 0.15f;  // 向きを送る間隔。1秒に7回まで
    internal const float TurnStep = 2f;         // これより小さい動きは、止まってからまとめて送る
    internal const float SettleInterval = 0.3f;
    internal const float HoldSeconds = 1.5f;    // 指を離した後、狙いを覚えておく時間 (同じ指でボタンを押せるように)

    internal static ushort Pack(float degrees) => (ushort)(int)MathF.Floor((degrees % 360f + 360f) % 360f * 100f);
    internal static float Unpack(ushort value) => value % 36000 / 100f;

    /// <summary>2つの向きの差 (0〜180)</summary>
    internal static float Difference(float a, float b)
    {
        float d = MathF.Abs(a - b) % 360f;
        return d > 180f ? 360f - d : d;
    }

    /// <summary>画面の部品の大きさがボタンくらいか (画面の高さが 6)。広い物は見えない下敷きなので、触っても狙える</summary>
    internal static bool IsButtonSize(float width, float height) => width * height <= 4f;

    internal static bool ShouldSend(bool first, float sent, float now, float elapsed)
    {
        if (first) return true;
        float turned = Difference(sent, now);
        return turned >= TurnStep && elapsed >= SendInterval || turned >= 0.05f && elapsed >= SettleInterval;
    }

    /// <summary>指を離した後も、触っていた向きを使い続けるか。歩き出すまではずっと使う</summary>
    internal static bool Holds(float sinceTouch, bool walking) => sinceTouch < HoldSeconds || !walking;
}
