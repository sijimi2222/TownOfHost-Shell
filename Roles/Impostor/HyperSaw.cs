using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// ハイパーソー(UchuAddon (UcA) のハイパーソーを参考。コードはShellで新しく書いた。出典は 2026-12-23 に NoS から UcA に訂正):
// ・ペットボタンでチェーンソーを取り出す。取り出している間は、歩いた向きへ長い刃が伸びる(剣士・欲張りサンタと同じく5度刻み)
// ・刃に触れた人(仲間のインポスター以外)はその場で死ぬ。一度に何人でもキルできる
// ・取り出している間にファントムボタンを押すと、剣士と同じように向いている方へ140度振り下ろす(刃に入った人をまとめて切る)
// ・取り出している間は刃が全員に見え、名前の下に作動音の文字が出る(ばれやすい)
// ・もう一度ペットボタンを押すと収納する。決めた時間が過ぎても自動で収納する。収納すると取り出しのクールダウンが始まる
// 刃は名前欄の文字で描いた絵(欲張りサンタの網と同じ SantaTile を使う)。
// 送信量を抑えるため、刃の位置は0.15秒ごと・動いた時だけ送り、絵は向きが変わった時だけ送り直す。
public sealed class HyperSaw : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(HyperSaw),
            player => new HyperSaw(player),
            CustomRoles.HyperSaw,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1003100,
            SetupOptionItem,
            "hsw",
            "#ff7a1a",
            OptionSort: (0, -23),
            from: From.UchuAddon,
            isNewRole: true
        );

    public HyperSaw(PlayerControl player) : base(RoleInfo, player)
    {
        context = new RoleAbilityContext(this);
        CustomRoleManager.SuffixOthers.Add(SuffixForOthers);
    }

    static OptionItem OptionKillCooldown, OptionSawCooldown, OptionSawDuration, OptionSawSize, OptionSawSpeed,
        OptionShowNoise, OptionCanKill, OptionCanVent, OptionSpinCooldown;
    enum OptionName
    {
        HyperSawCooldown, HyperSawDuration, HyperSawSize, HyperSawSpeed, HyperSawShowNoise, HyperSawCanKill, HyperSawSpinCooldown
    }

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSawCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.HyperSawCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSawDuration = FloatOptionItem.Create(RoleInfo, 12, OptionName.HyperSawDuration, new(3f, 60f, 1f), 15f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSawSize = FloatOptionItem.Create(RoleInfo, 13, OptionName.HyperSawSize, new(0.5f, 2f, 0.05f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionSawSpeed = FloatOptionItem.Create(RoleInfo, 14, OptionName.HyperSawSpeed, new(0.1f, 1.5f, 0.05f), 0.8f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionShowNoise = BooleanOptionItem.Create(RoleInfo, 15, OptionName.HyperSawShowNoise, true, false);
        OptionCanKill = BooleanOptionItem.Create(RoleInfo, 16, OptionName.HyperSawCanKill, true, false);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 17, GeneralOption.CanVent, true, false);
        OptionSpinCooldown = FloatOptionItem.Create(RoleInfo, 18, OptionName.HyperSawSpinCooldown, new(0f, 60f, 0.5f), 0f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    readonly RoleAbilityContext context;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;

    // 向き(最後に歩いた向き)
    Vector2 facing = Vector2.right;
    Vector2? lastPos;

    // 取り出している間
    bool active;
    float activeUntil;
    float nextDrawAt;          // これより前は取り出せない(取り出しのクールダウン)
    bool cooldownShown;        // 「クールダウン中」の表示を出しているか
    bool turnStarted;          // このターンの最初の待ち時間を入れたか

    // 振り回し(剣士・欲張りサンタと同じ振り方)
    bool spinning;
    float spinStart;
    int spinFrame = -1;
    float spinCenter;
    const int SpinFrames = 6;
    const float SpinFrameTime = 0.05f;
    const float SpinArc = 140f;
    const float SpinHold = 0.15f;

    // 足の速さ
    float savedSpeed = -1f, forcedSpeed = -1f;

    // 見た目(全員に見える)。刃は行で分けて最大3枚。会議で消えるので試合に戻るたびに作り直す
    const int MaxTiles = 3;
    const float PoolSpawnDelay = 3f;
    const float SendInterval = 0.15f;
    readonly List<SantaTile> tiles = new();
    float poolSpawnAt = -1f;
    bool PoolReady => tiles.Count == MaxTiles && tiles.All(t => t.Created);
    string shownKey = "";
    Vector2 shownAt;
    float nextSendAt;
    int shownAngle;

    const float BodyRadius = 0.3f; // 刃との当たりに足す、体の半径
    // キルが防がれた人(守護など)へ毎フレーム試さないよう、1人ごとに間を空ける
    readonly Dictionary<byte, float> retryAt = new();
    const float RetryInterval = 1f;

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseKillButton() => Player.IsAlive() && OptionCanKill.GetBool();
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public override bool OnEnterVent(PlayerPhysics physics, int ventId) => OptionCanVent.GetBool() && !active;
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionSpinCooldown.GetFloat();
    public override bool CanUseAbilityButton() => Player.IsAlive();
    bool IUsePhantomButton.IsPhantomRole => true;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override string GetAbilityButtonText() => GetString("HyperSawSpinButton");

    public override void Add()
    {
        nextDrawAt = 0f;
        turnStarted = false;

        PetActionManager.Register(Player.PlayerId, OnPetUsed);
    }

    public override void OnDestroy()
    {
        if (PetActionManager.Handlers.TryGetValue(Player.PlayerId, out var handler) && handler == (Action)OnPetUsed)
            PetActionManager.Unregister(Player.PlayerId);
        Stow(false);
        RemovePool();
        CustomRoleManager.SuffixOthers.Remove(SuffixForOthers);
        disposed = true;
    }

    // ===== ペットボタン: 取り出す ⇔ 収納する =====

    void OnPetUsed()
    {
        if (AmongUsClient.Instance?.AmHost != true || !CanAct) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        if (active)
        {
            if (spinning) return;
            Stow(true);
            return;
        }
        if (Time.time < nextDrawAt || Player.inVent || OnLadder() || !PoolReady) return;
        active = true;
        activeUntil = Time.time + OptionSawDuration.GetFloat();
        nextSendAt = 0f;
        SetSpeed(OptionSawSpeed.GetFloat());
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} がチェーンソーを取り出した", nameof(HyperSaw));
        NotifyState();
    }

    // ===== ファントムボタン: 取り出している間だけ、刃を一回転させて振り回す =====

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = false;
        ResetCooldown = false;
        if (AmongUsClient.Instance?.AmHost != true || !CanAct) return;
        if (!active || spinning || !GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        ResetCooldown = true;
        spinning = true;
        spinStart = Time.time;
        spinFrame = -1;
        spinCenter = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} がチェーンソーを振り回した", nameof(HyperSaw));
    }

    bool OnLadder() => Player.onLadder || Player.inMovingPlat
        || Player.MyPhysics == null || Player.MyPhysics.Animations.IsPlayingAnyLadderAnimation();

    void Stow(bool notify)
    {
        if (!active) return;
        active = false;
        spinning = false;
        nextDrawAt = Time.time + OptionSawCooldown.GetFloat();
        cooldownShown = notify;
        RestoreSpeed();
        HideSaw();
        if (notify && !disposed && Player != null)
        {
            Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} がチェーンソーを収納した", nameof(HyperSaw));
            NotifyState();
        }
    }

    // 作動音の文字は全員に見えるので、全員の表示を1回だけ更新する
    void NotifyState()
    {
        if (OptionShowNoise.GetBool()) UtilsNotifyRoles.NotifyRoles();
        else UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    void SetSpeed(float rate)
    {
        if (savedSpeed < 0f) savedSpeed = Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var now) ? now : Main.NormalOptions.PlayerSpeedMod;
        forcedSpeed = savedSpeed * rate;
        Main.AllPlayerSpeed[Player.PlayerId] = forcedSpeed;
        Player.MarkDirtySettings();
    }

    void RestoreSpeed()
    {
        if (savedSpeed < 0f) return;
        // 取り出している間にほかの役職が速さを変えていたら、そちらを優先する
        if (Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var now) && Mathf.Abs(now - forcedSpeed) < 0.0001f)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed;
            Player.MarkDirtySettings();
        }
        savedSpeed = forcedSpeed = -1f;
    }

    void TrackFacing()
    {
        var pos = Player.GetTruePosition();
        if (lastPos is Vector2 last)
        {
            var d = pos - last;
            // 瞬間移動は向きに入れない
            if (d.magnitude > 0.004f && d.magnitude < 1f) facing = d.normalized;
        }
        else if (facing == Vector2.right && Player.cosmetics.FlipX) facing = Vector2.left;
        lastPos = pos;
    }

    // 5度刻み(剣士・欲張りサンタと同じ)
    int FacingAngle() => Quantize(Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg);
    static int Quantize(float angle) => ((Mathf.RoundToInt(angle / 5f) * 5) % 360 + 360) % 360;

    // ===== 毎フレーム =====

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        if (!CanAct)
        {
            Stow(Player.IsAlive());
            if (!Player.IsAlive()) RemovePool();
            return;
        }
        if (!turnStarted)
        {
            // 試合の始まりと会議の後は、すぐに取り出せないようにクールダウンから始める
            turnStarted = true;
            nextDrawAt = Time.time + OptionSawCooldown.GetFloat();
            cooldownShown = true;
        }
        EnsurePool();
        TrackFacing();
        if (!active)
        {
            // 取り出しのクールダウンが明けたら、「クールダウン中」の表示を消す
            if (cooldownShown && Time.time >= nextDrawAt)
            {
                cooldownShown = false;
                UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
            }
            return;
        }
        if (Player.inVent || !GameStates.IsInTask)
        {
            Stow(true);
            return;
        }
        if (Time.time >= activeUntil)
        {
            Logger.Info("取り出せる時間を過ぎたので収納した", nameof(HyperSaw));
            Stow(true);
            return;
        }
        if (spinning)
        {
            var t = Time.time - spinStart;
            var frame = Mathf.Min(SpinFrames, Mathf.FloorToInt(t / SpinFrameTime));
            if (t >= SpinFrames * SpinFrameTime + SpinHold)
            {
                spinning = false;
            }
            else if (frame != spinFrame)
            {
                spinFrame = frame;
                // 左右どちらを向いていても、体の外側から内側へ振り下ろす向きにする(剣士と同じ)
                var sign = Mathf.Cos(spinCenter * Mathf.Deg2Rad) >= 0f ? -1f : 1f;
                var from = spinCenter - sign * SpinArc * 0.5f;
                ShowSaw(Quantize(from + sign * SpinArc * (frame / (float)SpinFrames)), force: true);
            }
            CutTouching();
            return;
        }
        ShowSaw(FacingAngle());
        CutTouching();
    }

    /// <summary>刃に触れている人をキルする</summary>
    void CutTouching()
    {
        if (!PoolReady || shownKey == "") return;
        var cell = tiles[0].CellWorld > 0f ? tiles[0].CellWorld : 0.06f;
        var art = SawArt.Get(shownAngle, OptionSawSize.GetFloat());
        // 刃の付け根と先(手元からの距離、ワールド座標)
        var length = art.CellsPerUnit * cell;
        var dir = (Vector2)(Quaternion.Euler(0f, 0f, shownAngle) * Vector3.right);
        var hand = HandPosition();
        var bladeFrom = hand + dir * (SawArt.BladeStart * length);
        var bladeTo = hand + dir * (SawArt.BladeEnd * length);
        var reach = SawArt.BladeHalfWidth * length + BodyRadius;

        var victims = PlayerCatch.AllAlivePlayerControls
            .Where(t => t != null && !Is(t) && t.IsAlive() && !t.inVent)
            .Where(t => !Player.IsTeammate(t) || SuddenDeathMode.NowSuddenDeathMode)
            .Where(t => !retryAt.TryGetValue(t.PlayerId, out var at) || Time.time >= at)
            .Where(t => DistanceToSegment(t.GetTruePosition(), bladeFrom, bladeTo) <= reach)
            .ToList();
        foreach (var victim in victims)
        {
            retryAt[victim.PlayerId] = Time.time + RetryInterval;
            Logger.Info($"{victim.GetNameWithRole().RemoveHtmlTags()} がチェーンソーに触れた", nameof(HyperSaw));
            CustomRoleManager.OnCheckMurder(Player, victim, Player, victim, true, deathReason: CustomDeathReason.Kill);
        }
    }

    static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector2.Distance(p, a + ab * t);
    }

    Vector2 HandPosition() => (Vector2)Player.transform.position + new Vector2(0f, -0.1f);

    // ===== 刃の表示 =====

    void ShowSaw(int angle, bool force = false)
    {
        if (!PoolReady) return;
        var key = $"saw:{angle}";
        var home = (Vector2)Player.transform.position;
        if (!force && key == shownKey && (Time.time < nextSendAt || Vector2.Distance(home, shownAt) < 0.05f)) return;
        if (!force && Time.time < nextSendAt) return;
        nextSendAt = Time.time + SendInterval;
        if (tiles[0].DrawHeld(new(ClientArt.Saw, SawArt.Length(OptionSawSize.GetFloat()), angle), Player, SawArt.Cell(OptionSawSize.GetFloat())))
        {
            shownKey = key;
            shownAngle = angle;
            shownAt = home;
            return;
        }
        var art = SawArt.Get(angle, OptionSawSize.GetFloat());
        var dirUnit = (Vector2)(Quaternion.Euler(0f, 0f, angle) * Vector3.right);
        var hand = HandPosition();
        for (var i = 0; i < tiles.Count; i++)
        {
            if (i >= art.Chunks.Count)
            {
                if (key != shownKey) tiles[i].Hide();
                continue;
            }
            var chunk = art.Chunks[i];
            tiles[i].ShowCell(chunk.Text, hand, dirUnit * art.CenterCells, chunk.CenterCells, chunk.WidthCells);
        }
        if (art.Chunks.Count > tiles.Count)
            Logger.Warn($"チェーンソーの絵が {art.Chunks.Count}枚に分かれました(載せられるのは{tiles.Count}枚)", nameof(HyperSaw));
        shownKey = key;
        shownAngle = angle;
        shownAt = home;
    }

    void HideSaw()
    {
        shownKey = "";
        foreach (var t in tiles) t.Hide();
    }

    void EnsurePool()
    {
        if (tiles.Count == MaxTiles && tiles.All(t => !t.Failed)) return;
        if (tiles.Count > 0) RemovePool();
        if (poolSpawnAt < 0f) { poolSpawnAt = Time.time + PoolSpawnDelay; return; }
        if (Time.time < poolSpawnAt) return;
        poolSpawnAt = -1f;
        for (var i = 0; i < MaxTiles; i++) tiles.Add(new SantaTile());
    }

    void RemovePool()
    {
        foreach (var t in tiles) t.Despawn();
        tiles.Clear();
        poolSpawnAt = -1f;
        shownKey = "";
    }

    void ClearForMeeting()
    {
        Stow(false);
        RemovePool();
        turnStarted = false;
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => ClearForMeeting();
    public override void OnStartMeeting() => ClearForMeeting();

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive()) return "";
        if (!PoolReady) return Utils.ColorString(Color.gray, GetString("HyperSawPreparing"));
        if (active) return Utils.ColorString(RoleInfo.RoleColor, GetString("HyperSawActive"));
        if (Time.time < nextDrawAt) return Utils.ColorString(Color.gray, GetString("HyperSawCoolingDown"));
        return Utils.ColorString(RoleInfo.RoleColor, GetString("HyperSawReady"));
    }

    // 取り出している間は、ほかの全員にもハイパーソーの名前の下に作動音の文字が見える
    string SuffixForOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        if (isForMeeting || disposed || !active || !OptionShowNoise.GetBool()) return "";
        if (seen == null || !Is(seen) || Is(seer) || !Player.IsAlive()) return "";
        return Utils.ColorString(RoleInfo.RoleColor, GetString("HyperSawNoise"));
    }
}

