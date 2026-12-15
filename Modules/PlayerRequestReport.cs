using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using TownOfHost.Attributes;
using UnityEngine;

namespace TownOfHost.Modules;

// 全員用の要望(/cmd req)。ホストPCが質問を進め、バグ報告と同じ受付キーで中継APIの /v1/requests へ送る。
// 公開投稿には名前を載せる。照合ID(フレンドコードのSHA-256)は中継で非公開保存し、管理者のみ照合する。
// フレンドコードそのものはホストPCの TOHhm_DATA/request_senders.csv にだけ残す(荒らし対策)。
internal static class PlayerRequestReport
{
    const float TimeoutSeconds = 600f;
    const string RecordFileName = "request_senders.csv";

    sealed class Session
    {
        internal PlayerRequestInterview Interview;
        internal int ClientId;
        internal string SenderKey;
        internal float LastInput;
    }

    static readonly Dictionary<byte, Session> Sessions = new();
    // 試合開始ごとにリセットする「送信済み」の人(フレンドコード、無ければPUID・クライアントID)
    static readonly HashSet<string> SentThisMatch = new(StringComparer.OrdinalIgnoreCase);
    static bool sending;

    [GameModuleInitializer]
    public static void OnStartGame() => SentThisMatch.Clear();

    static bool IsCommand(string arg) => arg is "/req" or "/request" or "/youbou" or "/要望";

