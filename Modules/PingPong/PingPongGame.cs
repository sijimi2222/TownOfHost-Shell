using UnityEngine;

namespace TownOfHost.Modules.PingPong;

// 遊ぶ人の画面。自分の側の後ろから台を見る。球と点数は PingPongRules が決め、ここは絵を並べて、指とマウスを伝えるだけ。
// 開いている間は歩けない・Esc で閉じる、はゲームの Minigame の決まりに乗せる (温泉街のタスクの画面と同じ借り方)。
internal static class PingPongGame
{
    private const float Density = PingPongTable.Density, Depth = -50f, Trail = 9;
    // 点数の右。右上はチャットや設定のボタン、左下はスマホのスティックに隠れる
    private static readonly Vector2 ClosePoint = new(574f, 69f);

    private static PlaceholderMinigame game;
    private static Replica practice;
    private static Referee practiceReferee;
    private static CpuPlayer cpu;
    private static PoolablePlayer opponent;
    private static byte opponentId;
    private static SpriteRenderer table, net, ball, shadow, myBat, otherBat, board, panel;
    private static readonly SpriteRenderer[] trail = new SpriteRenderer[(int)Trail];
    private static TMPro.TextMeshPro myScore, otherScore, myName, otherName, hint, news, rally;
    private static readonly SwingTracker swing = new();
    private static Vector2 bat;
    private static float otherBatX, hitAt, newsUntil;
    private static float openedAt, satAt, downAt;
    private static int wished;
    private static bool match, wasSeated, wasHeld, resting;
    private static int struck, bounced, missed, oldScore;

    internal static bool Open => game != null;

    internal static void Reset()
    {
        if (game != null)
        {
            if (Minigame.Instance != null && Minigame.Instance.GetInstanceID() == game.GetInstanceID()) Minigame.Instance = null;
            Object.Destroy(game.gameObject);
        }
        game = null; opponent = null; practice = null; practiceReferee = null; cpu = null;
    }

    internal static void Begin(int wish)
    {
        var lobby = LobbyBehaviour.Instance;
        if (Open || lobby == null || Camera.main == null) return;
        var obj = new GameObject("TOH-Shell PingPong Game") { layer = LayerMask.NameToLayer("UI") };
        obj.transform.SetParent(lobby.transform, false); // ロビーが無くなると一緒に消える
        game = obj.AddComponent<PlaceholderMinigame>();
        if (Minigame.Instance != null) Minigame.Instance.ForceClose();
        Minigame.Instance = game;
        game.TransType = TransitionType.None;
        game.timeOpened = Time.realtimeSinceStartup;
        PlayerControl.LocalPlayer.MyPhysics.SetNormalizedVelocity(Vector2.zero);
        Follow();
        Build(obj.transform);
        match = wasSeated = resting = false;
        wasHeld = true; // 使うボタンを押した指では打たない
        bat = new Vector2(800f, 690f);
        swing.Clear();
        otherBatX = 0f; hitAt = -1f; newsUntil = 0f; openedAt = satAt = Time.time;
        wished = wish;
        opponentId = PingPongRules.Nobody;
        StartPractice();
        if (PingPongRoom.Known && PingPongRoom.Table.State.Full) News("PingPongBusy", 3.5f);
        else if (PingPongRoom.Known) { PingPongRoom.Sit(wish); News("PingPongPractice", 3.5f); }
        Logger.Info($"卓球を始めました (ホストの台:{PingPongRoom.Known})", "PingPong");
    }

