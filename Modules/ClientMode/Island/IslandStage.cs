using System;
using System.Collections.Generic;
using System.Linq;
using Hazel;
using TownOfHost.Roles.Core;
using UnityEngine;

namespace TownOfHost.Modules.Island;

// 温泉街ステージ (クライアントモードだけ、試作)。
// サーバーと通信の上ではスケルドのまま。各自の画面で、スケルドの物を遠くへどけて町と地下を組み立て、
// ベント・タスク・サボの操作盤は本物を町へ動かす。だから通信の形は今までと同じになる。
internal static class IslandStage
{
    private enum Message : byte { Start, Collapse, Lobby }

    private const string ImagePath = "TownOfHost.Resources.ClientMode.Island.";
    private const float MoveAway = 300f;     // 元のスケルドをどける距離
    private const float FloorDepth = 5f;     // 床の奥行き (人より奥)
    private const float TravelRest = 1f;     // 入口を通った後、次に通れるまで
    private const float DrownInterval = 0.1f; // 一度に送ると重いので、少しずつ倒す

    private static bool planned;
    private static ShipStatus ship;
    private static ReactorSystemType tide;
    private static LifeSuppSystemType collapse;
    private static GameObject root;
    private static readonly SpriteRenderer[] rocks = new SpriteRenderer[4]; // 岩0の上・下、岩1の上・下
    private static readonly Console[] rockConsoles = new Console[2];
    private const int Across = 4, Down = 2, Tiles = Across * Down; // 絵を横と縦にいくつに分けたか (build_map12.py と同じ)
    private static readonly Sprite[] maps = new Sprite[2];
    private static int lateTiles;
    private static float nextTile;
    private static readonly List<UnityEngine.Object> made = new(); // 試合が終わったら捨てる画像
    private static int openEntrance;
    private static bool collapsing, rising, consolesUnder;
    private static float rest, waterLevel;

    /// <summary>この試合は温泉街ステージで始まる・始まっている</summary>
    internal static bool Planned => planned;

    /// <summary>組み立てが終わっている試合の中か</summary>
    internal static bool Active => planned && ship != null && ship == ShipStatus.Instance;

    /// <summary>マップ画面に出す絵 (IslandMap.MapViews の範囲)</summary>
    internal static Sprite MapOf(int floor) => maps[floor];

    // ===== 始まりと通信 =====
    internal static void Reset()
    {
        planned = false;
        CleanUp();
        IslandTasks.Unload();
    }

