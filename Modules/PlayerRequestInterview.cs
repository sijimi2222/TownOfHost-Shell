using System.Text;

namespace TownOfHost.Modules;

// チャットでの要望(/cmd req)の質問の流れ。ゲームに依存しない純粋な状態機械。
// ゲームのチャットは1回の文字数が短いため、本文は何回かに分けて送れるようにする。
internal sealed class PlayerRequestInterview
{
    internal const int MaxTitle = 80;
    internal const int MaxBody = 1500;

    internal enum Step { Category, Title, Body, Confirm, Finished }

    internal static readonly string[] CategoryKeys = { "role", "feature", "other" };
    internal static readonly string[] CategoryLabels = { "役職の提案", "機能の要望", "その他" };

    internal Step Current { get; private set; } = Step.Category;
    /// <summary>0:役職の提案 1:機能の要望 2:その他</summary>
    internal int Category { get; private set; } = -1;
    internal string Title { get; private set; } = "";
    internal bool Canceled { get; private set; }
    /// <summary>送信してよい状態(確認で「はい」と答えた)</summary>
    internal bool Confirmed { get; private set; }

    readonly StringBuilder body = new();
    internal string Body => body.ToString();
    internal string CategoryKey => Category >= 0 ? CategoryKeys[Category] : "";
    internal string CategoryLabel => Category >= 0 ? CategoryLabels[Category] : "";

    internal string Prompt => Current switch
    {
        Step.Category => "【要望 1/3】種類を番号で選んでください。\n1：役職の提案\n2：機能の要望\n3：その他",
        Step.Title => $"【要望 2/3】件名を一言で入力してください（{MaxTitle}文字まで）。",
        Step.Body => (Category == 0
                ? "【要望 3/3】内容を自由に書いてください。役職の提案なら、役職名・陣営・能力・勝利条件などがあると伝わりやすいです。"
                : "【要望 3/3】内容を自由に書いてください。")
            + "\n何回かに分けて送れます。書き終わったら「おわり」と送ってください。",
        Step.Confirm => Summary() + "\n\nこの内容でDiscordに送信しますか？（はい / いいえ）\n※あなたの名前は公開されます。荒らし対策用の照合IDは管理者のみ確認できます。",
        _ => "",
    };

    internal string Summary() => $"種類：{CategoryLabel}\n件名：{Title}\n\n{Body}";

    static bool IsYes(string t) => t is "はい" or "うん" or "yes" or "y" or "ok" or "おけ" or "1";
    static bool IsNo(string t) => t is "いいえ" or "いや" or "no" or "n" or "2";
    static bool IsDone(string t) => t is "おわり" or "終わり" or "終り" or "完了" or "done" or "end";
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
            return "要望の送信を中止しました。";
        }
        if (text.Length == 0) return Prompt;

        switch (Current)
        {
            case Step.Category:
                var n = text.Normalize(NormalizationForm.FormKC);
                if (n is not ("1" or "2" or "3")) return "1〜3の番号で答えてください。\n1：役職の提案\n2：機能の要望\n3：その他";
                Category = n[0] - '1';
                Current = Step.Title;
                return Prompt;
            case Step.Title:
                if (text.Length > MaxTitle) return $"件名は{MaxTitle}文字までです（今は{text.Length}文字）。もう一度入力してください。";
                Title = text;
                Current = Step.Body;
                return Prompt;
            case Step.Body:
                if (IsDone(lower))
                {
                    if (body.Length == 0) return "まだ内容がありません。内容を書いてから「おわり」と送ってください。";
                    Current = Step.Confirm;
                    return Prompt;
                }
                var added = body.Length == 0 ? text.Length : body.Length + 1 + text.Length;
                if (added > MaxBody)
                    return $"内容は全体で{MaxBody}文字までです（あと{System.Math.Max(0, MaxBody - body.Length - 1)}文字）。短くして送るか、「おわり」で確定してください。";
                if (body.Length > 0) body.Append('\n');
                body.Append(text);
                return $"受け取りました（{body.Length}/{MaxBody}文字）。続けて書くか、「おわり」と送ってください。";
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
}
