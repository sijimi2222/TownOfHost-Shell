// 温泉街ステージの間取りとサボの決まりを、本物のデータで確かめる
using TownOfHost.Modules.Island;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } public override string ToString() => $"({x}, {y})"; }
    public struct Rect
    {
        public float xMin, yMin, width, height;
        public Rect(float x, float y, float w, float h) { xMin = x; yMin = y; width = w; height = h; }
        public float xMax => xMin + width; public float yMax => yMin + height;
    }
    public static class Mathf { public static float Clamp01(float v) => Math.Clamp(v, 0f, 1f); }
}
public enum TaskTypes { SubmitScan, FuelEngines, StartReactor, SwipeCard, UploadData, InspectSample, EmptyChute, EmptyGarbage, AlignEngineOutput, FixWiring, CalibrateDistributor, DivertPower, FixLights, CleanO2Filter, FixComms, StabilizeSteering }
public enum SystemTypes { Hallway, Storage, Cafeteria, Reactor, UpperEngine, Nav, Admin, Electrical, LifeSupp, Shields, MedBay, Security, Weapons, LowerEngine, Comms }

internal static class Program
{
    const float Body = 0.23f, Cell = 0.1f, Edge = 50f;
    static int passed, failed;
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static void Test(string name, Action run)
    {
        try { run(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception e) { failed++; Console.WriteLine($"FAIL {name}: {e.Message}"); }
    }
    static float Distance(Vector2 a, Vector2 b) => MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

    // 壁の線に触れるマスを塗り、残った所を歩いて広げる。ゲームの当たり判定と同じ「線」だけを使う
    static readonly int Size = (int)(Edge * 2 / Cell);
    static int At(float v) => (int)((v + Edge) / Cell);
    static bool[,] Walls()
    {
        var wall = new bool[Size, Size];
        foreach (var loop in IslandMap.Walls)
            for (int i = 0; i < loop.Length; i += 2)
            {
                int k = (i + 2) % loop.Length; float dx = loop[k] - loop[i], dy = loop[k + 1] - loop[i + 1];
                int steps = Math.Max(1, (int)(MathF.Sqrt(dx * dx + dy * dy) / 0.05f)), r = (int)(Body / Cell) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    float x = loop[i] + dx * s / steps, y = loop[i + 1] + dy * s / steps;
                    for (int a = -r; a <= r; a++) for (int b = -r; b <= r; b++)
                    {
                        int cx = At(x) + a, cy = At(y) + b;
                        float ox = (cx + .5f) * Cell - Edge - x, oy = (cy + .5f) * Cell - Edge - y;
                        if (ox * ox + oy * oy < Body * Body) wall[cx, cy] = true;
                    }
                }
            }
        return wall;
    }
    static bool[,] Walk(bool[,] wall, Vector2 from)
    {
        var seen = new bool[Size, Size]; var next = new Queue<(int, int)>(); next.Enqueue((At(from.x), At(from.y)));
        Check(!wall[At(from.x), At(from.y)], $"{from} は壁の中");
        while (next.Count > 0)
        {
            var (x, y) = next.Dequeue(); if (x < 0 || y < 0 || x >= Size || y >= Size) throw new Exception($"{from} から外へ出られる");
            if (seen[x, y] || wall[x, y]) continue; seen[x, y] = true;
            next.Enqueue((x + 1, y)); next.Enqueue((x - 1, y)); next.Enqueue((x, y + 1)); next.Enqueue((x, y - 1));
        }
        return seen;
    }
    static bool Near(bool[,] area, Vector2 p, float reach)
    {
        int r = (int)(reach / Cell) + 1;
        for (int a = -r; a <= r; a++) for (int b = -r; b <= r; b++)
        {
            int x = At(p.x) + a, y = At(p.y) + b;
            if (x >= 0 && y >= 0 && x < Size && y < Size && area[x, y] && Distance(p, new((x + .5f) * Cell - Edge, (y + .5f) * Cell - Edge)) <= reach) return true;
        }
        return false;
    }