    /// <summary>ホストが試合を始める時。使う試合なら全員に知らせる</summary>
    internal static void OnGameStart(bool clientMode)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        Reset();
        if (!clientMode || !Main.IslandStage.Value) return;
        if (Main.NormalOptions.MapId != 0 || Options.RandomMapsMode.GetBool() || Options.CurrentGameMode is not (CustomGameMode.Standard or CustomGameMode.KillBattle))
        {
            Logger.seeingame(Translator.GetString("IslandStageNotUsed"));
            return;
        }
        planned = true;
        Send(Message.Start, 0);
    }

    /// <summary>ロビーの板に温泉街を出すかを、参加者1人に知らせる</summary>
    internal static void SendLobby(int client, bool shown) => Send(Message.Lobby, (byte)(shown ? 1 : 0), client);

    private static void Send(Message message, byte value, int client = -1)
    {
        var writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.ClientModeStage, SendOption.Reliable, client);
        writer.Write((byte)message);
        writer.Write(value);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    internal static void Receive(MessageReader reader, bool fromHost)
    {
        var message = (Message)reader.ReadByte();
        byte value = reader.ReadByte();
        if (!fromHost || AmongUsClient.Instance.AmHost) return;
        switch (message)
        {
            case Message.Start: CleanUp(); planned = true; break;
            case Message.Lobby: IslandLobby.Told = value == 1; break;
            case Message.Collapse when value < IslandMap.Entrances.Length: openEntrance = value; break;
        }
    }

    private static void CleanUp()
    {
        IslandMapView.Reset();
        IslandPeek.Reset();
        IslandPlaceName.Reset();
        IslandTaskGame.Reset();
        if (root != null) UnityEngine.Object.Destroy(root);
        foreach (var thing in made) if (thing != null) UnityEngine.Object.Destroy(thing);
        made.Clear();
        root = null; ship = null; tide = null; collapse = null;
        Array.Clear(rocks, 0, rocks.Length);
        Array.Clear(rockConsoles, 0, rockConsoles.Length);
        Array.Clear(maps, 0, maps.Length);
        lateTiles = Tiles * 2;
        openEntrance = 0; collapsing = rising = consolesUnder = false; rest = 0f;
        waterLevel = 0f;
        IslandWater.Reset();
    }

    // ===== 組み立て =====
    internal static void TryBuild()
    {
        var current = ShipStatus.Instance;
        if (!planned || current == null || current == ship || current.AllVents == null || current.AllRooms == null) return;
        ship = current;
        try
        {
            Build();
            Logger.Info("温泉街ステージを組み立てました", "Island");
        }
        catch (Exception e) { Logger.Exception(e, "Island"); }
    }

    // ゲームの影の幕は、床の素材が付ける印 (ステンシル 1) のある所にだけ描かれる。普通の素材の床では、壁の向こうも明るく、人も見えてしまう
    private const string MaskShader = "Unlit/MaskShader";
    private static Material floorMaterial;

    private static Material FindFloorMaterial()
    {
        foreach (var renderer in ship.GetComponentsInChildren<SpriteRenderer>(true))
        {
            var material = renderer.sharedMaterial;
            if (material != null && material.shader != null && material.shader.name == MaskShader) return material;
        }
        Logger.Warn("床に使う素材が見つかりません (壁の向こうが暗くなりません)", "Island");
        return null;
    }

    private static void Build()
    {
        floorMaterial = FindFloorMaterial();
        var vents = ship.AllVents.Where(v => v != null).OrderBy(v => v.Id).ToArray();
        var consoles = ship.GetComponentsInChildren<Console>(true).ToArray();
        var rooms = ship.AllRooms.ToArray();

        // 元のスケルド。絵を消して、壁やドアごと遠くへどける (ベントは後で戻す)
        foreach (var renderer in ship.GetComponentsInChildren<Renderer>(true))
            if (!PartOfVent(renderer)) renderer.enabled = false;
        foreach (var collider in ship.GetComponents<Collider2D>()) collider.enabled = false;
        for (int i = 0; i < ship.transform.childCount; i++)
            ship.transform.GetChild(i).position += new Vector3(0f, MoveAway, 0f);

        root = new GameObject("TOH-Shell Island");
        ship.InitialSpawnCenter = ship.MeetingSpawnCenter = ship.MeetingSpawnCenter2 = IslandMap.Spawn;
        ship.SpawnRadius = 1.6f;
        ship.MapScale = IslandMapView.Scale;
        Step("床の絵", BuildFloors);
        Step("壁", () => BuildLines("Wall", "Ship", IslandMap.Walls));
        Step("影", () => BuildLines("Shadow", "Shadow", IslandMap.Shadows));
        Step("ベント", () => PlaceVents(vents));
        Step("部屋", () => PlaceRooms(rooms));
        Step("足すタスク", () => IslandTasks.AddExtras(ship, consoles, root.transform, PlaceJob));
        Step("操作盤", () => PlaceConsoles(consoles));
        Step("アドミンとカメラ", PlaceWatching);
        Step("サボ", BuildSabotages);
        ship.CameraColor = new Color(0.08f, 0.45f, 0.62f);
        if (Camera.main != null) Camera.main.backgroundColor = ship.CameraColor;
        Step("のぞき穴", () => IslandPeek.Build(root.transform, NewSprite("Plain", "Ship", null, null).sharedMaterial));
        Logger.Info($"ベント {vents.Length} 操作盤 {consoles.Length} 部屋 {rooms.Length}", "Island");
    }

    // 1か所で失敗しても残りは組み立てる。どこで失敗したかはログで分かる
    private static void Step(string name, Action build)
    {
        try { build(); }
        catch (Exception e)
        {
            Logger.Error($"{name} を作れませんでした", "Island");
            Logger.Exception(e, "Island");
        }
    }

    // 絵は細かいので、階ごとに8枚に分けてある。一度に読むと始まりで止まるので、宴会場のまわりから1枚ずつ読み、地下は最後にする
    private static readonly int[] FloorOrder = { 1, 0, 5, 4, 2, 6, 3, 7 };
    private static void BuildFloors()
    {
        BuildTile(0, FloorOrder[0]);
        maps[0] = MapPicture(0);
        maps[1] = MapPicture(1);
        lateTiles = 1;
        nextTile = Time.time + 0.2f;
    }

    private static void TickFloors()
    {
        if (lateTiles >= Tiles * 2 || Time.time < nextTile) return;
        nextTile = Time.time + 0.2f;
        int next = lateTiles++;
        Step("床の絵", () => BuildTile(next / Tiles, next < Tiles ? FloorOrder[next] : next - Tiles));
    }

    private static void BuildTile(int floor, int tile)
    {
        var picture = IslandMap.Pictures[floor];
        var texture = LoadPicture($"{(floor == 0 ? "Surface" : "Under")}{tile}.jpg");
        // まわりには隣の絵が少し入れてある。1点だけ重ねて、つなぎ目にすき間を出さない
        float width = picture.width / Across, height = picture.height / Down;
        float wide = Mathf.Round(width * IslandMap.PictureDensity), high = Mathf.Round(height * IslandMap.PictureDensity);
        var sprite = Sprite.Create(texture, new Rect(1f, 1f, wide + 2f, high + 2f), new Vector2(0.5f, 0.5f), IslandMap.PictureDensity, 0, SpriteMeshType.FullRect);
        made.Add(sprite);
        var renderer = NewSprite($"{(floor == 0 ? "Surface" : "Under")}{tile}", "Ship", sprite, floorMaterial);
        renderer.transform.position = new Vector3(picture.xMin + width * (tile % Across + 0.5f), picture.yMax - height * (tile / Across + 0.5f), FloorDepth);
    }

    private static Sprite MapPicture(int floor)
    {
        var texture = LoadPicture(floor == 0 ? "SurfaceMap.jpg" : "UnderMap.jpg");
        var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), texture.width / IslandMap.MapViews[floor].width, 0, SpriteMeshType.FullRect);
        made.Add(sprite);
        return sprite;
    }

    // 大きい絵なので共通の置き場 (UtilsSprite) には残さず、試合ごとに読んで捨てる
    private static Texture2D LoadPicture(string file)
    {
        using var stream = typeof(IslandStage).Assembly.GetManifestResourceStream(ImagePath + file);
        using var memory = new System.IO.MemoryStream();
        stream.CopyTo(memory);
        var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        made.Add(texture);
        ImageConversion.LoadImage(texture, memory.ToArray(), false);
        // メモリの使い方を減らす (スマホ向け)。できない機種では、そのまま使う
        try { texture.Compress(false); }
        catch (Exception e) { Logger.Warn($"{file} を小さくできませんでした: {e.Message}", "Island"); }
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.Apply(false, true);
        Logger.Info($"{file} {texture.width}x{texture.height} {texture.format}", "Island");
        return texture;
    }

    internal static void Keep(UnityEngine.Object thing) => made.Add(thing);

    private static SpriteRenderer NewSprite(string name, string layer, Sprite sprite, Material material)
    {
        var obj = new GameObject(name) { layer = LayerMask.NameToLayer(layer) };
        obj.transform.SetParent(root.transform, false);
        var renderer = obj.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (material != null) renderer.sharedMaterial = material;
        return renderer;
    }

    private static void BuildLines(string name, string layer, float[][] loops)
    {
        var holder = new GameObject(name) { layer = LayerMask.NameToLayer(layer) };
        holder.transform.SetParent(root.transform, false);
        foreach (var loop in loops)
        {
            var points = new Vector2[loop.Length / 2 + 1];
            for (int i = 0; i < points.Length; i++)
            {
                int k = i * 2 % loop.Length; // 最後は最初の点に戻って輪にする
                points[i] = new Vector2(loop[k], loop[k + 1]);
            }
            holder.AddComponent<EdgeCollider2D>().points = points;
        }
    }

    // 下にいる物ほど手前に見える、ゲームと同じ決まりで置く
    private static Vector3 At(Vector2 position, float depth = 0f) => new(position.x, position.y, position.y / 1000f + depth);

    private static void PlaceVents(Vent[] vents)
    {
        int count = Math.Min(vents.Length, IslandMap.Vents.Length);
        for (int i = 0; i < vents.Length; i++)
        {
            if (i >= count) { vents[i].gameObject.SetActive(false); continue; }
            var spot = IslandMap.Vents[i];
            vents[i].transform.position = At(spot.At, 0.01f);
            if (vents[i].myRend != null) vents[i].myRend.color = spot.Under ? new Color(0.78f, 0.6f, 1f) : new Color(0.6f, 1f, 0.7f);
        }
        // 同じ組どうしだけをつなぐ (地上と地下はつながらない)
        foreach (var group in Enumerable.Range(0, count).GroupBy(i => IslandMap.Vents[i].Group))
        {
            var ring = group.Select(i => vents[i]).ToArray();
            for (int i = 0; i < ring.Length; i++)
            {
                ring[i].Left = ring.Length > 1 ? ring[(i + ring.Length - 1) % ring.Length] : null;
                ring[i].Right = ring.Length > 2 ? ring[(i + 1) % ring.Length] : null;
                ring[i].Center = null;
            }
        }
    }

    private static void PlaceRooms(PlainShipRoom[] rooms)
    {
        foreach (var room in rooms)
        {
            var place = room == null ? null : IslandMap.RoomOf(room.RoomId);
            if (place == null || room.roomArea == null) continue;
            var obj = new GameObject("Room." + room.RoomId) { layer = room.roomArea.gameObject.layer };
            obj.transform.SetParent(root.transform, false);
            var area = obj.AddComponent<PolygonCollider2D>();
            var points = new Vector2[place.Outline.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector2(place.Outline[i * 2], place.Outline[i * 2 + 1]);
            area.points = points;
            area.isTrigger = true;
            room.roomArea = area;
        }
    }

    private static void PlaceConsoles(Console[] consoles)
    {
        var used = new Dictionary<SystemTypes, int>();
        foreach (var console in consoles)
        {
            if (console == null || PartOfVent(console) || Has(console, TaskTypes.VentCleaning)) continue;
            console.onlyFromBelow = console.onlySameRoom = console.checkWalls = false;
            console.usableDistance = Mathf.Max(console.usableDistance, 1f);
            if (Has(console, TaskTypes.ResetReactor)) { Wheel(console, console.ConsoleId == 0 ? IslandMap.TideUp : IslandMap.TideDown); continue; }
            if (Has(console, TaskTypes.RestoreOxy))
            {
                int index = console.ConsoleId == 0 ? 0 : 1;
                rockConsoles[index] = console;
                Wheel(console, IslandMap.Entrances[IslandRules.BlockedEntrance(index, openEntrance)].RockTop);
                continue;
            }
            if (IslandTasks.Jobs.FirstOrDefault(j => Has(console, j.Type)) is { } job)
            {
                PlaceJob(console, job);
                continue;
            }
            if (MachineOf(console) is not { } machine)
            {
                // 表に無い物は、部屋の空いている所に置く
                var room = IslandMap.RoomOf(console.Room) ?? IslandMap.Rooms[0];
                used.TryGetValue(room.Id, out int index);
                used[room.Id] = index + 1;
                var spot = IslandMap.SpotOf(room, index);
                machine = new Machine(room.Id, default, Mount.Side, spot, spot);
                Logger.Warn($"置き場所の決まっていない操作盤 {console.name} ({console.Room})", "Island");
            }
            Mounted(console, machine, consoles);
        }
        var button = ship.EmergencyButton;
        if (button == null) return;
        button.onlyFromBelow = false;
        // 台の上に置く。押すのは台の前に立ってから
        button.Image = Stand(button, IslandMap.ButtonUse, "Button", 330f, button.Image);
        button.Image.transform.position = At(IslandMap.Button, -0.002f);
        ship.BrokenEmergencyButton = button.Image.sprite;
    }

    // マップの絵にある物 (布団など) に、同じ形の絵をぴったり重ねる。光るのはこの絵
    private static void PlaceJob(Console console, IslandTasks.Job job)
    {
        console.onlyFromBelow = console.onlySameRoom = console.checkWalls = false;
        console.usableDistance = 1.4f;
        console.Image = Stand(console, job.At, "Obj" + job.Object, 108f, console.Image);
        console.Image.transform.position = new Vector3(job.ObjectAt.x, job.ObjectAt.y, FloorDepth - 0.1f);
    }

    // おみやげ屋の案内図 (アドミン) と、事務所の画面 (監視カメラ)。スケルドの本物を動かし、光る絵だけマップの絵に合わせる
    private static void PlaceWatching()
    {
        foreach (var admin in ship.GetComponentsInChildren<MapConsole>(true))
        {
            admin.usableDistance = Mathf.Max(admin.usableDistance, 1.3f);
            admin.Image = Stand(admin, IslandMap.Admin, "ObjAdmin", 108f, admin.Image);
            admin.Image.transform.position = new Vector3(IslandObjects.Admin.x, IslandObjects.Admin.y, FloorDepth - 0.1f);
        }
        foreach (var screen in ship.GetComponentsInChildren<SystemConsole>(true))
        {
            if (screen.MinigamePrefab == null || screen.MinigamePrefab.TryCast<SurveillanceMinigame>() == null) continue;
            screen.onlyFromBelow = false;
            screen.usableDistance = Mathf.Max(screen.usableDistance, 1.3f);
            screen.Image = Stand(screen, IslandMap.Camera, "ObjScreens", 108f, screen.Image);
            screen.Image.transform.position = new Vector3(IslandObjects.Screens.x, IslandObjects.Screens.y, FloorDepth - 0.1f);
        }
        IslandCameras.Place(ship);
    }

    private static Machine? MachineOf(Console console)
    {
        foreach (var machine in IslandMachines.All)
            if (machine.Room == console.Room && Has(console, machine.Type)) return machine;
        return null;
    }

    // スケルドの機械の絵を、大きさも光り方もそのままに、決めた場所へ出す
    private static void Mounted(Console console, Machine machine, Console[] consoles)
    {
        var original = console.Image;
        if (machine.Mount is Mount.Wall or Mount.Post) original = FrontView(console, consoles);
        Vector2 scale = original == null ? Vector2.one : original.transform.lossyScale;
        float angle = original == null ? 0f : original.transform.eulerAngles.z;
        console.transform.position = At(machine.Use);
        foreach (var collider in console.GetComponents<Collider2D>()) collider.isTrigger = true;
        var renderer = NewSprite(console.name, "Objects", original == null ? null : original.sprite, console.Image == null ? null : console.Image.sharedMaterial);
        renderer.flipX = original != null && original.flipX && machine.Mount == Mount.Side;
        renderer.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        renderer.transform.localScale = new Vector3(scale.x, scale.y, 1f);
        renderer.enabled = machine.Mount != Mount.Hidden;
        // 下の端より手前にいる人には隠れ、奥にいる人は隠す
        float foot = machine.At.y - (renderer.sprite == null ? 0f : renderer.sprite.bounds.extents.y * scale.y);
        float depth = machine.Mount is Mount.Wall or Mount.Flat ? FloorDepth - 0.1f : foot / 1000f;
        if (machine.Mount == Mount.Post)
        {
            depth = (machine.Use.y - 0.35f) / 1000f;
            Prop("Post", new(machine.At.x, machine.At.y - 0.31f), 205f).transform.position += new Vector3(0f, 0f, depth + 0.0002f - (FloorDepth - 0.05f));
        }
        renderer.transform.position = new Vector3(machine.At.x, machine.At.y, depth);
        console.Image = renderer;
    }

    // 横の壁用のななめの絵しか無い物は、同じ種類の正面の絵を借りる
    private static SpriteRenderer FrontView(Console console, Console[] consoles)
    {
        static bool Tall(SpriteRenderer image) => image != null && image.sprite != null && image.sprite.rect.height > image.sprite.rect.width;
        foreach (var type in new[] { TaskTypes.FixWiring, TaskTypes.UploadData, TaskTypes.DivertPower })
        {
            if (!Tall(console.Image) || !Has(console, type)) continue;
            foreach (var other in consoles)
                if (other != null && other.Image != null && other.Image.sprite != null && other.Room != SystemTypes.Admin && Has(other, type) && !Tall(other.Image)) return other.Image;
        }
        return console.Image;
    }

    private static SpriteRenderer Prop(string image, Vector2 position, float density)
    {
        var renderer = NewSprite(image, "Objects", LoadIcon(image, density), null);
        renderer.transform.position = new Vector3(position.x, position.y, FloorDepth - 0.05f);
        return renderer;
    }

    private static void Wheel(Console console, Vector2 position) => console.Image = Stand(console, position, "Wheel", 330f, console.Image);

    // どけた物の中から操作する部分だけを町へ戻し、見た目はこのステージの絵にする
    private static SpriteRenderer Stand(MonoBehaviour thing, Vector2 position, string image, float density, SpriteRenderer original)
    {
        thing.transform.position = At(position);
        foreach (var collider in thing.GetComponents<Collider2D>()) collider.isTrigger = true;
        var renderer = NewSprite(thing.name, "Objects", LoadIcon(image, density), original == null ? null : original.sharedMaterial);
        renderer.transform.position = At(position, 0.002f);
        return renderer;
    }

    private static Sprite LoadIcon(string image, float density) => UtilsSprite.LoadSprite(ImagePath + image + ".png", density);

    private static bool PartOfVent(Component thing)
    {
        for (var t = thing.transform; t != null; t = t.parent)
            if (t.GetComponent<Vent>() != null) return true;
        return false;
    }

    private static bool Has(Console console, TaskTypes type)
    {
        if (console.TaskTypes != null) foreach (var t in console.TaskTypes) if (t == type) return true;
        if (console.ValidTasks != null) foreach (var set in console.ValidTasks) if (set != null && set.taskType == type) return true;
        return false;
    }

    private static void BuildSabotages()
    {
        tide = ship.Systems[SystemTypes.Reactor].TryCast<ReactorSystemType>();
        collapse = ship.Systems[SystemTypes.LifeSupp].TryCast<LifeSuppSystemType>();
        for (int i = 0; i < rocks.Length; i++)
        {
            rocks[i] = NewSprite("Rocks", "Ship", UtilsSprite.LoadSprite(ImagePath + "Rocks.png", 230f), null);
            rocks[i].enabled = false;
        }
        IslandWater.Build(NewSprite("Water", "Ship", null, null));
    }

    // ===== 毎フレーム =====
    internal static void Tick(float deltaTime)
    {
        if (!planned) return;
        if (!Active) { TryBuild(); return; }
        var player = PlayerControl.LocalPlayer;
        if (player == null || root == null || tide == null || collapse == null) return;
        TickFloors();
        TickTide(deltaTime);
        TickCollapse(player);
        TickEntrances(player, deltaTime);
        IslandMapView.Tick();
        IslandPeek.Tick(player, deltaTime);
        IslandPlaceName.Tick(player);
        IslandTasks.Tick(player);
        IslandTaskGame.Tick(deltaTime);
    }

    private static void TickTide(float deltaTime)
    {
        if (KillBattle.IsActive) return; // 警報は残り時間の知らせだけ。水は出さない
        bool active = tide.IsActive;
        bool host = AmongUsClient.Instance.AmHost;
        if (host && active && !rising)
        {
            tide.Countdown = IslandRules.TideSeconds;
            tide.IsDirty = true;
        }
        rising = active;
        if (host && active && IslandRules.TimeUp(tide.Countdown))
        {
            if (!GameStates.IsMeeting && !GameStates.CalledMeeting) DrownEveryoneBelow();
            tide.ClearSabotage();
            tide.IsDirty = true;
            active = false;
        }
        // 直ったら、水は数秒かけて引く
        waterLevel = Mathf.MoveTowards(waterLevel, active ? IslandRules.WaterLevel(tide.Countdown) : 0f, (active ? 0.5f : 0.35f) * deltaTime);
        IslandWater.Tick(waterLevel);
    }

    private static void DrownEveryoneBelow()
    {
        int order = 0;
        foreach (var player in PlayerCatch.AllAlivePlayerControls.ToArray())
        {
            if (!IslandMap.IsUnder(player.GetTruePosition())) continue;
            var target = player;
            _ = new LateTask(() =>
            {
                if (target == null || !target.IsAlive() || GameStates.IsMeeting || GameStates.CalledMeeting) return;
                CustomRoleManager.OnCheckMurder(target, target, target, target, true, true, 99, CustomDeathReason.Drowned);
            }, order++ * DrownInterval, "Island.Drown", true);
        }
    }

    private static bool Cleared(int rock) => collapse.GetConsoleComplete(rock);

    private static void TickCollapse(PlayerControl player)
    {
        bool active = collapse.IsActive;
        if (AmongUsClient.Instance.AmHost && active)
        {
            if (!collapsing)
            {
                openEntrance = IRandom.Instance.Next(IslandMap.Entrances.Length);
                Send(Message.Collapse, (byte)openEntrance);
                collapse.Countdown = IslandRules.CollapseSeconds;
                collapse.IsDirty = true;
            }
            else if (IslandRules.TimeUp(collapse.Countdown))
            {
                // 放っておいても、時間が来たら道は開く
                collapse.Countdown = LifeSuppSystemType.CountdownStopped;
                collapse.IsDirty = true;
                active = false;
            }
        }
        if (active && !collapsing && HudManager.InstanceExists) HudManager.Instance.PlayerCam.ShakeScreen(1.2f, 0.08f);
        collapsing = active;

        for (int i = 0; i < rockConsoles.Length; i++)
        {
            var entrance = IslandMap.Entrances[IslandRules.BlockedEntrance(i, openEntrance)];
            bool show = active && !Cleared(i);
            Rock(rocks[i * 2], entrance.Top, show);
            Rock(rocks[i * 2 + 1], entrance.Bottom, show);
        }
        // 岩は上と下のどちらからでもどかせる。操作盤は1つずつなので、自分のいる階へ持ってくる
        bool under = IslandMap.IsUnder(player.GetTruePosition());
        consolesUnder = under;
        for (int i = 0; i < rockConsoles.Length; i++)
        {
            var console = rockConsoles[i];
            if (console == null) continue;
            var entrance = IslandMap.Entrances[IslandRules.BlockedEntrance(i, openEntrance)];
            var place = At(consolesUnder ? entrance.RockBottom : entrance.RockTop);
            if ((console.transform.position - place).sqrMagnitude > 0.0001f)
            {
                console.transform.position = place;
                if (console.Image != null) console.Image.transform.position = place;
            }
            if (console.Image != null) console.Image.enabled = active && !Cleared(i);
        }
        if (active) PointArrows(player);
    }

    private static void Rock(SpriteRenderer rock, Vector2 position, bool show)
    {
        rock.enabled = show;
        if (show) rock.transform.position = At(position, 0.003f);
    }

    private static void PointArrows(PlayerControl player)
    {
        foreach (var task in player.myTasks)
        {
            var oxygen = task == null ? null : task.TryCast<NoOxyTask>();
            if (oxygen == null || oxygen.Arrows == null) continue;
            for (int i = 0; i < oxygen.Arrows.Length && i < rockConsoles.Length; i++)
                if (oxygen.Arrows[i] != null && rockConsoles[i] != null) oxygen.Arrows[i].target = rockConsoles[i].transform.position;
        }
    }

    // ===== 入口 =====
    private static bool IsBlocked(int entrance)
        => collapse.IsActive && IslandRules.IsBlocked(entrance, openEntrance, Cleared(0), Cleared(1));

    private static void TickEntrances(PlayerControl player, float deltaTime)
    {
        if (rest > 0f) { rest -= deltaTime; return; }
        if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null || player.inVent || player.walkingToVent) return;
        Vector2 feet = player.GetTruePosition();
        int index = IslandMap.EntranceAt(feet);
        if (index < 0 || IsBlocked(index)) return;
        rest = TravelRest;
        Logger.Info($"入口 {IslandMap.Entrances[index].Name} を通りました", "Island");
        var entrance = IslandMap.Entrances[index];
        var exit = IslandMap.IsUnder(feet) ? entrance.TopExit : entrance.BottomExit;
        // 自分の移動なので、ベントなどと同じ、ゲームにもともとある通信で知らせる
        player.MyPhysics.body.velocity = Vector2.zero;
        player.NetTransform.RpcSnapTo(exit + ((Vector2)player.transform.position - feet));
        HudManager.Instance.PlayerCam.SnapToTarget();
        HudManager.Instance.StartCoroutine(HudManager.Instance.CoFadeFullScreen(Color.black, Color.clear, 0.35f));
    }

    // ===== ほかの処理から =====
    /// <summary>体の3分の1より深い水の中を歩いているか (自分の速さを落とす時に使う)</summary>
    internal static bool InWater(PlayerControl player)
        => Active && player.IsAlive() && !player.inVent && IslandWater.DepthAt(player.GetTruePosition()) >= IslandRules.SlowDepth;

    /// <summary>このステージで使えるサボか</summary>
    internal static bool Allows(SystemTypes sabotage) => sabotage is SystemTypes.Electrical or SystemTypes.Reactor or SystemTypes.LifeSupp;

    internal static string RoomName(SystemTypes room)
    {
        var place = IslandMap.RoomOf(room);
        return place == null ? null : Name(place.Japanese, place.English);
    }

    internal static string Name(string japanese, string english)
        => TranslationController.InstanceExists && TranslationController.Instance.currentLanguage?.languageID == SupportedLangs.Japanese ? japanese : english;

    internal static string TideText() => KillBattle.IsActive
        ? string.Format(Translator.GetString("KillBattleAlarm"), Mathf.CeilToInt(Mathf.Max(0f, tide.Countdown)))
        : string.Format(Translator.GetString("IslandTide"), Mathf.CeilToInt(Mathf.Max(0f, tide.Countdown)), tide.UserCount);
    internal static string CollapseText() => string.Format(Translator.GetString("IslandCollapse"), Mathf.CeilToInt(Mathf.Max(0f, collapse.Countdown)));
}
