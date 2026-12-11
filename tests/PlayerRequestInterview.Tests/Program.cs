using TownOfHost.Modules;
using Step = TownOfHost.Modules.PlayerRequestInterview.Step;

int pass = 0, fail = 0;
void Test(string name, Action body)
{
    try { body(); pass++; Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { fail++; Console.WriteLine($"FAIL {name}: {e.Message}"); }
}
void Check(bool ok, string msg = "") { if (!ok) throw new Exception(msg); }

Test("役職の提案を分けて書いて送信できる", () =>
{
    var i = new PlayerRequestInterview();
    Check(i.Current == Step.Category);
    i.Answer("１"); Check(i.Current == Step.Title && i.CategoryKey == "role");
    i.Answer("新役職"); Check(i.Current == Step.Body && i.Prompt.Contains("勝利条件"));
    i.Answer("能力：入れ替え"); i.Answer("勝利条件：生存");
    Check(i.Current == Step.Body && i.Body == "能力：入れ替え\n勝利条件：生存", i.Body);
    i.Answer("おわり"); Check(i.Current == Step.Confirm && i.Prompt.Contains("名前"));
    i.Answer("はい"); Check(i.Confirmed && i.Current == Step.Finished);
});
Test("種類は1〜3以外を受け付けない", () =>
{
    var i = new PlayerRequestInterview();
    i.Answer("4"); Check(i.Current == Step.Category);
    i.Answer("役職"); Check(i.Current == Step.Category);
    i.Answer("3"); Check(i.CategoryKey == "other" && i.CategoryLabel == "その他");
});
Test("本文なしでおわりにできない", () =>
{
    var i = new PlayerRequestInterview();
    i.Answer("2"); i.Answer("件名"); i.Answer("おわり");
    Check(i.Current == Step.Body);
});
Test("件名・本文の長さ上限", () =>
{
    var i = new PlayerRequestInterview();
    i.Answer("2"); i.Answer(new string('a', 81)); Check(i.Current == Step.Title);
    i.Answer("t");
    i.Answer(new string('b', 1000)); i.Answer(new string('c', 600));
    Check(i.Body.Length == 1000, i.Body.Length.ToString());
    i.Answer(new string('c', 499)); Check(i.Body.Length == 1500);
});
Test("いつでも中止・確認でいいえ", () =>
{
    var i = new PlayerRequestInterview();
    i.Answer("1"); i.Answer("やめる"); Check(i.Canceled && !i.Confirmed && i.Current == Step.Finished);
    var j = new PlayerRequestInterview();
    j.Answer("1"); j.Answer("t"); j.Answer("b"); j.Answer("おわり"); j.Answer("いいえ");
    Check(j.Canceled && !j.Confirmed);
});

Console.WriteLine($"RESULT {pass} passed, {fail} failed");
return fail == 0 ? 0 : 1;
