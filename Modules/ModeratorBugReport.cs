using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;

namespace TownOfHost.Modules;

// モデレーター用のチャットバグ報告(/cmd bug)。ホストPCの受付設定を使って、
// ロビーのバグ報告ボタンと同じ中継APIからDiscordへ投稿する。受付キーはモデレーターに渡らない。
internal static class ModeratorBugReport
{
    const float TimeoutSeconds = 300f;

    sealed class Session
    {
        internal BugReportInterview Interview;
        internal int ClientId;
        internal string Diagnostics;
        internal float LastInput;
    }

    static readonly Dictionary<byte, Session> Sessions = new();
    static bool sending;

    /// <summary>/cmd bug [cancel] (権限確認は呼び出し側で済ませる)</summary>
    internal static void HandleCommand(PlayerControl player, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        var id = player.PlayerId;
        var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "";
        if (BugReportInterview.IsCancel(sub))
        {
            Reply(id, Sessions.Remove(id) ? "バグ報告を中止しました。" : "進行中のバグ報告はありません。");
            return;
        }
        if (!TryGetEndpoint(out _, out _))
        {
            Reply(id, "このホストではバグ報告の送信先が未設定のため、使用できません。");
            return;
        }
        if (sending)
        {
            Reply(id, "別のバグ報告を送信中です。少し待ってからもう一度お試しください。");
            return;
        }
        var diagnostics = BugReportRoundLog.Snapshot();
        var session = new Session
        {
            Interview = new BugReportInterview(diagnostics != null),
            ClientId = player.GetClientId(),
            Diagnostics = diagnostics,
            LastInput = Time.realtimeSinceStartup,
        };
        Sessions[id] = session;
        Reply(id, "バグ報告を始めます。答えはチャットにそのまま入力してください（他の人には表示されません）。「やめる」でいつでも中止できます。\n\n"
            + session.Interview.Prompt);
    }

    /// <summary>バグ報告の回答中なら、そのチャットを横取りして true を返す(ホスト)。</summary>
    internal static bool TryInterceptChat(PlayerControl player, string text)
    {
        if (player == null || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return false;
        if (!Sessions.TryGetValue(player.PlayerId, out var session)) return false;
        if (string.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith("/")) return false; // コマンドはそのまま

        // 別人が同じPlayerIdになった・放置された回答は破棄する
        if (session.ClientId != player.GetClientId() || Time.realtimeSinceStartup - session.LastInput > TimeoutSeconds)
        {
            Sessions.Remove(player.PlayerId);
            return false;
        }
        session.LastInput = Time.realtimeSinceStartup;

        var interview = session.Interview;
        var reply = interview.Answer(text);
        if (interview.Current != BugReportInterview.Step.Finished)
        {
            Reply(player.PlayerId, reply);
            return true;
        }

        Sessions.Remove(player.PlayerId);
        if (!interview.Confirmed)
        {
            Reply(player.PlayerId, reply);
            return true;
        }
        Send(player.PlayerId, interview, interview.Attach ? session.Diagnostics : null);
        return true;
    }

    static void Send(byte playerId, BugReportInterview interview, string diagnostics)
    {
        if (sending)
        {
            Reply(playerId, "別のバグ報告を送信中のため、送信できませんでした。もう一度 /cmd bug からやり直してください。");
            return;
        }
        if (!TryGetEndpoint(out var endpoint, out var key))
        {
            Reply(playerId, "バグ報告の送信先が未設定のため、送信できませんでした。");
            return;
        }
        sending = true;
        Reply(playerId, "送信中…");
        Logger.Info($"モデレーターのバグ報告を送信: {interview.Title}", "ModeratorBugReport");
        _ = DeliverAsync(playerId, endpoint, key, interview.Title, interview.BuildDescription(), diagnostics);
    }

    static async System.Threading.Tasks.Task DeliverAsync(byte playerId, Uri endpoint, string key,
        string title, string description, string diagnostics)
    {
        var result = await BugReportSubmission.SendAsync(endpoint, key, title, description, Main.PluginShowVersion, diagnostics)
            .ConfigureAwait(false);
        MainThreadDispatcher.Enqueue(() =>
        {
            sending = false;
            var text = result.Success
                ? (diagnostics != null ? "Discordに投稿しました（ログ添付あり）。" : "Discordに投稿しました（ログ添付なし）。")
                : result.Status switch
                {
                    HttpStatusCode.Unauthorized => "受付キーが無効です。ホストに連絡してください。",
                    HttpStatusCode.TooManyRequests => "送信間隔を空けてから、もう一度お試しください。",
                    HttpStatusCode.Forbidden => "受付が許可されていません。",
                    HttpStatusCode.BadRequest => "入力内容が受付条件に合いません。",
                    // 応答が無い場合は投稿済みの可能性があるため、自動で再送しない
                    _ => "投稿結果を確認できません。再送信する前にDiscordを確認してください。",
                };
            Logger.Info($"モデレーターのバグ報告の結果: {(result.Success ? "成功" : ((int)result.Status).ToString())}", "ModeratorBugReport");
            Reply(playerId, text);
        });
    }

    static bool TryGetEndpoint(out Uri endpoint, out string key)
        => BugReportEndpoint.TryResolve(out endpoint, out key);

    static void Reply(byte playerId, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        Utils.SendMessage(text, playerId, "<#ADE0EE>バグ報告</color>");
    }
}
