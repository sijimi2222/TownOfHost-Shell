using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace TownOfHost.Modules.Island;

// 温泉街だけのタスク。スケルドにもとからある9つのタスクの、名前・場所・画面だけを各自の画面で取りかえる。
// タスクの番号も、終わった時の通信もスケルドのままなので、通信は増えない。
// Extra の5つはスケルドに無いタスク。全員が同じ順番でスケルドの短いタスクの後ろに足すので、同じ番号になり、
// 割り当ても終わった時の通信も今までの形のまま使える (足す数や順番を変えたら ClientMode.Protocol を上げる)。
internal static class IslandTasks
{
    internal enum Kind { Ore, Futon, Shooting, Minecart, Onsen, Keys, Mushroom, Chest, Grave, Fishing, Crystal, Prayer, Cooking, Vanilla }

    internal sealed record Job(TaskTypes Type, Kind Kind, Vector2 At, string Object, Vector2 ObjectAt, string PlaceJapanese, string PlaceEnglish, string Japanese, string English, string HintJapanese, string HintEnglish, bool Extra = false)
    {
        internal string Place => IslandStage.Name(PlaceJapanese, PlaceEnglish);
        internal string Name => IslandStage.Name(Japanese, English);
        internal string Hint => IslandStage.Name(HintJapanese, HintEnglish);
    }

    internal static readonly Job[] Jobs =
    {
        new(TaskTypes.PrimeShields, Kind.Ore, IslandMap.OreTask, "Pickaxe", IslandObjects.Pickaxe, "採掘場", "Dig Site", "鉱石を掘る", "Mine Ores", null, null),
        new(TaskTypes.ChartCourse, Kind.Futon, IslandMap.FutonTask, "Futons", IslandObjects.Futons, "客室", "Guest Room", "布団をしまう", "Put Away the Futons",
            "枕を押し入れへ → 布団を2回押してたたむ → 押し入れへ", "Pillows into the closet, tap each futon twice, then put it away"),
        new(TaskTypes.ClearAsteroids, Kind.Shooting, IslandMap.ShootingTask, "Gun", IslandObjects.Gun, "射的屋", "Shooting Gallery", "射的で景品を落とす", "Knock Down Prizes",
            "景品をねらって押す (5つ落とす)", "Tap the prizes to shoot (knock down 5)"),
        new(TaskTypes.UnlockManifolds, Kind.Minecart, IslandMap.MinecartTask, "Cart", IslandObjects.Cart, "廃坑", "Abandoned Mine", "トロッコに金を積む", "Load the Minecart",
            "金だけを4つ積んで、トロッコを右へ押す", "Load only the 4 gold nuggets, then push the cart right"),
        // 場所に合わない機械 (エンジン・操縦席・原子炉) の代わり。操作盤がいくつもある物は、全部同じ所に集める
        new(TaskTypes.AlignEngineOutput, Kind.Fishing, IslandMap.FishingTask, "Rod", IslandObjects.Rod, "地底の湖", "Underground Lake", "湖で釣りをする", "Go Fishing",
            "押している間、糸が下りる。魚に当てて3びき釣る", "Hold to lower the line. Catch 3 fish"),
        new(TaskTypes.FuelEngines, Kind.Crystal, IslandMap.CrystalTask, "Crystal", IslandObjects.Crystal, "水晶の間", "Crystal Room", "水晶を小さい順に並べる", "Sort the Crystals",
            "水晶を動かして、左から小さい順に並べる", "Drag the crystals into order, smallest on the left"),
        new(TaskTypes.StabilizeSteering, Kind.Prayer, IslandMap.PrayerTask, "Shrine", IslandObjects.Shrine, "神社", "Shrine", "お参りをする", "Pray at the Shrine",
            "お金を箱に入れて、鈴の綱を2回引く", "Drop the coin in the box, then pull the bell rope twice"),
        new(TaskTypes.CleanO2Filter, Kind.Cooking, IslandMap.CookingTask, "Pot", IslandObjects.Pot, "厨房", "Kitchen", "鍋を作る", "Cook a Hot Pot",
            "冷蔵庫の具を鍋へ → ぐるぐる混ぜる → 少し待つ → おわんによそう", "Food into the pot, stir it round, wait a little, then fill the bowls"),
        new(TaskTypes.StartReactor, Kind.Vanilla, IslandMap.GeneratorTask, "Generator", IslandObjects.Generator, "発電機室", "Generator Room", "発電機を動かす", "Start the Generator", null, null),
        new(TaskTypes.RecordTemperature, Kind.Onsen, IslandMap.OnsenTask, "Bath", IslandObjects.Bath, "露天風呂", "Open-air Bath", "お湯の温度を合わせる", "Adjust the Bath",
            "赤 = 熱くする、青 = ぬるくする。緑の所で手を離す", "Red = hotter, blue = colder. Let go inside the green mark", true),
        new(TaskTypes.InsertKeys, Kind.Keys, IslandMap.KeyTask, "Desk", IslandObjects.Desk, "玄関", "Lobby", "部屋のかぎを片づける", "Hang Up the Room Keys",
            "かぎを、同じ印の所へかける", "Hang each key under the same mark", true),
        new(TaskTypes.AssembleArtifact, Kind.Mushroom, IslandMap.MushroomTask, "Mushroom", IslandObjects.Mushroom, "キノコの洞", "Mushroom Cave", "光るキノコの順番", "Glowing Mushrooms",
            "光った順番を覚えて、同じ順番で押す", "Watch the order, then tap the mushrooms in the same order", true),
        new(TaskTypes.StoreArtifacts, Kind.Chest, IslandMap.ChestTask, "Chest", IslandObjects.Chest, "お宝の間", "Treasure Room", "宝箱のかぎを開ける", "Unlock the Treasure Chest",
            "押して絵を変え、上の紙と同じにする", "Tap to change the pictures until they match the note", true),
        new(TaskTypes.PolishRuby, Kind.Grave, IslandMap.GraveTask, "Grave", IslandObjects.Grave, "墓地", "Graveyard", "お墓をみがく", "Clean the Grave",
            "ブラシでこすって、コケを落とす", "Rub off the moss with the brush", true),
    };

