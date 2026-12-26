using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using TownOfHost.Roles.Core;
using UnityEngine;

namespace TownOfHost.Modules;

/// <summary>
/// シーズンポイント(ホストのみ)。計算と保存は SeasonPointsStore、ここはゲームとのつなぎ。
/// ・試合が終わったら、最後までいた人の勝ち負け・役職・来場を記録する
/// ・「/cmd カード」「/cmd おみくじ」「/cmd ランキング」「/cmd 非公開」「/cmd 公開」
/// ・ロビーで今月の上位3人の名前の後ろに「1位」「2位」「3位」を付ける(名前を書き換えるので MOD なしの人にも見える)
/// 書き出す形は docs/SEASON_POINTS_SPEC.md。
/// </summary>
public static class SeasonPoints
{
    public static OptionItem Enabled;
    private static bool IsOn => Enabled?.GetBool() == true;

    private static SeasonPointsStore store;
    private static SeasonPointsStore Store => store ??= new SeasonPointsStore(
        Path.Combine(Application.persistentDataPath, "TownOfHost-Shell", "SeasonData"));

    private const string Title = "<#ffd27f>【シーズンポイント】</color>";

    /// <summary>本人の見分け: フレンドコード、空なら PuId。どちらも無ければ記録しない</summary>
    public static string KeyOf(PlayerControl pc)
    {
        var client = pc?.GetClient();
        if (client == null) return null;
        if (!string.IsNullOrWhiteSpace(client.FriendCode)) return "fc:" + client.FriendCode;
        if (!string.IsNullOrWhiteSpace(client.ProductUserId)) return "puid:" + client.ProductUserId;
        return null;
    }

    public static void OnGameEnd()
    {
        try
        {
            if (!IsOn || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
            if (!GameModeManager.IsStandardClass() || KillBattle.IsActive) return;
            var draw = CustomWinnerHolder.WinnerTeam is CustomWinner.Draw;
            var winners = new HashSet<byte>(Main.winnerList);
            var entries = new List<SeasonPointsStore.MatchEntry>();
            foreach (var (id, state) in PlayerState.AllPlayerStates)
            {
                if (state == null) continue;
                var role = state.MainRole;
                if (role is CustomRoles.NotAssigned or CustomRoles.GM) continue;
                // 最後までいた人だけ(途中で抜けた人は数えない)
                var pc = PlayerCatch.GetPlayerById(id);
                if (pc == null || pc.Data == null || pc.Data.Disconnected) continue;
                var key = KeyOf(pc);
                if (key == null) continue;
                var name = Main.AllPlayerNames.TryGetValue(id, out var n) ? n : pc.Data.PlayerName;
                entries.Add(new() { Key = key, Name = PlainName(name), Role = role.ToString(), Won = winners.Contains(id) });
            }
            if (entries.Count == 0) return;
            var matchId = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(9)).ToString("yyyy-MM-dd-HHmmss");
            Store.RecordMatch(matchId, entries, draw);
            Logger.Info($"シーズンポイントを記録: {entries.Count}人 廃村={draw}", "SeasonPoints");
        }
        catch (Exception e)
        {
            Logger.Warn($"シーズンポイントの記録に失敗: {e.Message}", "SeasonPoints");
        }
    }

    /// <summary>「/cmd カード」などなら処理して true</summary>
    public static bool TryHandle(string text, PlayerControl player)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var word = SeasonPointsStore.ParseCommand(text);
        // 受け付けなかった理由を調べるための記録(コマンドらしい文字の時だけ)
        if (LooksLikeSeasonCommand(text) && (word == null || !IsOn || player == null || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost))
            Logger.Info($"受け付けず: 設定={(Enabled == null ? "未作成" : Enabled.GetBool().ToString())} 値={Enabled?.CurrentValue} ホスト={AmongUsClient.Instance?.AmHost} 送り主={(player == null ? "なし" : player.PlayerId.ToString())} 読み取り={word ?? "なし"} 文字={Escape(text)}", "SeasonPoints");
        if (!IsOn || player == null) return false;
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return false;
        if (word == null) return false;
        Logger.Info($"シーズンポイントのコマンド: {word}", "SeasonPoints");