/// <summary>チェーンソーのドット絵。角度ごとに描いて、名前の上限に収まるよう行で分ける</summary>
public static class SawArt
{
    public sealed class Chunk
    {
        public string Text;
        public Vector2 CenterCells; // 絵全体の中心からのずれ(マス、上が+)
        public int WidthCells;
    }
    public sealed class Rendered
    {
        public List<Chunk> Chunks = new();
        public float CenterCells;   // 手元から絵の中心までの距離(マス)
        public float CellsPerUnit;  // 長さ1(手元から刃先まで)が何マスか
    }

    // o:縁 b:本体 h:持ち手 g:刃 k:刃の歯
    static readonly Dictionary<char, string> Colors = new()
    {
        ['o'] = "#111", ['b'] = "#ff7a1a", ['h'] = "#333", ['g'] = "#c9d1d9", ['k'] = "#6b7280",
    };
    const int N = 24;           // マス数
    const int ByteLimit = 760;  // 名前の上限(800)から、体を離す空行(NameArtLift)と余裕を引いた値
    const float Span = 1.04f;   // マス目の範囲(長さ 1 に対して)
    public const float BladeStart = 0.38f, BladeEnd = 1f, BladeHalfWidth = 0.06f;

    static readonly Dictionary<string, Rendered> Cache = new();

