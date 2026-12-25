using System;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace TownOfHost.Modules;

/// <summary>
/// ロビーの二つ名 (2026-12-21 から)。ホストだけが付け外しする。
/// ・開発者 (TOH-Shell の作者のアカウント) には「開発者」
/// ・絵師 (スキンなどの絵を描いてくれた人。本人の了解をもらって登録) には「絵師」
/// ・それ以外で TOH-Shell を入れている人には「MOD導入済み」
/// 開発者・MOD導入済みは名前の上の行に小さく、絵師はモデレーター表示と同じく名前の前に「絵師 - 」と出す。
/// 名前を書き換えるので MOD なしの人にも見える。次の試合が始まる時に外す。
/// 名前の先頭の1行だけを使い、後ろに付く MVP の印・シーズンの印、前に付くモデレーター表示とはぶつからないようにする
/// (モデレーター表示は Moderator 側で二つ名の行の後ろに付ける)。
/// </summary>
public static class LobbyTitles
{
    // フレンドコードは公開のソースにそのまま書かず、前に決まった文字を付けたハッシュで見分ける (作者の希望)
    // ハッシュ = SHA-256( DeveloperSalt + フレンドコードを大文字にして ':' を '#' にしたもの ) の16進小文字
    const string DeveloperSalt = "TOH-Shell-dev-title:";
    static readonly string[] DeveloperHashes =
    {
        "d1569302f0d7306d5dfef91090bdeb780a04ce92d2544511a2121a942db382f4",
    };
    // 絵師 (同じ作り方のハッシュ)
    static readonly string[] ArtistHashes =
    {
        "46bb8aa35974b1870854ac731809b3b68f5a36ac9de2926578d9b3ce6535198b", // があいぬ さん
        "95e70f3a543b88dbeb1a33d0153e545ba41ee3c15be65c70af1a7a4cea6a8c9b", // 花鳥風月 さん
    };

    public const string DeveloperLine = "<size=60%><#ff7f50>開発者</color></size>\n";
    // 絵師は上の行に出すと名前の表示とかぶったため、モデレーター表示と同じ「絵師 - 名前」の形にする (2026-12-23、ユーザー指示)
    public const string ArtistLine = "<#ff8fc8>絵師</color> - ";
    const string OldArtistLine = "<size=60%><#ff8fc8>絵師</color></size>\n";
    public const string ModUserLine = "<size=60%><#a1b0ff>MOD導入済み</color></size>\n";
    // 名前の上に1行足すもの (DecorateLocal で名前の行の高さを戻す対象)。絵師は同じ行なので入れない
    static readonly string[] TitleLines = { DeveloperLine, ModUserLine, OldArtistLine };
    static readonly string[] KnownLines =
    {
        DeveloperLine, ArtistLine, ModUserLine, OldArtistLine,
        "開発者\n", "絵師\n", "MOD導入済み\n", "開発者\r\n", "絵師\r\n", "MOD導入済み\r\n", "絵師 - ",
    };

    /// <summary>設定「ロビーで名前の上に二つ名を付ける」(最初は ON)。OFF にするとロビーにいる間でもすぐ外す</summary>
    public static OptionItem Enabled;
    static bool IsEnabled => Enabled == null || Enabled.GetBool();

    static bool strippedForStart;
    static float nextRefreshAt;
    static string hostLineApplied = "";

    /// <summary>名前の先頭にある二つ名の行 (無ければ空)</summary>
    public static string LeadingLine(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        foreach (var line in KnownLines)
            if (name.StartsWith(line, StringComparison.Ordinal)) return line;
        return "";
    }

    /// <summary>名前から二つ名の行を外す</summary>
    public static string Strip(string name)
    {
        var line = LeadingLine(name);
        return line.Length == 0 ? name ?? "" : name.Substring(line.Length);
    }

    /// <summary>名前からロビーの飾り (二つ名・MVP の印・シーズンの印) を外す。システムメッセージかどうかの判定に使う</summary>
    public static string WithoutLobbyMarks(string name)
        => SeasonPoints.StripMarks(Strip(name ?? "")).Replace(MvpLobbyMark.MarkText, "");