        var to = player.PlayerId;
        try
        {
            var key = KeyOf(player);
            if (key == null)
            {
                Utils.SendMessage("このアカウントでは記録できません（フレンドコードが読めませんでした）。", to, Title);
                return true;
            }
            var name = PlainName(player.Data?.PlayerName);
            switch (word)
            {
                case "カード" or "card":
                    Utils.SendMessage(Store.CardText(key, RoleName), to, $"<#ffd27f>【{name} のカード】</color>");
                    break;
                case "おみくじ" or "omikuji":
                    Utils.SendMessage(OmikujiText(key, name), to, "<#ff9fb0>【おみくじ】</color>");
                    break;
                case "ランキング" or "ranking" or "rank":
                    Utils.SendMessage(Store.RankingText(key), to, Title);
                    break;
                case "非公開" or "rankhide":
                    Store.SetHidden(key, name, true);
                    Utils.SendMessage("ランキングとWikiに載らないようにしました。ポイントは今まで通り貯まります（/cmd 公開 で戻せます）。", to, Title);
                    break;
                case "公開" or "rankshow":
                    Store.SetHidden(key, name, false);
                    Utils.SendMessage("ランキングとWikiに載るようにしました（/cmd 非公開 で載らなくなります）。", to, Title);
                    break;
            }
        }
        catch (Exception e)
        {
            Logger.Warn($"シーズンポイントのコマンドに失敗: {e.Message}", "SeasonPoints");
            Utils.SendMessage("記録の読み書きに失敗しました。", to, Title);
        }
        return true;
    }

    private static bool LooksLikeSeasonCommand(string text)
    {
        var t = text.ToLowerInvariant();
        return t.Contains("おみくじ") || t.Contains("カード") || t.Contains("ランキング") || t.Contains("公開")
            || t.Contains("omikuji") || t.Contains("card") || t.Contains("rank");
    }

    // 見えない文字も分かるように、ASCII 以外と制御文字は U+XXXX で書く
    private static string Escape(string text)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c in text)
        {
            if (c >= 0x20 && c < 0x7f) sb.Append(c);
            else sb.Append("U+").Append(((int)c).ToString("X4"));
        }
        return sb.ToString();
    }

    private static string OmikujiText(string key, string name)
    {
        var (result, already, points, pending) = Store.DrawOmikuji(key, name, max => IRandom.Instance.Next(max));
        if (already) return $"今日はもう引きました。今日の運勢は「{result}」です。また明日（朝5時に変わります）。";
        var lucky = LuckyRole();
        var lf = "\n";
        var text = $"今日の運勢は…「{result}」！";
        if (lucky != null) text += lf + $"ラッキー役職: {lucky}";
        if (points > 0) text += lf + (pending ? $"今日1試合を最後まで遊ぶと +{points}pt" : $"+{points}pt");
        return text;
    }

    private static string LuckyRole()
    {
        var roles = CustomRolesHelper.AllStandardRoles.Where(r => !r.IsSubRole() && r is not CustomRoles.GM && r.IsEnable()).ToList();
        if (roles.Count == 0) return null;
        return UtilsRoleText.GetRoleName(roles[IRandom.Instance.Next(roles.Count)]).RemoveHtmlTags();
    }

    private static string RoleName(string key)
        => Enum.TryParse<CustomRoles>(key, out var role) ? UtilsRoleText.GetRoleName(role).RemoveHtmlTags() : key;

    // ===== ロビーの順位の印 =====

    private static readonly string[] Marks = { " <#ffd700>1位</color>", " <#c0c0c0>2位</color>", " <#cd7f32>3位</color>" };

    private static bool strippedForStart;
    private static float nextRefreshAt;
    private static int hostRankApplied;

    /// <summary>名前から順位の印を外す</summary>
    public static string StripMarks(string name)
    {
        if (string.IsNullOrEmpty(name)) return name ?? "";
        foreach (var m in Marks) name = name.Replace(m, "");
        return name;
    }

    private static string PlainName(string name)
    {
        name = StripMarks(LobbyTitles.Strip(name ?? "")).Replace(MvpLobbyMark.MarkText, "").RemoveHtmlTags();
        const string moderator = "モデレーター - ";
        if (name.StartsWith(moderator, StringComparison.Ordinal)) name = name.Substring(moderator.Length);
        return name.Trim();
    }

    private static int LobbyRank(PlayerControl pc)
    {
        if (!IsOn || strippedForStart || !GameStates.IsLobby) return 0;
        var key = KeyOf(pc);
        return key == null ? 0 : Store.LobbyRankOf(key) ?? 0;
    }

    /// <summary>ホスト自身の名前に足す印(Utils.ApplySuffix のロビー表示で使う)</summary>
    public static string SuffixForLocalHost()
    {
        try
        {
            var rank = LobbyRank(PlayerControl.LocalPlayer);
            return rank is >= 1 and <= 3 ? Marks[rank - 1] : "";
        }
        catch { return ""; }
    }

    private static void Refresh()
    {
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost || !GameStates.IsLobby || strippedForStart) return;
        if (Time.time < nextRefreshAt) return;
        nextRefreshAt = Time.time + 1f;
        try
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc == null || pc.Data == null || pc.name == "Player(Clone)") continue;
                var rank = LobbyRank(pc);
                if (pc.PlayerId == PlayerControl.LocalPlayer?.PlayerId)
                {
                    // ホストの名前は ApplySuffix が作るので、順位が変わった時だけ作り直してもらう
                    if (rank != hostRankApplied)
                    {
                        hostRankApplied = rank;
                        Utils.ApplySuffix(null, force: true);
                    }
                    continue;
                }
                var current = pc.Data.PlayerName ?? "";
                var target = StripMarks(current) + (rank is >= 1 and <= 3 ? Marks[rank - 1] : "");
                if (target == current) continue;
                pc.SetName(target);
                pc.RpcSetName(target);
            }
        }
        catch (Exception e) { Logger.Warn($"順位の印の更新に失敗: {e.Message}", "SeasonPoints"); }
    }

    /// <summary>試合開始の前に印を外す(Moderator.StripModeratorDisplayNamesForGame から呼ぶ)</summary>
    public static void StripForGame()
    {
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
        strippedForStart = true;
        hostRankApplied = 0;
        foreach (var pc in PlayerCatch.AllPlayerControls)
        {
            if (pc == null || pc.Data == null || pc.name == "Player(Clone)") continue;
            var current = pc.Data.PlayerName ?? "";
            var target = StripMarks(current);
            if (target == current) continue;
            pc.SetName(target);
            pc.RpcSetName(target);
            if (Main.AllPlayerNames.ContainsKey(pc.PlayerId)) Main.AllPlayerNames[pc.PlayerId] = target;
        }
    }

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
            hostRankApplied = 0;
            nextRefreshAt = 0f;
        }
    }

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.ResetStartState))]
    private static class ResetStartPatch
    {
        public static void Postfix()
        {
            strippedForStart = false;
            hostRankApplied = 0;
        }
    }
}
