using UnityEngine;

namespace TownOfHost.Modules.Island;

/// <summary>機械の付け方。Wall = 壁に正面向き、Side = 絵のまま (横の壁や床に置く物)、Post = 1本足の台の上、Flat = 床に敷く、Hidden = 使わないので見せない</summary>
internal enum Mount { Wall, Side, Post, Flat, Hidden }

/// <summary>スケルドの機械を温泉街のどこに置くか。At は絵の真ん中、Use は使う時に立つ所の目安 (タスクの場所としてマップにも出る)</summary>
internal readonly record struct Machine(SystemTypes Room, TaskTypes Type, Mount Mount, Vector2 At, Vector2 Use);

// 看板は置かず、スケルドの本物の機械をそのまま使う (2026-12-25 ユーザーの指示)。
// 場所を変えたら ../island-map-20261225/machines_view.py で、絵の上での見え方を確かめる。
internal static class IslandMachines
{
    private static Machine Wall(SystemTypes room, TaskTypes type, float x, float y, float down = 0.5f) => new(room, type, Mount.Wall, new(x, y), new(x, y - down));
    private static Machine Side(SystemTypes room, TaskTypes type, float x, float y, float useX, float useY) => new(room, type, Mount.Side, new(x, y), new(useX, useY));
    private static Machine Post(SystemTypes room, TaskTypes type, float x, float y) => new(room, type, Mount.Post, new(x, y), new(x, y - 0.6f));

    internal static readonly Machine[] All =
    {
        // 宴会場
        Wall(SystemTypes.Cafeteria, TaskTypes.FixWiring, -24.26f, 41.2f),
        Wall(SystemTypes.Cafeteria, TaskTypes.UploadData, -10.74f, 41.2f),
        // おみやげ屋
        Wall(SystemTypes.Admin, TaskTypes.UploadData, -12.22f, 22.7f),
        Wall(SystemTypes.Admin, TaskTypes.FixWiring, -6.67f, 22.66f),
        Side(SystemTypes.Admin, TaskTypes.SwipeCard, -10.8f, 18.51f, -10.8f, 17.9f),
        // 駅
        Wall(SystemTypes.Storage, TaskTypes.FixWiring, -26.3f, 9.16f),
        // 厨房
        Wall(SystemTypes.LifeSupp, TaskTypes.DivertPower, -4.67f, 37.09f, 0.9f),
        // 射的屋
        Wall(SystemTypes.Weapons, TaskTypes.DivertPower, 22.22f, 23.16f),
        Wall(SystemTypes.Weapons, TaskTypes.UploadData, 21.11f, 23.16f),
        // 神社
        Wall(SystemTypes.Nav, TaskTypes.FixWiring, 7.04f, 44.96f),
        Wall(SystemTypes.Nav, TaskTypes.DivertPower, 20f, 44.96f),
        Post(SystemTypes.Nav, TaskTypes.UploadData, 5.93f, 41.24f),
        // 鉱山口
        Post(SystemTypes.Comms, TaskTypes.UploadData, 28.33f, 13.46f),
        // 発電機室
        Wall(SystemTypes.Electrical, TaskTypes.FixLights, -37f, -33.94f),
        Wall(SystemTypes.Electrical, TaskTypes.UploadData, -36.07f, -33.94f),
        Wall(SystemTypes.Electrical, TaskTypes.DivertPower, -32.87f, -33.94f),
        Wall(SystemTypes.Electrical, TaskTypes.CalibrateDistributor, -32.07f, -33.94f),
        Wall(SystemTypes.Electrical, TaskTypes.FixWiring, -31.3f, -33.94f),
        // 事務所
        Wall(SystemTypes.Security, TaskTypes.FixWiring, 31.67f, -29.14f),
        Wall(SystemTypes.Security, TaskTypes.DivertPower, 34.91f, -29.14f),
        // 湖・水晶の間・採掘場・鉱山口に電気の盤は合わないので、そこへ送るタスクごと外す (IslandTasks.NoPower)
        new(SystemTypes.LowerEngine, TaskTypes.DivertPower, Mount.Hidden, new(-30f, -6.75f), new(-30f, -6.75f)),
        new(SystemTypes.UpperEngine, TaskTypes.DivertPower, Mount.Hidden, new(-35.19f, -22.68f), new(-35.19f, -22.68f)),
        new(SystemTypes.Shields, TaskTypes.DivertPower, Mount.Hidden, new(15.37f, -30.09f), new(15.37f, -30.09f)),
        new(SystemTypes.Comms, TaskTypes.DivertPower, Mount.Hidden, new(35.74f, 14.39f), new(35.74f, 14.39f)),
        // 場所に合わない機械。タスクごと外す (IslandTasks.Unwanted)。宴会場・厨房・駅のゴミ捨てレバー、大浴場の健康診断の台と検査の機械
        new(SystemTypes.Cafeteria, TaskTypes.EmptyGarbage, Mount.Hidden, new(-17.41f, 30.68f), new(-17.41f, 30.68f)),
        new(SystemTypes.LifeSupp, TaskTypes.EmptyChute, Mount.Hidden, new(-1.85f, 30.68f), new(-1.85f, 30.68f)),
        new(SystemTypes.Storage, TaskTypes.EmptyChute, Mount.Hidden, new(-11.48f, 7.16f), new(-11.48f, 7.16f)),
        new(SystemTypes.MedBay, TaskTypes.SubmitScan, Mount.Hidden, new(-33.33f, 31.05f), new(-33.33f, 31.05f)),
        new(SystemTypes.MedBay, TaskTypes.InspectSample, Mount.Hidden, new(-30f, 31.05f), new(-30f, 31.05f)),
        // 通信のサボはこのステージに無い
        new(SystemTypes.Comms, TaskTypes.FixComms, Mount.Hidden, IslandMap.Radio, IslandMap.Radio),
    };

    internal static Machine? Of(SystemTypes room, TaskTypes type)
    {
        foreach (var machine in All) if (machine.Room == room && machine.Type == type) return machine;
        return null;
    }
}