    static string Repo()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "TownOfHost.csproj"))) folder = Path.GetDirectoryName(folder.TrimEnd('/', '\\'));
        return folder;
    }

    static void Main()
    {
        var wall = Walls(); var hall = new Vector2(IslandMap.Spawn.x - 1.6f, IslandMap.Spawn.y);
        bool[,] up = null, down = null;
        Test("the town and the caves are closed areas", () => { up = Walk(wall, hall); down = Walk(wall, IslandMap.Entrances[1].BottomExit); });
        bool Reach(Vector2 p, float d) => Near(IslandMap.IsUnder(p) ? down : up, p, d);
        Test("every task spot, panel and vent can be reached on foot", () =>
        {
            foreach (var room in IslandMap.Rooms)
            {
                Check(IslandMap.IsUnder(room.Center) == room.Under, room.Japanese + " の階");
                for (int i = 0; i < room.Spots.Length * 2; i++) Check(Reach(IslandMap.SpotOf(room, i), .9f), $"{room.Japanese} {i}");
            }
            foreach (var p in new[] { IslandMap.TideUp, IslandMap.TideDown, IslandMap.Lights, IslandMap.Radio, IslandMap.ButtonUse }) Check(Reach(p, .8f), $"操作盤 {p}");
            foreach (var vent in IslandMap.Vents) Check(IslandMap.IsUnder(vent.At) == vent.Under && Reach(vent.At, .15f), $"ベント {vent.At}");
        });
        Test("nothing stands in front of a doorway", () =>
        {
            // 遠回りで行ける部屋は「行けるか」だけでは気づけないので、扉ごとに、まっすぐ通れる幅を見る
            Check(IslandMap.Doorways.Length == 56, "数 " + IslandMap.Doorways.Length);
            foreach (var (a, b) in IslandMap.Doorways)
            {
                float dx = b.x - a.x, dy = b.y - a.y, length = MathF.Sqrt(dx * dx + dy * dy); int steps = (int)(length / .1f);
                for (int side = -1; side <= 1; side++) for (int i = 0; i <= steps; i++)
                {
                    var p = new Vector2(a.x + dx * i / steps - dy / length * side * .25f, a.y + dy * i / steps + dx / length * side * .25f);
                    Check(Reach(p, .12f), $"扉の前に物がある {p}");
                }
            }
        });
        Test("the meeting button is on the stage and pressed from the front", () => Check(!Reach(IslandMap.Button, .1f) && Reach(IslandMap.ButtonUse, .3f) && Distance(IslandMap.Button, IslandMap.ButtonUse) < 1f
            && IslandMap.Inside(IslandMap.RoomOf(SystemTypes.Cafeteria).Outline, IslandMap.Button), "会議ボタン"));
        Test("the admin table and the four cameras are where they should be", () =>
        {
            Check(Reach(IslandMap.Admin, .3f) && IslandMap.Inside(IslandMap.RoomOf(SystemTypes.Admin).Outline, IslandMap.Admin) && Distance(IslandMap.Admin, IslandObjects.Admin) < 1.3f, "アドミン");
            Check(Reach(IslandMap.Camera, .3f) && IslandMap.Inside(IslandMap.RoomOf(SystemTypes.Security).Outline, IslandMap.Camera) && Distance(IslandMap.Camera, IslandObjects.Screens) < 1.3f, "カメラの画面");
            foreach (var m in IslandMachines.All) Check(m.Mount == Mount.Hidden || Distance(m.Use, IslandMap.Admin) > .8f && Distance(m.Use, IslandMap.Camera) > .8f, $"{m.Room} {m.Type} が近すぎる");
            string[] seen = { "長い廊下", "足湯通り", null, "大トンネル" };
            Check(IslandMap.Cameras.Length == 4, "数");
            for (int i = 0; i < 4; i++)
            {
                var (at, look) = IslandMap.Cameras[i];
                Check(IslandMap.IsUnder(at) == IslandMap.IsUnder(look) && Distance(at, look) < 6f, "付ける所 " + i);
                Check(seen[i] == null ? IslandMap.Inside(IslandMap.RoomOf(SystemTypes.Storage).Outline, look) : IslandMap.PlaceAt(look)?.Japanese == seen[i], "映す所 " + i);
            }
        });
        Test("nobody can spawn inside a wall", () => { for (int i = 0; i < 15; i++) Check(Reach(new(IslandMap.Spawn.x + 1.6f * MathF.Cos(i * MathF.PI * 2 / 15), IslandMap.Spawn.y + 1.6f * MathF.Sin(i * MathF.PI * 2 / 15)), .25f), "場所 " + i); });
        Test("each entrance leads to the other floor and does not send people straight back", () =>
        {
            for (int i = 0; i < IslandMap.Entrances.Length; i++)
            {
                var e = IslandMap.Entrances[i];
                Check(!IslandMap.IsUnder(e.Top) && !IslandMap.IsUnder(e.TopExit) && IslandMap.IsUnder(e.Bottom) && IslandMap.IsUnder(e.BottomExit), e.Name + " の階");
                Check(IslandMap.EntranceAt(e.Top) == i && IslandMap.EntranceAt(e.Bottom) == i, e.Name + " の口");
                Check(IslandMap.EntranceAt(e.TopExit) < 0 && IslandMap.EntranceAt(e.BottomExit) < 0, e.Name + " の出口が口の中");
                Check(Reach(e.Top, IslandMap.EntranceRadius - .1f) && Reach(e.Bottom, IslandMap.EntranceRadius - .1f), e.Name + " の口に届かない");
                Check(Reach(e.TopExit, .15f) && Reach(e.BottomExit, .15f), e.Name + " の出口が壁の中");
                Check(Reach(e.RockTop, .9f) && Reach(e.RockBottom, .9f), e.Name + " の岩に届かない");
            }
        });
        Test("everything fits in the positions the game can send", () =>
        {
            foreach (var loop in IslandMap.Walls) foreach (float v in loop) Check(MathF.Abs(v) < 49f, "範囲外 " + v);
            // 画面は人の上下 3 まで見える。歩ける所の端に立っても、もう片方の階の絵が入らないこと
            var ys = IslandMap.Walls.SelectMany(l => l.Where((_, i) => i % 2 == 1)).ToArray(); float low = ys.Where(y => y > 0).Min(), high = ys.Where(y => y < 0).Max();
            Check(low - 3f > IslandMap.Pictures[1].yMax && high + 3f < IslandMap.Pictures[0].yMin && low - high > 8f, $"地上と地下が近すぎて、画面に両方見える {low} {high}");
        });
        Test("both floors use their own vents, 14 in total", () => Check(IslandMap.Vents.Length == 14 && IslandMap.Vents.Count(v => !v.Under) >= 3 && IslandMap.Vents.Count(v => v.Under) >= 3, "ベントの数"));
        Test("vents connect only inside a group on the same floor", () =>
        {
            foreach (var group in IslandMap.Vents.GroupBy(v => v.Group))
                Check(group.Count() is 2 or 3 && group.Select(v => v.Under).Distinct().Count() == 1, "組 " + group.Key);
        });
        Test("every place has a name, and tasks are inside their own room", () =>
        {
            foreach (var room in IslandMap.Rooms)
            {
                Check(IslandMap.Inside(room.Outline, room.Center), room.Japanese + " の名前が部屋の外");
                foreach (var p in room.Spots) Check(IslandMap.Inside(room.Outline, p), $"{room.Japanese} {p} が部屋の外");
            }
            foreach (var place in IslandMap.Places) if (place.At is Vector2 at) Check(IslandMap.PlaceAt(at) == place, place.Japanese);
            Check(IslandMap.PlaceAt(IslandMap.TideUp)?.Japanese == "足湯通り" && IslandMap.RoomOf(SystemTypes.Electrical).Japanese == "発電機室" && IslandMap.Inside(IslandMap.RoomOf(SystemTypes.Electrical).Outline, IslandMap.TideDown), "源泉の栓の場所と、案内の文字が違う");
            var names = IslandMap.Rooms.Select(r => r.Japanese).Concat(IslandMap.Places.Select(p => p.Japanese)).ToArray();
            Check(names.Distinct().Count() == names.Length, "名前の重なり");
        });
        Test("the pictures match the stage", () =>
        {
            string folder = Path.Combine(Repo(), "Resources", "ClientMode", "Island");
            (int W, int H) Size(string file)
            {
                var b = File.ReadAllBytes(Path.Combine(folder, file));
                for (int i = 2; i < b.Length - 9; i += 2 + (b[i + 2] << 8 | b[i + 3])) if (b[i + 1] is 0xC0 or 0xC2) return (b[i + 7] << 8 | b[i + 8], b[i + 5] << 8 | b[i + 6]);
                throw new Exception(file);
            }
            for (int f = 0; f < 2; f++)
            {
                string name = f == 0 ? "Surface" : "Under"; var p = IslandMap.Pictures[f]; var v = IslandMap.MapViews[f];
                int w = (int)MathF.Round(p.width / 4 * IslandMap.PictureDensity), h = (int)MathF.Round(p.height / 2 * IslandMap.PictureDensity);
                for (int i = 0; i < 8; i++)
                {
                    var (tw, th) = Size($"{name}{i}.jpg");
                    Check(tw % 4 == 0 && th % 4 == 0 && tw <= 4096 && th <= 4096 && tw - w is >= 4 and < 8 && th - h is >= 4 and < 8, $"{name}{i} {tw}x{th} ({w}x{h})");
                }
                var (mw, mh) = Size(name + "Map.jpg");
                Check(mw % 4 == 0 && mh % 4 == 0 && MathF.Abs((float)mw / mh - v.width / v.height) < .01f, name + "Map");
            }
        });
        Test("the map screen stays inside the pictures", () =>
        {
            for (int i = 0; i < 2; i++)
            {
                var (v, p) = (IslandMap.MapViews[i], IslandMap.Pictures[i]);
                Check(v.xMin >= p.xMin && v.yMin >= p.yMin && v.xMax <= p.xMax && v.yMax <= p.yMax, "階 " + i);
                foreach (var room in IslandMap.Rooms.Where(r => r.Under == (i == 1))) for (int k = 0; k < room.Outline.Length; k += 2)
                    Check(room.Outline[k] > v.xMin && room.Outline[k] < v.xMax && room.Outline[k + 1] > v.yMin && room.Outline[k + 1] < v.yMax, room.Japanese + " がマップの外");
            }
        });
        Test("every room of The Skeld has a place", () => { foreach (SystemTypes id in Enum.GetValues(typeof(SystemTypes))) Check(id == SystemTypes.Hallway || IslandMap.RoomOf(id) != null, id.ToString()); Check(IslandMap.Rooms.Select(r => r.Id).Distinct().Count() == 14, "重なり"); });
        Test("the hot spring starts as puddles and slows people only when it is deep", () =>
        {
            using var file = File.OpenRead(Path.Combine(Repo(), "Resources", "ClientMode", "Island", "UnderFloor.bin")); var floor = new IslandFloor(file);
            float Level(float s) => IslandRules.WaterLevel(s); const float All = IslandRules.TideSeconds;
            for (float s = All; s > 0; s -= .5f) Check(Level(s - .5f) > Level(s), "減った");
            Check(Level(10000) == Level(All) && Level(-1) == Level(0), "両端");
            var cells = floor.Cells.Where(c => c > 0).ToArray(); float Wet(float s) => cells.Count(c => IslandFloor.Height(c) < Level(s)) / (float)cells.Length;
            // 広いマップに合わせて長くした分、同じ割合でゆっくり増える
            Console.WriteLine($"     水の広さ 始め {Wet(All):P0} 16秒 {Wet(All - 16):P0} 32秒 {Wet(All - 32):P0} 48秒 {Wet(All - 48):P0}");
            Check(Wet(All) is > .02f and < .15f && Wet(All - 16) is > .15f and < .6f && Wet(All - 48) > .99f && Wet(0) == 1f, "広がり方");
            Check(Level(All - 24) < IslandRules.SlowDepth && MathF.Abs(IslandRules.SlowDepth - IslandRules.BodyHeight / 3f) < .001f && Level(0) - IslandFloorData.Highest > IslandRules.SlowDepth, "遅くなる深さ");
            foreach (var room in IslandMap.Rooms) foreach (var p in room.Spots) Check(floor.Depth(p, Level(0)) > .5f == room.Under, room.Japanese + " " + p);
            foreach (var place in IslandMap.Places) if (place.At is Vector2 at && !place.Under) Check(floor.Depth(at, 9f) == 0f, place.Japanese);
        });
        Test("a cave-in blocks two entrances and leaves the others open", () =>
        {
            int all = IslandMap.Entrances.Length;
            for (int open = 0; open < all; open++)
            {
                Check(Enumerable.Range(0, all).Count(e => IslandRules.IsBlocked(e, open, false, false)) == 2 && !IslandRules.IsBlocked(open, open, false, false), "数");
                int first = IslandRules.BlockedEntrance(0, open), second = IslandRules.BlockedEntrance(1, open);
                Check(!IslandRules.IsBlocked(first, open, true, false) && IslandRules.IsBlocked(second, open, true, false), "片方だけどかす");
                Check(!IslandRules.IsBlocked(second, open, false, true) && IslandRules.IsBlocked(first, open, false, true), "もう片方");
            }
        });
        Test("an unused sabotage never counts as finished", () => Check(!IslandRules.TimeUp(float.NaN) && !IslandRules.TimeUp(10000f) && !IslandRules.TimeUp(.1f) && IslandRules.TimeUp(0f) && IslandRules.TimeUp(-3f), "時間"));
        Test("the picker pictures take the size of the originals", () =>
        {
            foreach (var (w, h) in new[] { (5f, 2f), (2f, 2f), (1f, 3f) })
            {
                var (area, pixels) = IslandRules.Fit(1050, 490, w, h, true);
                Check(MathF.Abs(area.width / pixels - w) < .001f && MathF.Abs(area.height / pixels - h) < .001f, "枠と違う大きさ");
                Check(area.xMin >= -.001f && area.yMin >= -.001f && area.xMax <= 1050.001f && area.yMax <= 490.001f, "絵の外を使っている");
                (area, pixels) = IslandRules.Fit(960, 368, w, h, false);
                Check(area.width == 960 && area.height == 368 && 960 / pixels <= w + .001f && 368 / pixels <= h + .001f, "枠からはみ出す");
            }
        });
        Vector2[] own = { IslandMap.OreTask, IslandMap.FutonTask, IslandMap.ShootingTask, IslandMap.MinecartTask, IslandMap.OnsenTask, IslandMap.KeyTask, IslandMap.MushroomTask, IslandMap.ChestTask, IslandMap.GraveTask, IslandMap.FishingTask, IslandMap.CrystalTask, IslandMap.PrayerTask, IslandMap.GeneratorTask, IslandMap.CookingTask };
        Test("the town's own tasks are on their things", () =>
        {
            foreach (var p in own) Check(Reach(p, .9f), $"{p} に届かない");
            Check(IslandMap.Inside(IslandMap.RoomOf(SystemTypes.Shields).Outline, own[0]) && IslandMap.PlaceAt(own[1])?.Japanese == "客室"
                && IslandMap.Inside(IslandMap.RoomOf(SystemTypes.Weapons).Outline, own[2]) && IslandMap.Inside(IslandMap.RoomOf(SystemTypes.Reactor).Outline, own[3]), "場所");
            foreach (var (p, at) in own.Zip(new[] { IslandObjects.Pickaxe, IslandObjects.Futons, IslandObjects.Gun, IslandObjects.Cart })) Check(Distance(p, at) < .3f, $"{p} と絵の場所が違う");
            string[] places = { "露天風呂", "玄関", "キノコの洞", "お宝の間", "墓地" }; Vector2[] things = { IslandObjects.Bath, IslandObjects.Desk, IslandObjects.Mushroom, IslandObjects.Chest, IslandObjects.Grave };
            for (int i = 0; i < 5; i++) Check(IslandMap.PlaceAt(own[i + 4])?.Japanese == places[i] && Distance(own[i + 4], things[i]) < (i == 0 ? 2.3f : .6f), places[i]);
            SystemTypes[] ids = { SystemTypes.LowerEngine, SystemTypes.UpperEngine, SystemTypes.Nav, SystemTypes.Electrical, SystemTypes.LifeSupp }; Vector2[] rest = { IslandObjects.Rod, IslandObjects.Crystal, IslandObjects.Shrine, IslandObjects.Generator, IslandObjects.Pot };
            for (int i = 0; i < 5; i++) Check(IslandMap.Inside(IslandMap.RoomOf(ids[i]).Outline, own[i + 9]) && Distance(own[i + 9], rest[i]) < 1.4f, $"{ids[i]} {own[i + 9]} {rest[i]}");
        });
        Test("every machine of The Skeld has its own place that can be reached", () =>
        {
            foreach (var m in IslandMachines.All)
            {
                Check(Reach(m.Use, .8f), $"{m.Room} {m.Type} に届かない"); Check(Distance(m.At, m.Use) < 1.7f && IslandMap.IsUnder(m.At) == IslandMap.RoomOf(m.Room).Under, $"{m.Room} {m.Type} の場所");
                foreach (var n in IslandMachines.All) Check(m == n || Distance(m.At, n.At) > .45f, $"{m.Type} と {n.Type} が重なる");
                Check(IslandMachines.All.Count(n => n.Room == m.Room && n.Type == m.Type) == 1 && own.All(p => Distance(p, m.Use) > .8f), $"{m.Room} {m.Type}");
            }
            // 場所に合わない物は、置かずに別のタスクか「送らない」にする (2026-12-25 ユーザーの指摘)
            foreach (var t in new[] { TaskTypes.FuelEngines, TaskTypes.AlignEngineOutput, TaskTypes.StabilizeSteering, TaskTypes.StartReactor, TaskTypes.CleanO2Filter }) Check(IslandMachines.All.All(m => m.Type != t), t + " が残っている");
            Check(IslandMachines.All.Count(m => m.Mount == Mount.Hidden && m.Type == TaskTypes.DivertPower) == 4 && IslandMachines.All.All(m => m.Mount != Mount.Post || m.Type == TaskTypes.UploadData), "台の上はダウンロードだけ");
            Check(IslandMachines.All.All(m => m.Room != SystemTypes.LifeSupp || m.Mount == Mount.Hidden || m.Type is not (TaskTypes.EmptyChute or TaskTypes.CleanO2Filter)), "厨房に機械が残っている");
            // いらないと言われた物 (2026-12-26): 大浴場の健康診断と検査、宴会場と駅のゴミ捨てレバー
            foreach (var t in new[] { TaskTypes.SubmitScan, TaskTypes.InspectSample, TaskTypes.EmptyGarbage, TaskTypes.EmptyChute }) Check(IslandMachines.All.All(m => m.Type != t || m.Mount == Mount.Hidden), t + " が残っている");
            // スケルドにある数 (2026-12-25 にゲームのファイルで確認)
            int Count(TaskTypes t) => IslandMachines.All.Count(m => m.Type == t);
            Check(Count(TaskTypes.FixWiring) == 6 && Count(TaskTypes.UploadData) == 6 && Count(TaskTypes.DivertPower) == 9 && IslandMachines.All.Length == 30, "数 " + IslandMachines.All.Length);
        });
        Test("every picture of the tasks exists", () =>
        {
            foreach (var (name, r) in IslandTaskArt.Parts) Check(r.X >= 0 && r.Y >= 0 && r.X + r.W <= IslandTaskArt.Width && r.Y + r.H <= IslandTaskArt.Height, name);
            foreach (var name in new[] { "FutonRoom", "Stall", "Mine", "Onsen", "KeyRack", "Glade", "Chest", "Grave", "Lake", "Geode", "Shrine", "Kitchen" }) Check(IslandTaskArt.Parts[name].W == IslandTaskRules.Width && IslandTaskArt.Parts[name].H == IslandTaskRules.Height, name + " の大きさ");
        });
        Test("the futons go into the closet only when folded", () =>
        {
            var hand = new Hand(new FutonRules(), "futon"); hand.Save();
            hand.Tap(422, 400); Check(hand.Has("FutonBlue0"), "枕がのったままたためた");
            hand.Drag(422, 200, 600, 300); Check(hand.Rules.Parts.Any(p => p.Image == "Pillow" && p.X == 422f), "外で離した枕が戻らない");
            hand.Drag(422, 200, 130, 400); hand.Drag(422, 400, 130, 150); Check(hand.Has("FutonBlue1") && !hand.Has("FutonBlue2"), "たたまずに運べた"); hand.Save();
            hand.Tap(422, 250); Check(hand.Has("FutonBlue2"), "たためない");
            hand.Drag(422, 215, 130, 150); hand.Drag(680, 200, 130, 420); hand.Save(); Check(!hand.Rules.Done, "早い");
            hand.Tap(680, 300); hand.Tap(680, 260); Check(!hand.Rules.Done, "早い"); hand.Drag(680, 215, 200, 100); hand.Save();
            Check(hand.Rules.Done, "終わらない");
            Check(hand.Rules.Parts.Select(p => (p.X, p.Y)).Distinct().Count() == hand.Rules.Parts.Count, "重なった");
        });
        Test("five prizes finish the shooting, misses do not", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new ShootingRules(seed); var hand = new Hand(rules, seed == 0 ? "shoot" : null); hand.Save();
                for (int i = 0; i < 8; i++) { hand.Tap(420, 90); hand.Wait(.6f); }
                Check(!rules.Done && Enumerable.Range(0, 9).All(rules.Standing), "外れで倒れた");
                int shots = 0;
                for (; !rules.Done && shots < 9; shots++)
                {
                    int target = Enumerable.Range(0, 9).First(rules.Standing); var at = rules.Prize(target);
                    Check(at.X > 40 && at.X < 800, "台の外"); hand.Tap(at.X, at.Y); if (shots == 3) { hand.Wait(.1f); hand.Save(); } hand.Wait(.6f);
                    Check(!rules.Standing(target), "見えている所をねらって外れた");
                }
                Check(shots == ShootingRules.Needed, $"{shots} 発");
            }
        });
        Test("the minecart takes only gold and leaves only when full", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new MinecartRules(seed); var hand = new Hand(rules, seed == 0 ? "cart" : null); hand.Save();
                Check(Enumerable.Range(0, MinecartRules.Things).Count(rules.IsGold) == MinecartRules.Gold, "金の数");
                hand.Drag(200, 400, 800, 400); Check(rules.Cart.X == 200f, "空のまま動いた");
                for (int i = 0; i < MinecartRules.Things; i++)
                {
                    var (x, y) = rules.Home(i); hand.Drag(x, y, 210, 330); hand.Wait(1f);
                    bool there = rules.Parts.Any(p => p.Image is "Gold" or "Stone" && MathF.Abs(p.X - x) < 2 && MathF.Abs(p.Y - y) < 2);
                    Check(there != rules.IsGold(i), rules.IsGold(i) ? "金が積めない" : "石が積めた");
                }
                Check(rules.Full && !rules.Done, "積み終わり"); hand.Save();
                hand.Drag(200, 400, 560, 400); hand.Save(); Check(!rules.Done && rules.Cart.X is > 500 and < 600, "途中"); hand.Drag(rules.Cart.X, 400, 830, 400); hand.Save(); Check(rules.Done, "終わらない");
            }
        });
        Test("the bath is done only when the heat stays in the green", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new OnsenRules(seed); var hand = new Hand(rules, seed == 0 ? "onsen" : null); hand.Save(); hand.Wait(3f); Check(!rules.Done && rules.Heat is < OnsenRules.Low or > OnsenRules.High, "始めから合っている");
                bool cold = rules.Heat < 40f; hand.Hold(735f, cold ? 190f : 402f, () => rules.Heat is < 40f or > 42f, 6f); Check(!rules.Done, "押したまま終わった"); hand.Save(); hand.Wait(1.6f); Check(rules.Done, $"{seed} {rules.Heat}度で終わらない");
                rules = new OnsenRules(seed); hand = new Hand(rules, null); hand.Hold(735f, cold ? 190f : 402f, () => true, 5f); hand.Wait(3f); Check(!rules.Done, "行きすぎでも終わった");
            }
        });
        Test("each key hangs only on its own hook", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new KeyRules(seed); var hand = new Hand(rules, seed == 0 ? "keys" : null); hand.Save();
                for (int i = 0; i < KeyRules.Keys; i++)
                {
                    Check(!rules.Done, "早い"); var (x, y) = rules.Home(i); int other = (i + 1) % KeyRules.Keys;
                    hand.Drag(x, y, KeyRules.Hook(other), 250); hand.Wait(1f); Check(hand.Rules.Parts.Any(p => p.Image == "Key" + i && MathF.Abs(p.X - x) < 2 && MathF.Abs(p.Y - y) < 2), "ちがう所に掛かった");
                    hand.Drag(x, y, KeyRules.Hook(i) + 20, 270); if (i == 1) hand.Save(); Check(hand.Rules.Parts.Any(p => p.Image == "Key" + i && p.X == KeyRules.Hook(i) && p.Y == 250), "掛からない");
                }
                Check(rules.Done, "終わらない");
            }
        });
        Test("the mushrooms want the same order, and a mistake starts again", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new MushroomRules(seed); var hand = new Hand(rules, seed == 0 ? "shroom" : null); hand.Wait(.8f); hand.Save();
                void Tap(int kind) => hand.Tap(MushroomRules.X(kind), MushroomRules.MushroomY);
                Tap(rules.Order(0)); Check(!rules.Asking, "見せている間に押せた"); hand.Wait(4f); Check(rules.Asking, "始まらない");
                Tap(rules.Order(0)); Tap((rules.Order(1) + 1) % MushroomRules.Kinds); Check(!rules.Asking, "間違えても進んだ"); hand.Save(); hand.Wait(5f); Check(rules.Asking && !rules.Done, "やり直せない");
                for (int i = 0; i < MushroomRules.Length; i++) { Check(!rules.Done, "早い"); Tap(rules.Order(i)); hand.Wait(.1f); if (i == 2) hand.Save(); }
                Check(rules.Done, "終わらない");
            }
        });
        Test("the chest opens when all three pictures match", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new ChestRules(seed); var hand = new Hand(rules, seed == 0 ? "chest" : null); hand.Save();
                for (int d = 0; d < ChestRules.Dials; d++) { Check(rules.Left(d) > 0, "始めから合っている"); while (rules.Left(d) > 0) { Check(!rules.Done, "早い"); hand.Tap(ChestRules.X(d), ChestRules.DialY); } if (d == 1) hand.Save(); }
                Check(rules.Done, "終わらない"); hand.Save();
            }
        });
        Test("the grave is clean only after rubbing all the moss", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new GraveRules(seed); var hand = new Hand(rules, seed == 0 ? "grave" : null); hand.Save();
                for (int i = 0; i < GraveRules.Mosses; i++)
                {
                    var (x, y) = rules.Moss(i); hand.Tap(x, y); Check(!rules.Clean(i), "押しただけで落ちた");
                    int rubs = 0; for (; !rules.Clean(i) && rubs < 20; rubs++) { hand.Drag(x - 60, y, x + 60, y); if (i == 1 && rubs == 2) hand.Save(); }
                    Check(rubs is > 2 and < 10, $"{rubs} 回"); Check(rules.Done == Enumerable.Range(0, GraveRules.Mosses).All(rules.Clean), "終わり方");
                }
                Check(rules.Done, "終わらない");
            }
        });
        Test("three fish end the fishing, and the line comes up by itself", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new FishingRules(seed); var hand = new Hand(rules, seed == 0 ? "fish" : null); hand.Save(); hand.Wait(3f); Check(rules.Hooked < 0 && rules.Caught == 0, "下ろさずに釣れた");
                float time = 0f;
                for (int n = 1; n <= FishingRules.Need; n++)
                {
                    Check(!rules.Done, "早い"); hand.Hold(420, 300, () => { time += 1f / 60f; return rules.Hooked < 0; }, 40f); Check(rules.Hooked >= 0, "掛からない"); if (n == 2) hand.Save();
                    float depth = rules.HookY; hand.Wait(.1f); Check(rules.HookY < depth, "上がらない"); hand.Hold(420, 300, () => rules.Caught < n, 3f); Check(rules.Caught == n, "押したままだと釣れない"); if (n == 2) { hand.Wait(.1f); hand.Save(); }
                }
                Check(rules.Done && time < 60f, $"{time}秒"); hand.Save();
            }
        });
        Test("the crystals are done only from the smallest to the largest", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new CrystalRules(seed); var hand = new Hand(rules, seed == 0 ? "crystal" : null); hand.Save(); int moves = 0;
                hand.Drag(CrystalRules.X(0), 400, CrystalRules.X(0) + 20, 380); Check(!rules.Done, "戻しただけで終わった");
                for (int i = 0; i < CrystalRules.Crystals; i++)
                {
                    int from = Enumerable.Range(0, CrystalRules.Crystals).First(s => rules.At(s) == i); if (from == i) continue;
                    Check(!rules.Done, "早い"); hand.Drag(CrystalRules.X(from), 420, CrystalRules.X(i) + 15, 380); hand.Wait(.5f); moves++; Check(rules.At(i) == i, "入れ替わらない"); if (moves == 1) hand.Save();
                }
                Check(rules.Done && moves is >= 2 and <= 4, $"終わらない {moves}"); hand.Save();
            }
        });
        Test("the prayer wants the coin first and two separate pulls", () =>
        {
            var rules = new PrayerRules(); var hand = new Hand(rules, "pray"); hand.Save();
            void Pull() => hand.Drag(PrayerRules.RopeX, PrayerRules.RopeY, PrayerRules.RopeX, PrayerRules.RopeY + 100);
            Pull(); Pull(); Check(!rules.Done, "お金より先に鳴らせた");
            hand.Drag(PrayerRules.CoinX, PrayerRules.CoinY, 700, 200); hand.Wait(1f); Check(!rules.Paid && hand.Has("Coin"), "外へ落とした");
            hand.Drag(PrayerRules.CoinX, PrayerRules.CoinY, PrayerRules.BoxX, PrayerRules.BoxY); Check(rules.Paid && !hand.Has("Coin"), "入らない");
            hand.Drag(PrayerRules.RopeX, PrayerRules.RopeY, PrayerRules.RopeX, PrayerRules.RopeY + 30); Check(!rules.Done, "少しで鳴った");
            Pull(); hand.Save(); Check(!rules.Done, "1回で終わった"); hand.Wait(.5f); Pull(); hand.Save(); Check(rules.Done, "終わらない");
        });
        Test("the hot pot wants the food, the stirring, the wait and both bowls in that order", () =>
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new CookingRules(seed); var hand = new Hand(rules, seed == 0 ? "cook" : null); hand.Save(); int way = seed % 2 == 0 ? 1 : -1;
                void Turn(float turns) { float t = 0f; hand.Trace(() => (CookingRules.PotX + 90f * MathF.Cos(t), CookingRules.PotY + 30f * MathF.Sin(t)), () => MathF.Abs(t += way * MathF.Tau / 45f) < turns * MathF.Tau); }
                Turn(4f); Check(rules.Now == CookingRules.Stage.Fill, "空の鍋を混ぜた");
                var (hx, hy) = rules.Home(0); hand.Drag(hx, hy, 420, 80); hand.Wait(1f); Check(rules.Now == CookingRules.Stage.Fill && hand.Rules.Parts.Any(p => p.Image == "Food0" && MathF.Abs(p.X - hx) < 2f), "戻らない");
                for (int i = 0; i < CookingRules.Foods; i++) { Check(rules.Now == CookingRules.Stage.Fill, "早い"); var (x, y) = rules.Home(i); hand.Drag(x, y, CookingRules.PotX, CookingRules.PotY - 20); if (i == 1) hand.Save(); }
                Check(rules.Now == CookingRules.Stage.Stir, "混ぜる所へ進まない");
                hand.Drag(CookingRules.PotX - 100, CookingRules.PotY, CookingRules.PotX + 100, CookingRules.PotY); Check(rules.Turned == 0, "横切っただけで回った");
                Turn(1.6f); hand.Save(); Check(rules.Turned == 1 && rules.Now == CookingRules.Stage.Stir, $"{rules.Turned} 回"); Turn(1.7f); Check(rules.Now == CookingRules.Stage.Wait, $"回しても進まない {rules.Turned}");
                hand.Drag(CookingRules.PotX, CookingRules.PotY - 80, CookingRules.BowlX, CookingRules.BowlY(0)); hand.Save(); Check(rules.Now == CookingRules.Stage.Wait, "待たずに進んだ"); hand.Wait(CookingRules.Boil); Check(rules.Now == CookingRules.Stage.Serve, "煮えない");
                for (int i = 0; i < CookingRules.Bowls; i++) { Check(!rules.Done, "早い"); hand.Drag(CookingRules.BowlX, CookingRules.BowlY(i), CookingRules.BowlX, CookingRules.BowlY(i) + 10); Check(!rules.Done, "すくわずによそえた"); hand.Drag(CookingRules.PotX, CookingRules.PotY - 60, CookingRules.BowlX, CookingRules.BowlY(i)); hand.Save(); }
                Check(rules.Done, "終わらない");
            }
        });
        Console.WriteLine($"RESULT {passed} passed, {failed} failed"); Environment.ExitCode = failed == 0 ? 0 : 1;
    }
}

