namespace TownOfHost.Modules;

/// <summary>
/// Android版でイントロの終わりを見つける判断だけを持つ (ゲームの部品には触らない)。
/// 初手会議の部屋では、読み込みの遅い端末でイントロ中に会議が始まることがある。
/// その時も終わりを必ず1回だけ知らせる。知らせないとキルボタンが試合の最後まで出ない (2026-12-25)
/// </summary>
public sealed class AndroidIntroEnd
{
    private bool seen;
    private bool done;

    /// <param name="inGame">試合中か</param>
    /// <param name="introShown">イントロが出ているか</param>
    /// <param name="introDestroyed">イントロ終了の処理か会議の開始が済んだか (試合ごとに偽へ戻る)</param>
    /// <param name="inTask">タスク中か</param>
    /// <returns>今、イントロ終了の処理を呼ぶなら真</returns>
    public bool Update(bool inGame, bool introShown, bool introDestroyed, bool inTask)
    {
        if (!inGame)
        {
            seen = done = false;
            return false;
        }
        if (!introDestroyed) done = false;
        if (done) return false;

        // 会議が終わってタスクへ戻ったのに、イントロの印が残っていることがあっても、そこで終わりとみなす
        if (introShown)
        {
            seen = true;
            if (!introDestroyed || !inTask) return false;
        }
        if (!seen) return false;

        seen = false;
        done = true;
        return true;
    }
}
