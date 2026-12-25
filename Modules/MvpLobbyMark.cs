using System;
using AmongUs.Data;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace TownOfHost.Modules;

/// <summary>
/// 前回の MVP の印(表彰式の付属・ホストのみが付け外しする)。
/// ・ロビーで MVP の人の名前の後ろに金色の「♛」を付ける(名前を書き換えるので MOD なしの人にも見える)
/// ・MOD 入りの画面では、♛ の代わりに王冠(👑)の絵を名前の横に出す
/// ・次の試合が始まる時に外す(モデレーターの名前表示と同じ所で外す)
/// 印は名前の「後ろ」に付ける。前に付くモデレーター表示・ホワイトリストの◎とぶつからないようにするため。
/// </summary>
public static class MvpLobbyMark
{
    public const string MarkText = " <#ffd700>♛</color>";

    private static bool strippedForStart;
    private static float nextRefreshAt;
    private static bool hostNameApplied;

    private static bool IsOn => MvpAnnouncer.Enabled?.GetBool() == true && MvpAnnouncer.LobbyMark?.GetBool() == true;

    /// <summary>名前から印・モデレーター表示・色などを除いた素の名前</summary>
    private static string Plain(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        name = SeasonPoints.StripMarks(LobbyTitles.Strip(name).Replace(MarkText, "")).RemoveHtmlTags();
        const string moderator = "モデレーター - ";
        if (name.StartsWith(moderator, StringComparison.Ordinal)) name = name.Substring(moderator.Length);
        return name.Replace("♛", "").Trim();
    }

    /// <summary>このプレイヤーが前回の MVP か(ホストの判定)</summary>
    public static bool IsMvp(PlayerControl pc)
    {
        if (!IsOn || pc == null || pc.Data == null || MvpAnnouncer.LastMvpId == byte.MaxValue) return false;
        if (pc.PlayerId != MvpAnnouncer.LastMvpId) return false;
        // 同じ番号に別の人が入った時は付けない
        var name = pc.PlayerId == PlayerControl.LocalPlayer?.PlayerId ? DataManager.player.Customization.Name : pc.Data.PlayerName;
        if (pc.PlayerId == PlayerControl.LocalPlayer?.PlayerId && Main.nickName != "") name = Main.nickName;
        return Plain(name) == Plain(MvpAnnouncer.LastMvpName);
    }

    /// <summary>ホスト自身の名前に足す印(Utils.ApplySuffix のロビー表示で使う)</summary>
    public static string SuffixForLocalHost()
        => !strippedForStart && GameStates.IsLobby && IsMvp(PlayerControl.LocalPlayer) ? MarkText : "";

    /// <summary>ロビーにいる間、0.5秒ごとに印を付け外しする(ホストのみ)</summary>
    private static void Refresh()
    {
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost || !GameStates.IsLobby || strippedForStart) return;
        if (Time.time < nextRefreshAt) return;
        nextRefreshAt = Time.time + 0.5f;