    public static Rendered Get(int angle, float size)
    {
        var key = $"{angle}:{size:0.00}";
        if (Cache.TryGetValue(key, out var r)) return r;
        if (Cache.Count > 300) Cache.Clear();
        r = Render(angle, size);
        Cache[key] = r;
        return r;
    }

    // チェーンソーの形。u: 手元(0)から刃先(1)へ、v: 横方向
    static char Sample(float u, float v, float outline)
    {
        // 持ち手
        if (u >= 0f && u < 0.12f && Mathf.Abs(v) <= 0.03f) return 'h';
        // 本体
        if (u >= 0.1f && u < BladeStart)
        {
            if (Mathf.Abs(v) <= 0.09f) return 'b';
            if (Mathf.Abs(v) <= 0.09f + outline) return 'o';
            return '.';
        }
        // 刃(先は丸い)
        if (u >= BladeStart && u <= BladeEnd)
        {
            var tip = BladeEnd - BladeHalfWidth;
            var r = u > tip ? Mathf.Sqrt((u - tip) * (u - tip) + v * v) : Mathf.Abs(v);
            if (r <= BladeHalfWidth - outline) return 'g';
            if (r <= BladeHalfWidth) return 'k';
            if (r <= BladeHalfWidth + outline * 0.8f) return 'o';
        }
        return '.';
    }

