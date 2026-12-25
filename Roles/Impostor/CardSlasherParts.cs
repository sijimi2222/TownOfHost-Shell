using System;
using System.Collections.Generic;
using System.Linq;

namespace TownOfHost.Roles.Impostor;

/// <summary>カードの種類。通信で番号を送るので、並びを変えない</summary>
public enum SlashCard : byte
{
    None,
    ShortKill,
    CancelTeleport,
    SpeedUp,
    Shield,
    DoubleKill,
    Invisible,
    Vipe,
    Bomb,
    FakeDeath,
    Darkness,
    SelfDestruct,
    Counter,
    Toilet,
    ButtonBreak,
    Seeing,
    RandomShape,
    Decoy,
    Countdown,
}

public static class SlashCards
{
    public static readonly SlashCard[] All = Enum.GetValues(typeof(SlashCard)).Cast<SlashCard>().Where(c => c != SlashCard.None).ToArray();

    /// <summary>時間ではなく、次のキルまで続くカード(会議をまたいでも残る)</summary>
    public static bool UntilNextKill(SlashCard card) => card is SlashCard.ShortKill or SlashCard.CancelTeleport or SlashCard.Vipe;

    /// <summary>選んだ時に終わるカード(効果として残らない)</summary>
    public static bool Instant(SlashCard card) => card is SlashCard.Toilet or SlashCard.Decoy;

    public static string NameKey(SlashCard card) => "CardSlasherCard" + card;
}

/// <summary>
/// 今選べるカード。シェイプ画面には「自分以外の生きている人」が並ぶので、その人にカードを1枚ずつ持たせて見せる。
/// </summary>
public sealed class SlashCardHand
{
    readonly SortedDictionary<byte, SlashCard> slots = new();
    public IReadOnlyDictionary<byte, SlashCard> Slots => slots;
    public int Count => slots.Count;

    /// <summary>pool から重ならないように count 枚を選び、holders の先頭から1枚ずつ持たせる</summary>
    public void Deal(IEnumerable<SlashCard> pool, IReadOnlyList<byte> holders, int count, Func<int, int> random)
    {
        slots.Clear();
        var rest = pool.Distinct().ToList();
        var total = Math.Min(count, Math.Min(rest.Count, holders.Count));
        for (var i = 0; i < total; i++)
        {
            var pick = random(rest.Count);
            slots[holders[i]] = rest[pick];
            rest.RemoveAt(pick);
        }
    }

    /// <summary>カードを持たせた人が死んだ・抜けた時に、まだ持っていない人へ移す。変わったら true</summary>
    public bool MoveFrom(IReadOnlyList<byte> holders)
    {
        var changed = false;
        foreach (var gone in slots.Keys.Where(id => !holders.Contains(id)).ToArray())
        {
            var card = slots[gone];
            slots.Remove(gone);
            foreach (var id in holders)
            {
                if (slots.ContainsKey(id)) continue;
                slots[id] = card;
                break;
            }
            changed = true;
        }
        return changed;
    }

    public SlashCard At(byte playerId) => slots.TryGetValue(playerId, out var card) ? card : SlashCard.None;
    public void Set(byte playerId, SlashCard card) => slots[playerId] = card;
    public void Clear() => slots.Clear();
}

/// <summary>
/// 位置情報の番号の計算。ゲームは「前に受け取った番号より新しい番号」の位置だけを使う(NetHelpers.SidGreaterThan)。
/// 番号は 65536 で一周し、32767 先までが新しい扱いなので、
/// ・16383 先の番号で遠くへ置くと、本人が送ってくる普通の番号は古い扱いになり、置いた場所に居続ける
/// ・さらに 16383 ずつ2回進めると一周して、本人の普通の番号がまた新しい扱いになる
/// </summary>
public static class HideSid
{
    public const int Hop = 16383;

    /// <summary>隠す時と、隠し直す n 回目(0から)の番号</summary>
    public static ushort Hide(ushort last, int n) => (ushort)(last + Hop + n);
    /// <summary>元に戻す時に続けて送る2つの番号。n は隠し直した回数</summary>
    public static (ushort first, ushort second) Show(ushort last, int n) => ((ushort)(last + Hop * 2 + n), (ushort)(last + Hop * 3 + n));

    /// <summary>ゲーム本体の判定と同じ式</summary>
    public static bool Newer(ushort sid, ushort previous)
    {
        var limit = (ushort)(previous + 32767);
        return previous < limit ? sid > previous && sid <= limit : sid > previous || sid <= limit;
    }
}