    private static void Build(Transform root)
    {
        // 後ろにある画面のボタン (開始ボタンなど) を、ラケットを動かす指で押さないようにふさぐ
        var cover = root.gameObject.AddComponent<BoxCollider2D>();
        cover.size = new Vector2(40f, 20f);
        var stop = root.gameObject.AddComponent<PassiveButton>();
        stop.Colliders = new Collider2D[] { cover };
        stop.OnClick = new(); stop.OnMouseOut = new(); stop.OnMouseOver = new();
        var back = New("Panel", 800f, 450f, 0.1f); // 縦に長い画面で、上と下が空いた時の色
        back.transform.localScale = new Vector3(80f, 60f, 1f);
        back.color = Color.black;
        New("Room", 800f, 450f, 0f).transform.localScale = Vector3.one * (4f / 3f);
        otherBat = New("BatBlue", 0f, 0f, -0.75f);
        table = New("Table", 800f, 545f, -0.8f);
        net = New("Net", 800f, 430f, -0.9f);
        shadow = New("Dot", 0f, 0f, -0.82f);
        shadow.color = new Color(0.02f, 0.07f, 0.17f, 0.5f);
        for (int i = 0; i < trail.Length; i++) { trail[i] = New("Dot", 0f, 0f, 0f); trail[i].color = new Color(1f, 1f, 1f, 0.34f * (1f - i / Trail)); }
        ball = New("Ball", 0f, 0f, 0f);
        myBat = New("BatRed", 0f, 0f, -1.2f);
        myBat.color = new Color(1f, 1f, 1f, 0.92f);
        board = New("Score", 238f, 69f, -1.3f);
        New("Close", ClosePoint.x, ClosePoint.y, -1.3f);
        panel = New("Panel", 1340f, 853f, -1.1f); // ラケットの後ろ
        panel.transform.localScale = new Vector3(4.9f, 0.9f, 1f);
        myName = Text(root, 90f, 69f, 1.7f); myScore = Text(root, 194f, 69f, 4f);
        otherScore = Text(root, 282f, 69f, 4f); otherName = Text(root, 376f, 69f, 1.7f);
        rally = Text(root, 238f, 142f, 2.2f); hint = Text(root, 1340f, 853f, 1.8f, -1.15f); news = Text(root, 800f, 262f, 4.4f);
        var exit = Text(root, ClosePoint.x + 32f, ClosePoint.y, 2.6f);
        if (exit != null) exit.color = new Color(0.08f, 0.09f, 0.11f);
        Set(exit, Translator.GetString("PingPongExit"));
        if (rally != null) rally.color = new Color(1f, 0.85f, 0.29f);
        if (news != null) { news.color = new Color(1f, 0.85f, 0.29f); news.outlineWidth = 0.2f; news.outlineColor = new Color32(21, 22, 28, 255); }
        Set(myName, Translator.GetString("PingPongYou"));

        SpriteRenderer New(string image, float x, float y, float z)
        {
            var renderer = PingPongTable.NewSprite(root, image, image);
            renderer.transform.localPosition = At(x, y, z);
            return renderer;
        }
    }

    private static TMPro.TextMeshPro Text(Transform root, float x, float y, float size, float z = -1.4f)
    {
        var text = PingPongTable.NewText(root, size);
        if (text != null) text.transform.localPosition = At(x, y, z);
        return text;
    }

    private static Vector3 At(float x, float y, float z) => new((x - 800f) / Density, (450f - y) / Density, z);

    private static void Set(TMPro.TextMeshPro text, string value) { if (text != null && text.text != value) text.text = value; }

    private static void News(string key, float seconds)
    {
        Set(news, Translator.GetString(key));
        newsUntil = Time.time + seconds;
    }

    // カメラに付いて動き、拡大していても同じ大きさに見せる
    private static bool Follow()
    {
        var camera = Camera.main;
        if (camera == null) return false;
        var transform = game.transform;
        var at = camera.transform.position;
        transform.position = new Vector3(at.x, at.y, at.z + Depth);
        float size = camera.orthographicSize / 3f, parent = transform.parent == null ? 1f : transform.parent.lossyScale.x;
        // 縦長の画面でも台の左右が切れないようにする
        size *= Mathf.Min(1f, camera.aspect / (1500f / 900f)) / (parent == 0f ? 1f : parent);
        transform.localScale = new Vector3(size, size, 1f);
        return true;
    }