    private const int Fungle = 5;
    private static AsyncOperationHandle ore;
    private static bool loading, mine; // mine = 自分で読んだ (だから自分で返す)
    private static float nextCheck;

    internal static Job Of(TaskTypes type)
    {
        if (!IslandStage.Active) return null;
        foreach (var job in Jobs) if (job.Type == type) return job;
        return null;
    }

    /// <summary>湖や洞くつなど、電気の盤を置くとおかしい部屋。ここへ電気を送るタスクは、全員の画面で最初から外す</summary>
    internal static bool NoPower(SystemTypes room) => room is SystemTypes.UpperEngine or SystemTypes.LowerEngine or SystemTypes.Shields or SystemTypes.Comms;

    // 場所に合わないので、最初から割り当てないタスク (ゴミ捨てレバー・健康診断・検査と、NoPower の部屋へ電気を送る物)
    private static bool Unwanted(NormalPlayerTask task)
    {
        if (task == null) return false;
        if (task.TaskType is TaskTypes.EmptyChute or TaskTypes.EmptyGarbage or TaskTypes.SubmitScan or TaskTypes.InspectSample) return true;
        var power = task.TryCast<DivertPowerTask>();
        return power != null && NoPower(power.TargetSystem);
    }

    // ===== スケルドに無いタスクを足す =====
    /// <summary>足すタスクの元と、その場所の操作盤を作る。割り当ての前に、全員の画面で同じように行う</summary>
    internal static void AddExtras(ShipStatus ship, Console[] consoles, Transform root, System.Action<Console, Job> place)
    {
        NormalPlayerTask card = null;
        foreach (var task in ship.CommonTasks) if (task != null && task.TaskType == TaskTypes.SwipeCard) card = task;
        Console reader = null;
        foreach (var console in consoles) if (console != null && console.TaskTypes != null && console.TaskTypes.Length == 1 && console.TaskTypes[0] == TaskTypes.SwipeCard) reader = console;
        if (card == null || reader == null) throw new System.InvalidOperationException("元にするカードのタスクがありません");

        // 元のタスクは、割り当てられるまで動かないように、消した物の中に入れておく
        var holder = new GameObject("Tasks");
        holder.transform.SetParent(root, false);
        holder.SetActive(false);
        // 配列はゲーム側の List から作る (Android版では Shell 側で Il2Cpp の配列を作れない)
        var tasks = new Il2CppSystem.Collections.Generic.List<NormalPlayerTask>();
        int removed = 0;
        foreach (var task in ship.ShortTasks)
        {
            if (Unwanted(task)) removed++;
            else tasks.Add(task);
        }
        var longTasks = new Il2CppSystem.Collections.Generic.List<NormalPlayerTask>();
        foreach (var task in ship.LongTasks)
        {
            if (Unwanted(task)) removed++;
            else longTasks.Add(task);
        }
        var all = new Il2CppSystem.Collections.Generic.List<Console>();
        foreach (var console in ship.AllConsoles) all.Add(console);
        foreach (var job in Jobs)
        {
            if (!job.Extra) continue;
            var task = Object.Instantiate(card, holder.transform);
            task.name = "TOH-Shell " + job.Kind;
            task.TaskType = job.Type;
            tasks.Add(task);

            var console = Object.Instantiate(reader, root);
            console.name = "TOH-Shell " + job.Kind;
            console.TaskTypes[0] = job.Type;
            all.Add(console);
            place(console, job);
        }
        ship.LongTasks = new Il2CppReferenceArray<NormalPlayerTask>(longTasks.ToArray().Pointer);
        ship.ShortTasks = new Il2CppReferenceArray<NormalPlayerTask>(tasks.ToArray().Pointer);
        ship.AllConsoles = new Il2CppReferenceArray<Console>(all.ToArray().Pointer);
        ship.AssignTaskIndexes(); // 割り当てで使う番号。ホストはゲームが後でもう一度付けるので、同じ付け方にそろえる
        var numbers = new List<int>();
        foreach (var task in ship.ShortTasks) if (System.Array.Exists(Jobs, j => j.Extra && j.Type == task.TaskType)) numbers.Add(task.Index);
        Logger.Info($"足したタスクの番号 {string.Join(", ", numbers)} / 短いタスク {ship.ShortTasks.Length} 長いタスク {ship.LongTasks.Length} (外した数 {removed})", "Island");
    }