    /// <summary>/cmd req [cancel] を処理したら true(ホストのみ)。</summary>
    internal static bool TryHandleCommand(PlayerControl player, string[] args)
    {
        if (args == null || args.Length == 0 || !IsCommand(args[0].ToLowerInvariant())) return false;
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost || player == null) return false;
        var id = player.PlayerId;
        var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "";
        if (PlayerRequestInterview.IsCancel(sub))
        {
            Reply(id, Sessions.Remove(id) ? "要望の送信を中止しました。" : "進行中の要望はありません。");
            return true;
        }
        if (!player.AmOwner && (Options.OptionCommandReq?.GetBool() ?? false))
        {
            Reply(id, "<color=#ff0000>現在このホストは要望の受付を停止しています。</color>");
            return true;
        }
        if (!BugReportEndpoint.TryResolve(out _, out _))
        {
            Reply(id, "このホストでは要望の送信先が未設定のため、使用できません。");
            return true;
        }
        var key = SenderKey(player);
        if (SentThisMatch.Contains(key))
        {
            Reply(id, "要望は1試合に1回までです。次の試合が始まってから送ってください。");
            return true;
        }
        var session = new Session
        {
            Interview = new PlayerRequestInterview(),
            ClientId = player.GetClientId(),
            SenderKey = key,
            LastInput = Time.realtimeSinceStartup,
        };
        Sessions[id] = session;
        Reply(id, "要望の受付を始めます。答えはチャットにそのまま入力してください（他の人には表示されません）。「やめる」でいつでも中止できます。\n\n"
            + session.Interview.Prompt);
        return true;
    }

    /// <summary>要望の回答中なら、そのチャットを横取りして true を返す(ホスト)。</summary>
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
        if (interview.Current != PlayerRequestInterview.Step.Finished)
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
        Send(player, session, interview);
        return true;
    }

    static void Send(PlayerControl player, Session session, PlayerRequestInterview interview)
    {
        var id = player.PlayerId;
        if (sending)
        {
            Reply(id, "別の要望を送信中のため、送信できませんでした。少し待ってからもう一度 /cmd req からやり直してください。");
            return;
        }
        if (!BugReportEndpoint.TryResolve(out var bugEndpoint, out var accessKey))
        {
            Reply(id, "要望の送信先が未設定のため、送信できませんでした。");
            return;
        }
        if (SentThisMatch.Contains(session.SenderKey))
        {
            Reply(id, "要望は1試合に1回までです。次の試合が始まってから送ってください。");
            return;
        }
        var endpoint = new Uri(bugEndpoint, "/v1/requests");
        var client = player.GetClient();
        var friendCode = client?.FriendCode ?? "";
        var puid = client?.ProductUserId ?? "";
        var name = SenderName(player);
        var requesterId = friendCode.Contains('#') ? Blacklist.BlacklistHash.ToHash(friendCode) : null;

        sending = true;
        SentThisMatch.Add(session.SenderKey);
        Reply(id, "送信中…");
        Logger.Info($"要望を送信: {interview.CategoryKey} {interview.Title}", "PlayerRequest");
        var description = interview.Body + "\n\n（ゲーム内チャットから送信）";
        _ = DeliverAsync(id, session.SenderKey, endpoint, accessKey, interview, description, name, requesterId, friendCode, puid);
    }

    static async System.Threading.Tasks.Task DeliverAsync(byte playerId, string senderKey, Uri endpoint, string key,
        PlayerRequestInterview interview, string description, string name, string requesterId, string friendCode, string puid)
    {
        var result = await BugReportSubmission.SendRequestAsync(endpoint, key, interview.Title, description,
            Main.PluginShowVersion, interview.CategoryKey, name, requesterId).ConfigureAwait(false);
        MainThreadDispatcher.Enqueue(() =>
        {
            sending = false;
            var status = result.Success ? "posted" : ((int)result.Status).ToString();
            Record(name, friendCode, puid, requesterId, interview, status, result.ThreadId);
            // 投稿されていないと確実な失敗なら、この試合の1回分を戻す(応答なし・502は投稿済みの可能性があるので戻さない)
            if (!result.Success && result.Status != 0 && result.Status != HttpStatusCode.BadGateway)
                SentThisMatch.Remove(senderKey);
            var text = result.Success
                ? "Discordに要望を送りました。ありがとうございます！"
                : result.Status switch
                {
                    HttpStatusCode.Unauthorized => "受付キーが無効です。ホストに連絡してください。",
                    HttpStatusCode.TooManyRequests => "混み合っています。少し時間を空けてから、もう一度お試しください。",
                    HttpStatusCode.Forbidden => "受付が許可されていません。",
                    HttpStatusCode.BadRequest => "入力内容が受付条件に合いません。",
                    HttpStatusCode.NotFound => "ホストの受付先が要望に対応していません。",
                    // 応答が無い場合は投稿済みの可能性があるため、自動で再送しない
                    _ => "投稿結果を確認できません。再送信する前にDiscordを確認してください。",
                };
            Logger.Info($"要望の結果: {status}", "PlayerRequest");
            Reply(playerId, text);
        });
    }

    static string SenderKey(PlayerControl player)
    {
        var client = player.GetClient();
        if (!string.IsNullOrEmpty(client?.FriendCode)) return "fc:" + client.FriendCode;
        if (!string.IsNullOrEmpty(client?.ProductUserId)) return "puid:" + client.ProductUserId;
        return "client:" + player.GetClientId();
    }

    static string SenderName(PlayerControl player)
    {
        var name = Main.AllPlayerNames.TryGetValue(player.PlayerId, out var n) && !string.IsNullOrWhiteSpace(n)
            ? n : player.Data?.PlayerName ?? "";
        var sb = new StringBuilder();
        foreach (var c in name.RemoveHtmlTags())
            if (!char.IsControl(c)) sb.Append(c);
        var s = sb.ToString().Trim();
        if (s.Length > 40) s = s[..40];
        return s.Length == 0 ? "（名前なし）" : s;
    }

    // ホストPCにだけ残す送信記録。荒らしがあればこの照合ID(またはフレンドコード)をブラックリストに入れる。
    static void Record(string name, string friendCode, string puid, string requesterId,
        PlayerRequestInterview interview, string status, string threadId)
    {
        try
        {
            Directory.CreateDirectory(Main.BaseDirectory);
            var path = Path.Combine(Main.BaseDirectory, RecordFileName);
            var header = !File.Exists(path);
            using var writer = new StreamWriter(path, append: true, new UTF8Encoding(true));
            if (header) writer.WriteLine("日時,名前,フレンドコード,PUID,照合ID,種類,件名,結果,DiscordスレッドID");
            writer.WriteLine(string.Join(",", Csv(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")), Csv(name), Csv(friendCode), Csv(puid),
                Csv(requesterId ?? ""), Csv(interview.CategoryKey), Csv(interview.Title), Csv(status), Csv(threadId ?? "")));
        }
        catch (Exception e)
        {
            Logger.Warn($"要望の送信記録を保存できません: {e.GetType().Name}", "PlayerRequest");
        }
    }

    static string Csv(string value)
    {
        value ??= "";
        // 表計算ソフトで式として扱われないようにする
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@') value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
    }

    static void Reply(byte playerId, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        Utils.SendMessage(text, playerId, "<#8fd3ff>要望</color>");
    }
}