    /// <summary>フレンドコードのハッシュ (無ければ空)</summary>
    static string FriendCodeHash(PlayerControl pc)
    {
        var code = pc?.GetClient()?.FriendCode;
        if (string.IsNullOrWhiteSpace(code)) return "";
        var normalized = code.Trim().Replace(':', '#').ToUpperInvariant();
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(DeveloperSalt + normalized));
        var hex = new StringBuilder(hash.Length * 2);
        foreach (var b in hash) hex.Append(b.ToString("x2"));
        return hex.ToString();
    }

    public static bool IsDeveloper(PlayerControl pc)
    {
        var hash = FriendCodeHash(pc);
        return hash.Length > 0 && Array.IndexOf(DeveloperHashes, hash) >= 0;
    }

    public static bool IsArtist(PlayerControl pc)
    {
        var hash = FriendCodeHash(pc);
        return hash.Length > 0 && Array.IndexOf(ArtistHashes, hash) >= 0;
    }

    static bool IsModUser(PlayerControl pc)
    {
        if (pc == null) return false;
        if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost && pc.PlayerId == PlayerControl.LocalPlayer?.PlayerId) return true;
        return Main.playerVersion.TryGetValue(pc.PlayerId, out var ver) && ver.forkId == Main.ForkId;
    }

    /// <summary>このプレイヤーに付ける二つ名の行 (ホストの判定)</summary>
    public static string LineFor(PlayerControl pc)
    {
        if (pc == null || strippedForStart || !GameStates.IsLobby || !IsEnabled) return "";
        // 1人に1つ。開発者 > 絵師 > MOD導入済み の順
        if (IsDeveloper(pc)) return DeveloperLine;
        if (IsArtist(pc)) return ArtistLine;
        return IsModUser(pc) ? ModUserLine : "";
    }

    /// <summary>ホスト自身の名前の前に付ける行 (Utils.ApplySuffix のロビー表示で使う)</summary>
    public static string PrefixForLocalHost()
    {
        try { return LineFor(PlayerControl.LocalPlayer); }
        catch { return ""; }
    }

    /// <summary>ロビーにいる間、0.5秒ごとに付け外しする (ホストのみ)</summary>
    static void Refresh()
    {
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost || !GameStates.IsLobby || strippedForStart) return;
        if (Time.time < nextRefreshAt) return;
        nextRefreshAt = Time.time + 0.5f;
        try
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc == null || pc.Data == null || pc.name == "Player(Clone)") continue;
                var want = LineFor(pc);
                if (pc.PlayerId == PlayerControl.LocalPlayer?.PlayerId)
                {
                    // ホストの名前は ApplySuffix が作るので、二つ名が変わった時だけ作り直してもらう
                    if (want != hostLineApplied)
                    {
                        hostLineApplied = want;
                        Utils.ApplySuffix(null, force: true);
                    }
                    continue;
                }
                // モデレーターがチャットを送っている間は名前を一時的に変えているので触らない
                if (Moderator.IsSendingChatName(pc.PlayerId)) continue;
                var current = pc.Data.PlayerName ?? "";
                var have = LeadingLine(current);
                if (have == want) continue;
                var target = want + current.Substring(have.Length);
                pc.SetName(target);
                pc.RpcSetName(target);
            }
        }
        catch (Exception e) { Logger.Warn($"二つ名の更新に失敗: {e.Message}", "LobbyTitles"); }
    }

    /// <summary>試合開始の前に外す (Moderator.StripModeratorDisplayNamesForGame の最初に呼ぶ)</summary>
    public static void StripForGame()
    {
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
        strippedForStart = true;
        hostLineApplied = "";
        foreach (var pc in PlayerCatch.AllPlayerControls)
        {
            if (pc == null || pc.Data == null || pc.name == "Player(Clone)") continue;
            var current = pc.Data.PlayerName ?? "";
            var have = LeadingLine(current);
            if (have.Length == 0) continue;
            var target = current.Substring(have.Length);
            pc.SetName(target);
            pc.RpcSetName(target);
            if (Main.AllPlayerNames.ContainsKey(pc.PlayerId)) Main.AllPlayerNames[pc.PlayerId] = target;
        }
    }

    // ---------------- MOD 入りの画面: 二つ名の行の分だけ名前が下がらないようにする ----------------
    // 名前の文字は上下の真ん中揃えなので、上に1行足すと名前の行が下がり、色覚の補助表示 (色の名前) と重なった (2026-12-21 確認)。
    // 上の余白を二つ名の行の分だけ負にして、名前の行を元の高さに戻す。
    static readonly System.Collections.Generic.HashSet<int> shiftedTexts = new();

    /// <summary>ロビーの名前表示を書き換えた直後に呼ぶ (FixedUpdate)。位置が決まったら true</summary>
    public static bool DecorateLocal(PlayerControl pc)
    {
        try
        {
            var text = pc?.cosmetics?.nameText;
            if (text == null) return false;
            var current = text.text ?? "";
            bool titled = Array.Exists(TitleLines, line => current.Contains(line));
            if (!titled)
            {
                ResetLocal(pc);
                return true;
            }
            text.ForceMeshUpdate();
            var info = text.textInfo;
            if (info == null || info.lineCount < 2) return false;
            float shift = info.lineInfo[0].baseline - info.lineInfo[1].baseline;
            if (shift <= 0f) return false;
            var margin = text.margin;
            if (Mathf.Abs(margin.y + shift) < 0.0001f) return true;
            margin.y = -shift;
            text.margin = margin;
            shiftedTexts.Add(text.GetInstanceID());
            return true;
        }
        catch (Exception e) { Logger.Warn($"二つ名の位置の調整に失敗: {e.Message}", "LobbyTitles"); return false; }
    }

    /// <summary>二つ名の位置の調整を元に戻す (ロビー以外・二つ名が無い時)</summary>
    public static void ResetLocal(PlayerControl pc)
    {
        if (shiftedTexts.Count == 0) return;
        var text = pc?.cosmetics?.nameText;
        if (text == null || !shiftedTexts.Remove(text.GetInstanceID())) return;
        var margin = text.margin;
        margin.y = 0f;
        text.margin = margin;
    }

    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Update))]
    static class LobbyUpdatePatch
    {
        public static void Postfix() => Refresh();
    }

    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Start))]
    static class LobbyStartPatch
    {
        public static void Postfix()
        {
            strippedForStart = false;
            hostLineApplied = "";
            nextRefreshAt = 0f;
        }
    }

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.ResetStartState))]
    static class ResetStartPatch
    {
        public static void Postfix()
        {
            strippedForStart = false;
            hostLineApplied = "";
        }
    }
}