        foreach (var pc in PlayerCatch.AllPlayerControls)
        {
            if (pc == null || pc.Data == null || pc.name == "Player(Clone)") continue;
            if (pc.PlayerId == PlayerControl.LocalPlayer?.PlayerId)
            {
                // ホストの名前は ApplySuffix が作るので、印が変わった時だけ作り直してもらう
                bool want = IsMvp(pc);
                if (want != hostNameApplied)
                {
                    hostNameApplied = want;
                    Utils.ApplySuffix(null, force: true);
                }
                continue;
            }
            var current = pc.Data.PlayerName ?? "";
            bool has = current.Contains(MarkText);
            bool wantMark = IsMvp(pc);
            if (has == wantMark) continue;
            var target = wantMark ? current + MarkText : current.Replace(MarkText, "");
            pc.SetName(target);
            pc.RpcSetName(target);
        }
    }

    /// <summary>試合開始の前に印を外す(Moderator.StripModeratorDisplayNamesForGame の最初に呼ぶ)</summary>
    public static void StripForGame()
    {
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
        strippedForStart = true;
        hostNameApplied = false;
        foreach (var pc in PlayerCatch.AllPlayerControls)
        {
            if (pc == null || pc.Data == null || pc.name == "Player(Clone)") continue;
            var current = pc.Data.PlayerName ?? "";
            if (!current.Contains(MarkText)) continue;
            var target = current.Replace(MarkText, "");
            pc.SetName(target);
            pc.RpcSetName(target);
            if (Main.AllPlayerNames.ContainsKey(pc.PlayerId)) Main.AllPlayerNames[pc.PlayerId] = target;
        }
    }

    // ---------------- MOD 入りの画面: ♛ を王冠の絵に置き換える ----------------

    private const string CrownObjectName = "ShellMvpCrown";
    private static Sprite crownSprite;
    private static bool crownMade; // 王冠を1つも作っていない間は、毎回探さない

    /// <summary>ロビーの名前表示を作った直後に呼ぶ(FixedUpdate)。印があれば王冠の絵にする</summary>
    /// <param name="raw">印を外す前の名前 (名前は変わった時だけ書くので、今の文字には印が残っていない)</param>
    public static void DecorateLocal(PlayerControl pc, string raw)
    {
        try
        {
            var text = pc?.cosmetics?.nameText;
            if (text == null) return;
            bool mvp = raw.Contains(MarkText);
            if (mvp && text.text != null && text.text.Contains(MarkText)) text.text = text.text.Replace(MarkText, "");
            // ホスト自身の名前は ApplySuffix とは別に表示されるので、ホストの判定で付ける
            if (!mvp && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost && pc.PlayerId == PlayerControl.LocalPlayer?.PlayerId)
                mvp = !strippedForStart && IsMvp(pc);
            SetCrown(text, mvp && GameStates.IsLobby);
        }
        catch (Exception e) { Logger.Warn($"王冠の表示に失敗: {e.Message}", "MvpLobbyMark"); }
    }

    /// <summary>ロビー以外では王冠を隠す(FixedUpdate)</summary>
    public static void HideLocal(PlayerControl pc)
    {
        if (!crownMade) return;
        var text = pc?.cosmetics?.nameText;
        if (text == null) return;
        var existing = text.transform.Find(CrownObjectName);
        if (existing != null && existing.gameObject.activeSelf) existing.gameObject.SetActive(false);
    }

    private static void SetCrown(TextMeshPro text, bool show)
    {
        if (!show && !crownMade) return;
        var existing = text.transform.Find(CrownObjectName);
        if (!show)
        {
            if (existing != null) existing.gameObject.SetActive(false);
            return;
        }
        SpriteRenderer renderer;
        if (existing == null)
        {
            var go = new GameObject(CrownObjectName);
            go.transform.SetParent(text.transform, false);
            renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = CrownSprite();
            crownMade = true;
        }
        else
        {
            existing.gameObject.SetActive(true);
            renderer = existing.GetComponent<SpriteRenderer>();
        }
        var meshRenderer = text.GetComponent<MeshRenderer>();
        if (meshRenderer != null)
        {
            renderer.sortingLayerID = meshRenderer.sortingLayerID;
            renderer.sortingOrder = meshRenderer.sortingOrder + 1;
        }

        // 名前の一番下の行(名前の行)の右に、行の高さに合わせて置く
        var info = text.textInfo;
        if (info == null || info.lineCount <= 0) return;
        var line = info.lineInfo[info.lineCount - 1];
        float height = Mathf.Max(0.05f, line.ascender - line.descender);
        float size = height * 0.9f;
        renderer.transform.localScale = new Vector3(size / 0.24f, size / 0.24f, 1f);
        renderer.transform.localPosition = new Vector3(line.lineExtents.max.x + size * 0.65f, (line.ascender + line.descender) / 2f, -0.01f);
    }

    /// <summary>王冠の絵(64×48、外部画像を使わずに描く)。高さ 0.24 になるよう 200px/1単位</summary>
    private static Sprite CrownSprite()
    {
        if (crownSprite != null) return crownSprite;
        const int w = 64, h = 48;
        var gold = new Color32(255, 200, 61, 255);
        var light = new Color32(255, 226, 140, 255);
        var dark = new Color32(150, 95, 0, 255);
        var clear = new Color32(0, 0, 0, 0);
        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                pixels[y * w + x] = CrownPixel(x, y, gold, light, clear);
        // 縁取り: 王冠の中で、隣が透明な点を濃い色にする
        var outlined = (Color32[])pixels.Clone();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (pixels[y * w + x].a == 0 || IsGem(pixels[y * w + x])) continue;
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1
                    || pixels[y * w + x - 1].a == 0 || pixels[y * w + x + 1].a == 0
                    || pixels[(y - 1) * w + x].a == 0 || pixels[(y + 1) * w + x].a == 0;
                if (edge) outlined[y * w + x] = dark;
            }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, y, outlined[y * w + x]);
        tex.Apply();
        tex.hideFlags |= HideFlags.HideAndDontSave;
        crownSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 200f);
        crownSprite.hideFlags |= HideFlags.HideAndDontSave;
        return crownSprite;
    }

    private static bool IsGem(Color32 c) => c.r < 200 || c.g < 120;

    private static Color32 CrownPixel(int x, int y, Color32 gold, Color32 light, Color32 clear)
    {
        // 宝石(帯の上の3つ)
        if (InCircle(x, y, 18, 11, 3.5f)) return new Color32(230, 40, 60, 255);
        if (InCircle(x, y, 32, 11, 3.5f)) return new Color32(40, 120, 230, 255);
        if (InCircle(x, y, 46, 11, 3.5f)) return new Color32(40, 190, 90, 255);
        // 先の玉
        if (InCircle(x, y, 8, 40, 4.5f) || InCircle(x, y, 32, 43, 4.5f) || InCircle(x, y, 56, 40, 4.5f)) return light;
        if (x < 6 || x > 57) return clear;
        // 帯
        if (y >= 4 && y <= 17) return gold;
        // 本体(ギザギザの上辺まで)
        if (y > 17 && y <= Top(x)) return y > 28 ? light : gold;
        return clear;
    }

    // 上辺: 8, 32, 56 が山、20, 44 が谷
    private static float Top(int x)
    {
        (float px, float py)[] pts = { (6, 36), (8, 38), (20, 24), (32, 41), (44, 24), (56, 38), (57, 36) };
        for (int i = 0; i < pts.Length - 1; i++)
        {
            if (x < pts[i].px || x > pts[i + 1].px) continue;
            float t = (x - pts[i].px) / Math.Max(1f, pts[i + 1].px - pts[i].px);
            return pts[i].py + (pts[i + 1].py - pts[i].py) * t;
        }
        return 0;
    }

    private static bool InCircle(int x, int y, float cx, float cy, float r)
        => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;

    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Update))]
    private static class LobbyUpdatePatch
    {
        public static void Postfix() => Refresh();
    }

    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Start))]
    private static class LobbyStartPatch
    {
        public static void Postfix()
        {
            strippedForStart = false;
            hostNameApplied = false;
            nextRefreshAt = 0f;
        }
    }

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.ResetStartState))]
    private static class ResetStartPatch
    {
        public static void Postfix()
        {
            strippedForStart = false;
            hostNameApplied = false;
        }
    }

    // 最速キルの秒数のため、イントロが終わった時刻を記録する(Utils の同じパッチに合わせ、Android 用ビルドでは付けない)
#if !SHELL_ANDROID
    [HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.OnDestroy))]
#endif
    private static class IntroEndPatch
    {
        public static void Postfix() => MvpAnnouncer.OnIntroEnd();
    }
}