    /// <summary>クライアントモードの大きさ: 1マスと、手元から刃先までの長さ(ワールド)</summary>
    public static float Cell(float size) => Mathf.RoundToInt(1450f * size / N) * NameArtLift.CellPerPercent;
    public static float Length(float size) => N / Span * Cell(size);

    static Rendered Render(int angle, float size)
    {
        var rad = angle * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        var outline = 0.8f / N;
        var grid = new char[N, N];
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                var px = ((x + 0.5f) / N - 0.5f) * Span;
                var py = -(((y + 0.5f) / N - 0.5f) * Span);
                grid[y, x] = Sample(px * c + py * s + 0.5f, -px * s + py * c, outline);
            }

        int minX = N, maxX = -1, minY = N, maxY = -1;
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                if (grid[y, x] == '.') continue;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        var result = new Rendered { CenterCells = 0.5f * N / Span, CellsPerUnit = N / Span };
        if (maxY < 0) return result;

        // 1マスの大きさ(欲張りサンタの網と同じ決め方。設定の「チェーンソーの大きさ」で変えられる)
        var sizePercent = Mathf.RoundToInt(1450f * size / N);
        var header = $"<size={sizePercent}%><line-height=0.8em><mspace=0.8em>";
        const string footer = "</mspace></line-height></size>";
        var baseBytes = Encoding.UTF8.GetByteCount(header + footer);

