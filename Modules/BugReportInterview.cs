namespace TownOfHost.Modules;

// チャットでのバグ報告(/cmd bug)の質問の流れ。ゲームに依存しない純粋な状態機械。
internal sealed class BugReportInterview
{
    internal const int MaxTitle = 80;
    internal const int MaxDescription = 1700;

    internal enum Step { Title, What, Repro, Attach, Confirm, Finished }

    internal Step Current { get; private set; } = Step.Title;
    internal string Title { get; private set; } = "";
    internal string What { get; private set; } = "";
    internal string Repro { get; private set; } = "";
    internal bool Attach { get; private set; }
    internal bool Canceled { get; private set; }
    /// <summary>送信してよい状態(確認で「はい」と答えた)</summary>
    internal bool Confirmed { get; private set; }

    readonly bool canAttach;

    internal BugReportInterview(bool canAttach) => this.canAttach = canAttach;

    internal string Prompt => Current switch
    {
        Step.Title => $"【バグ報告 1/4】件名を一言で入力してください（{MaxTitle}文字まで）。",
        Step.What => "【バグ報告 2/4】何が起きましたか？",
        Step.Repro => "【バグ報告 3/4】どうすると起きますか？（分からなければ「なし」）",
        Step.Attach => "【バグ報告 4/4】直近の試合ログを添付しますか？（はい / いいえ）",
        Step.Confirm => Summary() + "\n\nこの内容でDiscordに送信しますか？（はい / いいえ）",
        _ => "",
    };

    internal string Summary()
        => $"件名：{Title}\n\n{BuildDescription()}" + (canAttach ? $"\n\n試合ログ：{(Attach ? "添付する" : "添付しない")}" : "");

    internal string BuildDescription()
        => $"【起きたこと】\n{What}\n\n【再現方法】\n{Repro}\n\n（モデレーターがゲーム内チャットから報告）";

    static bool IsYes(string t) => t is "はい" or "うん" or "yes" or "y" or "ok" or "おけ" or "1";
    static bool IsNo(string t) => t is "いいえ" or "いや" or "no" or "n" or "2";
    internal static bool IsCancel(string t) => t is "やめる" or "キャンセル" or "cancel";

    /// <summary>1回分の回答を受け取り、本人へ返す文を返す。</summary>
    internal string Answer(string raw)
    {
        var text = (raw ?? "").Trim();
        var lower = text.ToLowerInvariant();
        if (Current == Step.Finished) return "";
        if (IsCancel(lower))
        {
            Canceled = true;
            Current = Step.Finished;
            return "バグ報告を中止しました。";
        }
        if (text.Length == 0) return Prompt;

        switch (Current)
        {
            case Step.Title:
                if (text.Length > MaxTitle) return $"件名は{MaxTitle}文字までです（今は{text.Length}文字）。もう一度入力してください。";
                Title = text;
                Current = Step.What;
                return Prompt;
            case Step.What:
                if (!FitsWith(text, Repro)) return TooLong();
                What = text;
                Current = Step.Repro;
                return Prompt;
            case Step.Repro:
                if (!FitsWith(What, text)) return TooLong();
                Repro = text;
                Current = canAttach ? Step.Attach : Step.Confirm;
                return Prompt;
            case Step.Attach:
                if (IsYes(lower)) Attach = true;
                else if (IsNo(lower)) Attach = false;
                else return "「はい」か「いいえ」で答えてください。";
                Current = Step.Confirm;
                return Prompt;
            case Step.Confirm:
                if (IsYes(lower))
                {
                    Confirmed = true;
                    Current = Step.Finished;
                    return "送信中…";
                }
                if (IsNo(lower))
                {
                    Canceled = true;
                    Current = Step.Finished;
                    return "送信せずに終了しました。";
                }
                return "「はい」か「いいえ」で答えてください。";
        }
        return "";
    }

    bool FitsWith(string what, string repro)
    {
        var saved = (What, Repro);
        What = what; Repro = repro;
        var ok = BuildDescription().Length <= MaxDescription;
        (What, Repro) = saved;
        return ok;
    }

    static string TooLong() => $"本文が長すぎます（全体で{MaxDescription}文字まで）。短くしてもう一度入力してください。";
}