    private static void StartPractice()
    {
        practice = new Replica();
        practiceReferee = new Referee();
        oldScore = 0;
        var table = practice;
        practiceReferee.Changed += state => table.Hear(state, PingPongRoom.Now);
        practiceReferee.Shown += shot => table.Hear(shot, PingPongRoom.Now);
        practiceReferee.Sit(0, 0, PingPongRoom.Now);
        practiceReferee.Sit(PingPongRules.Cpu, 1, PingPongRoom.Now);
        cpu = new CpuPlayer(IRandom.Instance.Next(int.MaxValue));
        struck = bounced = missed = -1;
    }

    internal static void Tick(float deltaTime)
    {
        if (game is null) return;
        // Esc などで閉じられた
        if (game == null || Minigame.Instance == null || Minigame.Instance.GetInstanceID() != game.GetInstanceID()) { End(); return; }
        if (!Follow()) return;
        double now = PingPongRoom.Now;

        // 対戦か、練習か
        int seat = PingPongRoom.MySide;
        if (seat >= 0) wasSeated |= Time.time - openedAt > 2f; // 開き直した時は、前に立った知らせが後から届くことがある
        else if (wasSeated) // 打たずに席が空いた
        {
            End();
            Logger.seeingame(Translator.GetString("PingPongAway"));
            return;
        }
        else if (PingPongRoom.Known && !PingPongRoom.Table.State.Full && Time.time - satAt > 2f)
        {
            satAt = Time.time; // 台が空いたら座る
            PingPongRoom.Sit(wished);
        }
        bool full = seat >= 0 && PingPongRoom.Table.State.Full;
        if (full != match)
        {
            match = full;
            struck = bounced = missed = -1;
            oldScore = 0;
            otherBatX = 0f;
            if (!match) StartPractice();
            News(match ? "PingPongFound" : "PingPongLeft", 2f);
        }
        int side = match ? seat : 0;
        var play = match ? PingPongRoom.Table : practice;
        if (!match)
        {
            practiceReferee.Tick(now);
            if (!practiceReferee.State.Full) practiceReferee.Sit(practiceReferee.State.Seat0 == PingPongRules.Nobody ? (byte)0 : PingPongRules.Cpu, -1, now);
            cpu.Tick(practiceReferee, play, now);
        }

        // 指とマウス
        bool touch = Input.touchCount > 0, held = Pointer(out var pointer), down = held && !wasHeld, up = !held && wasHeld;
        wasHeld = held;
        if (down && Mathf.Abs(pointer.x - ClosePoint.x) < 112f && Mathf.Abs(pointer.y - ClosePoint.y) < 56f) { End(); return; }
        var target = new Vector2(Mathf.Clamp(pointer.x, 330f, 1270f), Mathf.Clamp(pointer.y - (touch ? 70f : 0f), 540f, 780f));
        if (!held && Main.IsAndroid()) target = bat; // 指を離している間は動かさない
        bat = target;
        // 振った向きは、ラケットの絵を止める前の、指とマウスの場所で見る (絵は台の手前だけを動くので、上に振った分が消えてしまう)
        if (held || !Main.IsAndroid()) swing.Add(now, PingPongRules.PaddleFromScreen(pointer.x), (450f - pointer.y) / 565f, Time.time - openedAt < 0.4f || down && touch);
        float turn = side == 0 ? 1f : -1f, hand = turn * PingPongRules.PaddleFromScreen(bat.x);
        if (down) downAt = Time.time;

        if (play.Serving(now) == side)
        {
            // PC はクリック、スマホは軽くタップして離すか、上へ振ってサーブ。どちらも振った向きへ飛ぶ
            bool tapped = touch || Main.IsAndroid() ? up && Time.time - downAt < 0.25f : down;
            if (tapped || swing.Swung(now, now - 0.12) && swing.SpeedY > (touch ? PingPongRules.SwingSpeed : 2.2f)) Hit(PingPongRules.Clamp(hand, -1f, 1f), 0, now - 0.2);
        }
        else if (play.Receiving == side && missed != play.Shot.Number)
        {
            float late = play.Elapsed(now) - play.Shot.Time;
            if (swing.Hits(turn * play.Shot.To, now - late, now)) Hit(play.Shot.To, play.Rally, now - late - SwingTracker.Early);
            else if (late > PingPongRules.Late)
            {
                missed = play.Shot.Number;
                if (match) PingPongRoom.Miss(missed); else practiceReferee.Miss(0, missed, now);
            }
        }

        Show(play, side, now, deltaTime, held || !Main.IsAndroid());

        void Hit(float at, int count, double since)
        {
            var (x, y) = swing.Best(since);
            var shot = PingPongRules.Return(side, (ushort)(play.State.Number + 1), at, hand, turn * x, y, count);
            hitAt = Time.time;
            if (match) PingPongRoom.Shoot(shot); else practiceReferee.Shoot(0, shot, now);
        }
    }

