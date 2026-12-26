using System.Linq;
using System.Text;
using UnityEngine;

namespace TownOfHost.Modules;

/// <summary>
/// 見た目用ダミー(名前欄の文字で絵を出すもの)の体を、MODなし(スマホなど)の人から見えなくするための仕組み。
/// MODなしの画面では、ダミーの体が「見ている人自身の姿」で描かれてしまい、体だけを消す送信は無い。
/// そこで絵の後ろに大きな空行を足して文字だけを体から遠く(約44)離し、体は視界の外(影の中)に置く。
/// 絵を出したい位置に合わせるため、絵の行だけの範囲を測って体の置き場所を決める(TryMeasure)。
/// 2026-12-14 火薬師で実機確認：400%・8行=3.58、1000%・12行=11.50、2000%・15行=27.70 まで離れ、
/// 2000%・24行(約44)で体が見えなくなった。名前の上限(800バイト)を節約するため、同じ距離を 4800%・10行 で出す。
/// </summary>
public static class NameArtLift
{
    /// <summary>文字の大きさ1%の時の、1マス(0.8em)の幅(ワールド)。実際のログの列車(90%、13マスで1.55・16マスで1.89)から。
    /// クライアントモードでは文字を測れないので、当たる範囲をホストモードに合わせるために使う</summary>
    public const float CellPerPercent = 0.0013f;

    const string Open = "<size=4800%>";
    const int Lines = 10;
    const string Tail = "<#0000>.";   // 最後の空行も行として数えさせるための透明な点(閉じタグは省いてバイトを節約)

    /// <summary>絵の後ろに空行を足す。上限を超える時は足さない(体は見えるが、名前を送れないよりよい)</summary>
    public static string Wrap(string art)
    {
        if (string.IsNullOrEmpty(art)) return art ?? "";
        var lifted = art + Open + new string('\n', Lines) + Tail;
        if (Encoding.UTF8.GetByteCount(lifted) > NetworkSafety.NameByteLimit)
        {
            Logger.Warn($"絵が大きく、体を離す空行を足せませんでした({Encoding.UTF8.GetByteCount(art)}バイト)", nameof(NameArtLift));
            return art;
        }
        return lifted;
    }

    /// <summary>絵の行数(Wrap する前の文字)</summary>
    public static int ArtLines(string art) => string.IsNullOrEmpty(art) ? 1 : art.Count(c => c == '\n') + 1;

    /// <summary>
    /// 名前欄の文字のうち、先頭から artLines 行(絵の部分)だけの範囲を測る。center はワールド座標、size はワールドの大きさ。
    /// 文字が見つからない時は全体の範囲を使う。測れなかった時は false
    /// </summary>
    public static bool TryMeasure(TMPro.TextMeshPro text, int artLines, out Vector2 center, out Vector2 size)
    {
        center = default;
        size = default;
        if (text == null) return false;
        text.ForceMeshUpdate(true, true);
        Vector3 localCenter, localSize;
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        var info = text.textInfo;
        if (info != null && info.characterInfo != null)
        {
            var count = System.Math.Min(info.characterCount, info.characterInfo.Length);
            for (var i = 0; i < count; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible || ch.lineNumber >= artLines) continue;
                minX = Mathf.Min(minX, ch.bottomLeft.x); minY = Mathf.Min(minY, ch.bottomLeft.y);
                maxX = Mathf.Max(maxX, ch.topRight.x); maxY = Mathf.Max(maxY, ch.topRight.y);
            }
        }
        if (minX <= maxX)
        {
            localCenter = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, 0f);
            localSize = new Vector3(maxX - minX, maxY - minY, 0f);
        }
        else
        {
            var bounds = text.textBounds;
            if (bounds.size.x <= 0f) return false;
            localCenter = bounds.center;
            localSize = bounds.size;
        }
        center = text.transform.TransformPoint(localCenter);
        var world = text.transform.TransformVector(localSize);
        size = new Vector2(Mathf.Abs(world.x), Mathf.Abs(world.y));
        return true;
    }

    /// <summary>TryMeasure の結果を、ダミーの位置から見た絵の中心のずれにする</summary>
    public static bool TryMeasureOffset(PlayerControl dummy, int artLines, out Vector2 offset, out Vector2 size)
    {
        offset = default;
        size = default;
        var text = dummy?.cosmetics?.nameText;
        if (text == null || !TryMeasure(text, artLines, out var center, out size)) return false;
        offset = center - (Vector2)dummy.transform.position;
        return true;
    }
}
