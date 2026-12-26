using System.Collections.Generic;
using UnityEngine;

namespace TownOfHost.Modules.Island;

// 温泉街だけのタスクの画面。遊び方は IslandTaskRules が決め、ここは絵を並べて、指とマウスを伝えるだけ。
// 会議や死亡で閉じる・Esc で閉じる・開いている間は歩けない、はゲームの Minigame の決まりにそのまま乗せる。
// Minigame だけでは部品にできないので、開き方以外に何もしない PlaceholderMinigame を土台に借りる (Begin は呼ばない)。
internal static class IslandTaskGame
{
    private const string ImagePath = "TownOfHost.Resources.ClientMode.Island.Tasks.png";
    private const float Depth = -50f, CloseRadius = 0.36f;
    private static readonly Vector2 CloseAt = new(-IslandTaskRules.Width / 2f / IslandTaskArt.Density - 0.32f, IslandTaskRules.Height / 2f / IslandTaskArt.Density - 0.2f);

    private static readonly Dictionary<string, Sprite> sprites = new();
    private static readonly List<SpriteRenderer> renderers = new();
    private static Texture2D texture;
    private static PlaceholderMinigame game;
    private static IslandTaskRules rules;
    private static bool wasHeld, started, finished; // started = 画面を開いた後に押し始めた指か

    internal static void Reset()
    {
        if (game != null) Object.Destroy(game.gameObject);
        foreach (var sprite in sprites.Values) if (sprite != null) Object.Destroy(sprite);
        if (texture != null) Object.Destroy(texture);
        sprites.Clear(); renderers.Clear();
        texture = null; game = null; rules = null;
    }

    internal static void Open(Console console, PlayerTask task, IslandTasks.Job job)
    {
        if (game != null) Object.Destroy(game.gameObject);
        renderers.Clear();
        int seed = IRandom.Instance.Next(int.MaxValue);
        rules = job.Kind switch
        {
            IslandTasks.Kind.Futon => new FutonRules(),
            IslandTasks.Kind.Shooting => new ShootingRules(seed),
            IslandTasks.Kind.Onsen => new OnsenRules(seed),
            IslandTasks.Kind.Keys => new KeyRules(seed),
            IslandTasks.Kind.Mushroom => new MushroomRules(seed),
            IslandTasks.Kind.Chest => new ChestRules(seed),
            IslandTasks.Kind.Grave => new GraveRules(seed),
            IslandTasks.Kind.Fishing => new FishingRules(seed),
            IslandTasks.Kind.Crystal => new CrystalRules(seed),
            IslandTasks.Kind.Prayer => new PrayerRules(),
            IslandTasks.Kind.Cooking => new CookingRules(seed),
            _ => new MinecartRules(seed),
        };
        finished = started = false;
        wasHeld = true; // 使うボタンを押した指のままでは、何もつかまない

        var obj = new GameObject("TOH-Shell " + job.Kind) { layer = LayerMask.NameToLayer("UI") };
        obj.transform.SetParent(Camera.main.transform, false);
        obj.transform.localPosition = new Vector3(0f, 0f, Depth);
        game = obj.AddComponent<PlaceholderMinigame>();
        // ここから下は Minigame.Begin と同じこと
        if (Minigame.Instance != null) Minigame.Instance.ForceClose();
        Minigame.Instance = game;
        game.Console = console;
        game.MyTask = task;
        game.MyNormTask = task.TryCast<NormalPlayerTask>();
        game.TransType = TransitionType.None;
        game.timeOpened = Time.realtimeSinceStartup;
        if (MapBehaviour.Instance != null) MapBehaviour.Instance.Close();
        PlayerControl.LocalPlayer.MyPhysics.SetNormalizedVelocity(Vector2.zero);

        var close = NewSprite(obj.transform, "Close");
        close.sprite = SpriteOf("Close");
        close.transform.localPosition = new Vector3(CloseAt.x, CloseAt.y, -1f);
        AddHint(obj.transform, job.Hint);
        rules.Tick(0f, true, -1f, -1f);
        Show();
        Logger.Info($"タスク {job.Kind} を開きました", "Island");
    }