// 指の代わり。出た絵の名前も確かめ、ISLAND_TASK_VIEW があれば途中の画面を書き出す
internal sealed class Hand
{
    internal readonly IslandTaskRules Rules;
    private readonly string name; private int saved; private float lastX = -1, lastY = -1;
    internal Hand(IslandTaskRules rules, string name) { Rules = rules; this.name = name; Tick(false, -1, -1); }
    private void Tick(bool held, float x, float y)
    {
        Rules.Tick(1f / 60f, held, lastX = x, lastY = y);
        foreach (var p in Rules.Parts) if (!IslandTaskArt.Parts.ContainsKey(p.Image) || !float.IsFinite(p.X + p.Y + p.Scale + p.Angle)) throw new Exception("絵 " + p);
    }
    internal bool Has(string image) => Rules.Parts.Any(p => p.Image == image);
    internal void Tap(float x, float y) { Tick(true, x, y); Tick(false, x, y); }
    internal void Wait(float seconds) { for (float t = 0; t < seconds; t += 1f / 60f) Tick(false, lastX, lastY); }
    internal void Hold(float x, float y, Func<bool> until, float most) { for (float t = 0; t < most && until(); t += 1f / 60f) Tick(true, x, y); Tick(false, x, y); }
    internal void Trace(Func<(float X, float Y)> at, Func<bool> more) { do { var (x, y) = at(); Tick(true, x, y); } while (more()); Tick(false, lastX, lastY); }
    internal void Drag(float x, float y, float toX, float toY)
    {
        for (int i = 0; i <= 45; i++) Tick(true, x + (toX - x) * Math.Min(i / 30f, 1f), y + (toY - y) * Math.Min(i / 30f, 1f));
        Tick(false, toX, toY);
    }
    internal void Save()
    {
        string folder = Environment.GetEnvironmentVariable("ISLAND_TASK_VIEW");
        if (folder == null || name == null) return;
        File.WriteAllLines(Path.Combine(folder, $"{name}{saved++}.txt"), Rules.Parts.Select(p => FormattableString.Invariant($"{p.Image} {p.X} {p.Y} {p.Scale} {p.Angle} {p.Shade} {p.Alpha}")));
    }
}
