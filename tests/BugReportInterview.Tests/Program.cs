using TownOfHost.Modules;
using Step = TownOfHost.Modules.BugReportInterview.Step;

int pass = 0, fail = 0;
void Test(string name, Action body)
{
    try { body(); pass++; Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { fail++; Console.WriteLine($"FAIL {name}: {e.Message}"); }
}
void Check(bool ok, string msg = "") { if (!ok) throw new Exception(msg); }

Test("ログありの全手順で送信可能になる", () =>
{
    var i = new BugReportInterview(true);
    Check(i.Current == Step.Title);
    i.Answer("会議が開かない"); Check(i.Current == Step.What);
    i.Answer("初手ボタンで止まる"); Check(i.Current == Step.Repro);
    i.Answer("なし"); Check(i.Current == Step.Attach);
    i.Answer("はい"); Check(i.Current == Step.Confirm && i.Attach);
    var r = i.Answer("はい");
    Check(i.Confirmed && !i.Canceled && i.Current == Step.Finished, r);
    Check(i.Title == "会議が開かない");
    Check(i.BuildDescription().Contains("初手ボタンで止まる") && i.BuildDescription().Contains("なし"));
});
Test("ログなしでは添付の質問を飛ばす", () =>
{
    var i = new BugReportInterview(false);
    i.Answer("a"); i.Answer("b"); i.Answer("c");
    Check(i.Current == Step.Confirm && !i.Attach);
    Check(!i.Prompt.Contains("試合ログ："));
});
Test("添付にいいえで添付しない", () =>
{
    var i = new BugReportInterview(true);
    i.Answer("a"); i.Answer("b"); i.Answer("c"); i.Answer("いいえ");
    Check(i.Current == Step.Confirm && !i.Attach);
});
Test("はい・いいえ以外は同じ質問に留まる", () =>
{
    var i = new BugReportInterview(true);
    i.Answer("a"); i.Answer("b"); i.Answer("c");
    i.Answer("たぶん"); Check(i.Current == Step.Attach);
    i.Answer("はい"); i.Answer("わからん"); Check(i.Current == Step.Confirm && !i.Confirmed);
});
Test("確認でいいえなら送信しない", () =>
{
    var i = new BugReportInterview(false);
    i.Answer("a"); i.Answer("b"); i.Answer("c"); i.Answer("いいえ");
    Check(i.Current == Step.Finished && !i.Confirmed && i.Canceled);
});
Test("途中のやめるで中止", () =>
{
    var i = new BugReportInterview(true);
    i.Answer("a"); i.Answer("やめる");
    Check(i.Current == Step.Finished && i.Canceled && !i.Confirmed);
});
Test("件名が長すぎると進まない", () =>
{
    var i = new BugReportInterview(true);
    i.Answer(new string('あ', BugReportInterview.MaxTitle + 1));
    Check(i.Current == Step.Title && i.Title == "");
    i.Answer(new string('あ', BugReportInterview.MaxTitle));
    Check(i.Current == Step.What);
});
Test("本文が上限を超えると進まない", () =>
{
    var i = new BugReportInterview(true);
    i.Answer("a");
    i.Answer(new string('x', BugReportInterview.MaxDescription));
    Check(i.Current == Step.What && i.What == "");
    i.Answer(new string('x', 1500)); Check(i.Current == Step.Repro);
    i.Answer(new string('y', 300)); Check(i.Current == Step.Repro && i.Repro == "");
    i.Answer("なし"); Check(i.Current == Step.Attach);
    Check(i.BuildDescription().Length <= BugReportInterview.MaxDescription);
});
Test("空の回答は同じ質問を返す", () =>
{
    var i = new BugReportInterview(true);
    var r = i.Answer("   ");
    Check(i.Current == Step.Title && r == i.Prompt);
});
Test("前後の空白を取り除く", () =>
{
    var i = new BugReportInterview(false);
    i.Answer("  件名  "); Check(i.Title == "件名");
});
Test("終了後の回答は無視", () =>
{
    var i = new BugReportInterview(false);
    i.Answer("やめる"); Check(i.Answer("a") == "" && i.Title == "");
});

Console.WriteLine($"{pass} passed, {fail} failed");
return fail == 0 ? 0 : 1;