    private static void End()
    {
        PingPongRoom.Leave();
        Reset();
    }

    private static bool Pointer(out Vector2 at)
    {
        bool held;
        Vector3 screen;
        if (Input.touchCount > 0)
        {
            var touch = Input.GetTouch(0);
            screen = touch.position;
            held = touch.phase is not (TouchPhase.Ended or TouchPhase.Canceled);
        }
        else { screen = Input.mousePosition; held = Input.GetMouseButton(0); }
        Vector2 local = game.transform.InverseTransformPoint(Camera.main.ScreenToWorldPoint(screen));
        at = new Vector2(local.x * Density + 800f, 450f - local.y * Density);
        return held;
    }

    // ---- 見せる ----

    private static void Show(Replica play, int side, double now, float deltaTime, bool held)
    {
        var state = play.State;
        ShowOpponent(match ? state.Seat(1 - side) : PingPongRules.Cpu);

        // 球
        int serving = play.Serving(now);
        bool wait = play.Receiving != side, shown = play.TryBall(now, wait, out var at);
        float hand = PingPongRules.PaddleFromScreen(bat.x);
        if (!shown && serving >= 0)
        {
            shown = true;
            float x = serving == side ? (side == 0 ? hand : -hand) : (side == 0 ? otherBatX : -otherBatX);
            at = PingPongRules.Ball(new Shot(serving, 0, x, x, 1f), 0f);
        }
        ball.enabled = shown;
        if (shown) Place(ball, PingPongRules.Seen(side, at), 1f / 30f);
        bool onTable = shown && at.Y >= 0f && at.Z >= 0f && at.Z <= PingPongRules.Length && Mathf.Abs(at.X) <= PingPongRules.HalfWidth;
        shadow.enabled = onTable;
        if (onTable)
        {
            var seen = PingPongRules.Seen(side, at);
            var (x, y, size) = PingPongRules.Project(seen.X, 0f, seen.Z);
            shadow.transform.localPosition = At(x, y, -0.82f);
            size *= PingPongRules.BallRadius / 31f;
            shadow.transform.localScale = new Vector3(size, size * 0.52f, 1f);
        }
        float elapsed = play.Elapsed(now);
        for (int i = 0; i < trail.Length; i++)
        {
            float time = Mathf.Min(elapsed, play.Shot.Time) - (i + 1) * 0.022f;
            trail[i].enabled = shown && play.Receiving >= 0 && elapsed < play.Shot.Time && time > 0f;
            if (trail[i].enabled) Place(trail[i], PingPongRules.Seen(side, PingPongRules.Ball(play.Shot, time)), (0.92f - i * 0.07f) / 31f);
        }

        // 自分のラケット。打った時だけ少し大きくなる
        float pop = Mathf.Clamp01(1f - (Time.time - hitAt) / 0.14f), lean = Mathf.Clamp((bat.x - 800f) * 0.045f - (held ? swing.SpeedX : 0f) * 4f, -38f, 38f);
        myBat.transform.localPosition = At(bat.x, bat.y - pop * 26f, -1.2f) + Quaternion.Euler(0f, 0f, lean) * new Vector3(0f, -45f / Density, 0f);
        myBat.transform.localRotation = Quaternion.Euler(0f, 0f, lean);
        myBat.transform.localScale = Vector3.one * (1f + pop * 0.12f);

        // 相手は球の来る所へ動く (相手の手の細かい動きは送っていない)
        float aim = play.Receiving < 0 ? 0f : play.Receiving == side ? play.Shot.From : play.Shot.To;
        otherBatX = Mathf.Lerp(otherBatX, side == 0 ? aim : -aim, Mathf.Clamp01(deltaTime * 7f));
        var far = PingPongRules.Project(otherBatX, 0.2f, PingPongRules.Length + 0.18f);
        otherBat.transform.localPosition = At(far.X, far.Y, -0.75f);
        otherBat.transform.localScale = Vector3.one * 0.35f;
        otherBat.transform.localRotation = Quaternion.Euler(0f, 0f, 20f);
        if (opponent != null) opponent.transform.localPosition = At(800f + (far.X - 800f) * 0.8f + 62f, 262f, -0.4f);

        // 文字
        Set(myScore, state.Score(side).ToString());
        Set(otherScore, state.Score(1 - side).ToString());
        int count = play.Rally;
        bool rallying = state.Phase == Phase.Rally && count >= 5;
        Set(rally, rallying ? string.Format(Translator.GetString("PingPongRally"), count) + (count % 10 < 4 && count >= 10 ? "  " + Translator.GetString("PingPongFast") : "") : "");
        Set(hint, Translator.GetString(serving >= 0 && serving != side ? "PingPongTheirServe" : "PingPongHint"));
        bool rest = play.Resting(now);
        if (rest && !resting && state.Score0 + state.Score1 > 0)
        {
            bool mine = state.Score(side) > oldScore;
            oldScore = state.Score(side);
            if (state.Phase == Phase.Over) News(state.Score(side) > state.Score(1 - side) ? "PingPongWin" : "PingPongLose", 4f);
            else News(mine ? "PingPongPoint" : "PingPongLost", 1f);
            PingPongTable.Knock(0.5f, mine ? 1.2f : 0.7f);
        }
        resting = rest;
        if (state.Score(side) < oldScore) oldScore = 0; // 次の試合
        if (Time.time > newsUntil) Set(news, serving == side ? Translator.GetString("PingPongServe") : "");
        PingPongTable.Sounds(play, now, 0.6f, ref struck, ref bounced);
    }

