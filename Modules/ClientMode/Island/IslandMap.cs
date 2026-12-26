using UnityEngine;

namespace TownOfHost.Modules.Island;

// 温泉街ステージの間取り。形と場所は IslandMapData.cs (絵から自動で作る) にある。
// 地上は y が正、地下は y が負の所に、離して置く。通信で送れる座標は ±50 までなので、その中に収める。
internal static partial class IslandMap
{
    /// <summary>タスクのある部屋。Id はスケルドの部屋をそのまま使い、名前だけ変える。Center は名前を出す所、Outline は部屋の形 (x, y, x, y …)</summary>
    internal sealed record Room(SystemTypes Id, bool Under, Vector2 Center, string Japanese, string English, Vector2[] Spots, float[] Outline);
    /// <summary>タスクのない場所と道。ゲームの部屋の番号は無いので、名前を出すだけ。At が無ければマップには名前を出さない</summary>
    internal sealed record Place(bool Under, string Japanese, string English, Vector2? At, float[] Outline);
    /// <summary>ベント。同じ Group どうしだけがつながる</summary>
    internal sealed record Spot(int Group, bool Under, Vector2 At);
    /// <summary>地上と地下をつなぐ入口。口に触れると、反対側の Exit に出る</summary>
    internal sealed record Entrance(string Name, Vector2 Top, Vector2 TopExit, Vector2 Bottom, Vector2 BottomExit, Vector2 RockTop, Vector2 RockBottom);

    internal const float EntranceRadius = 0.6f;

    internal static bool IsUnder(Vector2 position) => position.y < 0f;

    internal static Room RoomOf(SystemTypes id)
    {
        foreach (var room in Rooms) if (room.Id == id) return room;
        return null;
    }

    /// <summary>タスクのない場所の中にいれば、その場所</summary>
    internal static Place PlaceAt(Vector2 position)
    {
        foreach (var place in Places) if (place.Under == IsUnder(position) && Inside(place.Outline, position)) return place;
        return null;
    }

    internal static bool Inside(float[] outline, Vector2 position)
    {
        bool inside = false;
        for (int i = 0, j = outline.Length - 2; i < outline.Length; j = i, i += 2)
        {
            float x = outline[i], y = outline[i + 1], px = outline[j], py = outline[j + 1];
            if (y > position.y != py > position.y && position.x < (px - x) * (position.y - y) / (py - y) + x) inside = !inside;
        }
        return inside;
    }

    /// <summary>部屋の中の、index 番目の置き場。用意した数を超えたら、少しずらして並べる</summary>
    internal static Vector2 SpotOf(Room room, int index)
    {
        var spot = room.Spots[index % room.Spots.Length];
        int lap = index / room.Spots.Length;
        return lap == 0 ? spot : new Vector2(spot.x + (lap % 2 == 1 ? 0.45f : -0.45f), spot.y);
    }

    // 温泉街だけのタスクの場所 (絵の、つるはし・布団・鉄砲・トロッコ)
    internal static readonly Vector2 OreTask = new(15.44f, -25.86f), FutonTask = new(-38.13f, 20.98f), ShootingTask = new(19.48f, 19.83f), MinecartTask = new(24.8f, -43.81f),
        OnsenTask = new(-35.85f, 40.46f), KeyTask = new(-0.09f, 18.79f), MushroomTask = new(7.41f, -10.12f), ChestTask = new(33.3f, -14.27f), GraveTask = new(26.59f, 33.01f),
        FishingTask = new(-18.26f, -12.42f), CrystalTask = new(-28.85f, -24.83f), PrayerTask = new(12.94f, 41.12f), GeneratorTask = new(-35.17f, -38.88f), CookingTask = new(-5.93f, 35.48f);

    /// <summary>触れている入口の番号。なければ -1</summary>
    internal static int EntranceAt(Vector2 position)
    {
        bool under = IsUnder(position);
        for (int i = 0; i < Entrances.Length; i++)
        {
            var mouth = under ? Entrances[i].Bottom : Entrances[i].Top;
            float x = position.x - mouth.x, y = position.y - mouth.y;
            if (x * x + y * y < EntranceRadius * EntranceRadius) return i;
        }
        return -1;
    }
}