        // 行の長さをそろえる(中央寄せで行がずれないように、右端まで透明マスで埋める)
        var width = maxX - minX + 1;
        var lines = new List<string>();
        for (var y = minY; y <= maxY; y++)
        {
            var sb = new StringBuilder();
            char? current = null;
            for (var x = minX; x <= maxX; x++)
            {
                var k = grid[y, x];
                if (current != k)
                {
                    sb.Append(k == '.' ? "<#0000>" : $"<{Colors[k]}>");
                    current = k;
                }
                sb.Append(k == '.' ? '.' : '■');
            }
            lines.Add(sb.ToString());
        }

        // 行を上から詰めて、1枚が上限を超えないように分ける
        var start = 0;
        while (start < lines.Count)
        {
            var bytes = baseBytes;
            var count = 0;
            while (start + count < lines.Count)
            {
                var add = Encoding.UTF8.GetByteCount(lines[start + count]) + 1;
                if (count > 0 && bytes + add > ByteLimit) break;
                bytes += add;
                count++;
            }
            var text = header + string.Join("\n", lines.Skip(start).Take(count)) + footer;
            var rowTop = minY + start;
            var cx = minX + width * 0.5f - N * 0.5f;
            var cy = -(rowTop + count * 0.5f - N * 0.5f);
            result.Chunks.Add(new Chunk { Text = text, CenterCells = new Vector2(cx, cy), WidthCells = width });
            if (Encoding.UTF8.GetByteCount(text) > NetworkSafety.NameByteLimit)
                Logger.Warn($"チェーンソーの絵が名前の上限を超えています: {Encoding.UTF8.GetByteCount(text)}バイト", nameof(HyperSaw));
            start += count;
        }
        return result;
    }
}