    private static void Place(SpriteRenderer renderer, (float X, float Y, float Z) at, float size)
    {
        var (x, y, scale) = PingPongRules.Project(at.X, at.Y, at.Z);
        // 台の向こうへ落ちた球は台に隠れ、ネットの向こうの球はネットに隠れる
        float z = at.Z > PingPongRules.Length && at.Y < 0f ? -0.78f : at.Z > PingPongRules.Length / 2f ? -0.86f : -1f;
        renderer.transform.localPosition = At(x, y, z);
        renderer.transform.localScale = Vector3.one * (scale * PingPongRules.BallRadius * size);
    }

    private static void ShowOpponent(byte id)
    {
        if (opponentId == id) return;
        opponentId = id;
        if (opponent != null) Object.Destroy(opponent.gameObject);
        opponent = null;
        var player = id == PingPongRules.Cpu ? null : PingPongRoom.Find(id);
        string name = player == null ? "CPU" : player.Data.GetLogPlayerName().RemoveHtmlTags().Replace("\n", " ").Trim();
        Set(otherName, name.Length > 6 ? name[..6] : name);
        try
        {
            opponent = Object.Instantiate(HudManager.Instance.IntroPrefab.PlayerPrefab, game.transform);
            // CPU は、自分と同じ姿で相手をする
            opponent.UpdateFromPlayerData(player == null ? PlayerControl.LocalPlayer.Data : player.Data, PlayerOutfitType.Default, PlayerMaterial.MaskType.None, false, null, true);
            opponent.ToggleName(false);
            opponent.cosmetics.SetEnabledColorblind(false);
            opponent.SetFlipX(true);
            opponent.transform.localScale = new Vector3(1f, 1f, 0.2f);
            foreach (var part in opponent.GetComponentsInChildren<Renderer>(true)) { part.gameObject.layer = game.gameObject.layer; part.sortingOrder = 0; }
        }
        catch (System.Exception e) { Logger.Warn($"相手の絵を出せませんでした: {e.Message}", "PingPong"); } // 絵が無くても遊べる
    }
}