    // ===== 鉱石: ゲームに入っているファングルの画面をそのまま使う =====
    /// <summary>自分に鉱石のタスクがある間だけ、ファングルの物を裏で読んでおく (スマホのメモリを空けておくため)</summary>
    internal static void Tick(PlayerControl player)
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + 1f;
        bool need = false;
        if (UtilsTask.HasTasks(player.Data, false))
            foreach (var task in player.myTasks)
                if (task != null && task.TaskType == Jobs[0].Type && !task.IsComplete) need = true;
        if (need) Load();
        else if (Minigame.Instance == null) Unload();
    }

    private static void Load()
    {
        if (loading) return;
        var prefabs = AmongUsClient.Instance.ShipPrefabs;
        if (prefabs == null || prefabs.Count <= Fungle) return;
        var ship = prefabs[Fungle];
        loading = true;
        Logger.Info("鉱石の画面を読み始めます", "Island");
        mine = !ship.OperationHandle.IsValid();
        ore = mine ? ship.LoadAssetAsync<GameObject>() : ship.OperationHandle;
    }

    /// <summary>もう使わない時に、読んだ分のメモリを返す</summary>
    internal static void Unload()
    {
        if (!loading) return;
        // マップの先読みの設定が ON なら、そちらも同じ物を使っているので残す
        if (mine && ore.IsValid() && !Main.PreloadMapAssets.Value) AmongUsClient.Instance.ShipPrefabs[Fungle].ReleaseAsset();
        loading = mine = false;
        nextCheck = 0f;
    }

    private static Minigame OrePrefab()
    {
        if (!loading || !ore.IsValid() || ore.Status != AsyncOperationStatus.Succeeded || ore.Result == null) return null;
        var ship = ore.Result.Cast<GameObject>().GetComponent<ShipStatus>();
        if (ship == null) return null;
        foreach (var list in new[] { ship.CommonTasks, ship.LongTasks, ship.ShortTasks })
            foreach (var task in list)
                if (task != null && task.TaskType == TaskTypes.MineOres) return task.MinigamePrefab;
        return null;
    }

    // ===== 開く =====
    /// <summary>温泉街のタスクなら開いて true。ふつうのタスクなら何もせず false</summary>
    internal static bool Open(Console console)
    {
        var player = PlayerControl.LocalPlayer;
        console.CanUse(player.Data, out bool canUse, out _);
        if (!canUse) return false; // 使えない時の動きはゲームに任せる
        var task = console.FindTask(player);
        var job = task == null ? null : Of(task.TaskType);
        if (job == null || job.Kind == Kind.Vanilla || Camera.main == null) return false; // Vanilla は、名前と場所だけ変えて画面は元のまま
        if (job.Kind != Kind.Ore)
        {
            IslandTaskGame.Open(console, task, job);
            return true;
        }
        Load();
        if (loading && ore.IsValid() && !ore.IsDone)
        {
            Logger.Info("鉱石の画面を読んでいる途中です", "Island");
            return true; // 少し待って、もう一度押してもらう
        }
        var prefab = OrePrefab();
        if (prefab == null)
        {
            Logger.Warn("鉱石の画面を読めなかったので、元のタスクを開きます", "Island");
            return false;
        }
        var game = Object.Instantiate(prefab);
        game.transform.SetParent(Camera.main.transform, false);
        game.transform.localPosition = new Vector3(0f, 0f, -50f);
        game.Console = console;
        game.Begin(task);
        return true;
    }

    /// <summary>タスクを終わりにする。スケルドのタスクによって段数が違うので、最後まで進める</summary>
    internal static void Finish(NormalPlayerTask task)
    {
        for (int i = 0; i < 100 && task != null && !task.IsComplete; i++) task.NextStep();
    }

    internal static void AppendText(NormalPlayerTask task, Job job, Il2CppSystem.Text.StringBuilder text)
    {
        string line = $"{job.Place}: {job.Name}";
        text.AppendLine(task.IsComplete ? $"<color=#00DD00FF>{line}</color>" : line);
    }
}

[HarmonyPatch(typeof(Console), nameof(Console.Use))]
internal static class IslandTaskUsePatch
{
    public static bool Prefix(Console __instance)
    {
        if (!IslandStage.Active) return true;
        try { return !IslandTasks.Open(__instance); }
        catch (System.Exception e)
        {
            Logger.Exception(e, "Island");
            if (Minigame.Instance != null) Minigame.Instance.ForceClose();
            return true;
        }
    }
}

[HarmonyPatch(typeof(NormalPlayerTask), nameof(NormalPlayerTask.AppendTaskText))]
internal static class IslandTaskTextPatch
{
    public static bool Prefix(NormalPlayerTask __instance, [HarmonyArgument(0)] Il2CppSystem.Text.StringBuilder sb)
    {
        var job = IslandTasks.Of(__instance.TaskType);
        if (job == null) return true;
        IslandTasks.AppendText(__instance, job, sb);
        return false;
    }
}

[HarmonyPatch(typeof(TranslationController), nameof(TranslationController.GetString), typeof(TaskTypes))]
internal static class IslandTaskNamePatch
{
    public static void Postfix([HarmonyArgument(0)] TaskTypes task, ref string __result) => __result = IslandTasks.Of(task)?.Name ?? __result;
}