    private static void AddHint(Transform parent, string hint)
    {
        var tracker = HudManager.Instance.roomTracker;
        if (tracker == null || tracker.text == null) return;
        var label = IslandPlaceName.Copy(tracker, parent);
        label.name = "Hint";
        label.gameObject.layer = parent.gameObject.layer;
        label.transform.localPosition = new Vector3(0f, IslandTaskRules.Height / 2f / IslandTaskArt.Density + 0.28f, -1f);
        label.alignment = TMPro.TextAlignmentOptions.Center;
        label.enableWordWrapping = false;
        label.fontSize = label.fontSizeMax = 2.2f;
        label.color = Color.white;
        label.text = hint;
    }

    internal static void Tick(float deltaTime)
    {
        if (rules == null) return;
        if (game == null || Minigame.Instance == null || Minigame.Instance.GetInstanceID() != game.GetInstanceID()) { rules = null; return; }
        var camera = Camera.main;
        if (camera == null) return;
        // 画面を閉じる途中と終わった後は、指を見ない
        bool held = Pointer(out var screen) && !finished, down = held && !wasHeld;
        Vector2 at = game.transform.InverseTransformPoint(camera.ScreenToWorldPoint(screen));
        if (down && (at - CloseAt).sqrMagnitude < CloseRadius * CloseRadius)
        {
            rules = null;
            game.Close();
            return;
        }
        started = held && (started || down);
        wasHeld = held;
        rules.Tick(deltaTime, started, at.x * IslandTaskArt.Density + IslandTaskRules.Width / 2f, IslandTaskRules.Height / 2f - at.y * IslandTaskArt.Density);
        Show();
        if (rules.Moved && !rules.Done && Constants.ShouldPlaySfx()) SoundManager.Instance.PlaySound(HudManager.Instance.TaskUpdateSound, false, 0.5f);
        rules.Moved = false;
        if (!rules.Done || finished) return;
        finished = true;
        IslandTasks.Finish(game.MyNormTask);
        game.StartCoroutine(game.CoStartClose(0.75f));
    }

    private static bool Pointer(out Vector3 screen)
    {
        if (Input.touchCount > 0)
        {
            var touch = Input.GetTouch(0);
            screen = touch.position;
            return touch.phase is not (TouchPhase.Ended or TouchPhase.Canceled);
        }
        screen = Input.mousePosition;
        return Input.GetMouseButton(0);
    }

    private static void Show()
    {
        for (int i = 0; i < rules.Parts.Count; i++)
        {
            if (i == renderers.Count) renderers.Add(NewSprite(game.transform, "Part" + i));
            var part = rules.Parts[i];
            var renderer = renderers[i];
            renderer.enabled = true;
            renderer.sprite = SpriteOf(part.Image);
            renderer.color = new Color(part.Shade, part.Shade, part.Shade, part.Alpha);
            var transform = renderer.transform;
            transform.localPosition = new Vector3((part.X - IslandTaskRules.Width / 2f) / IslandTaskArt.Density, (IslandTaskRules.Height / 2f - part.Y) / IslandTaskArt.Density, -0.01f * i);
            transform.localRotation = Quaternion.Euler(0f, 0f, part.Angle);
            transform.localScale = new Vector3(part.Scale, part.Scale, 1f);
        }
        for (int i = rules.Parts.Count; i < renderers.Count; i++) renderers[i].enabled = false;
    }

    private static SpriteRenderer NewSprite(Transform parent, string name)
    {
        var obj = new GameObject(name) { layer = parent.gameObject.layer };
        obj.transform.SetParent(parent, false);
        return obj.AddComponent<SpriteRenderer>();
    }

    private static Sprite SpriteOf(string name)
    {
        if (sprites.TryGetValue(name, out var sprite) && sprite != null) return sprite;
        if (texture == null)
        {
            using var stream = typeof(IslandTaskGame).Assembly.GetManifestResourceStream(ImagePath);
            using var memory = new System.IO.MemoryStream();
            stream.CopyTo(memory);
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            ImageConversion.LoadImage(texture, memory.ToArray(), true);
            texture.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontSaveInEditor;
        }
        var (x, y, w, h) = IslandTaskArt.Parts[name];
        // 絵の表は左上から、ゲームは左下から数える
        sprite = Sprite.Create(texture, new Rect(x, IslandTaskArt.Height - y - h, w, h), new Vector2(0.5f, 0.5f), IslandTaskArt.Density, 0, SpriteMeshType.FullRect);
        sprite.hideFlags |= HideFlags.HideAndDontSave;
        return sprites[name] = sprite;
    }
}
