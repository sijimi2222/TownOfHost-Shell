using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// 火薬師(Shellオリジナル): ファントムボタンで打ち上げ花火を上げる。
// 玉が上がり切ると、火花の落ちる場所に印が出て、少しして模様の形に火花が降る。
// 火花の落ちた点の近くにいた人が倒れる(すき間にいれば助かる)。模様は 菊・牡丹・星・しだれ柳。
// 見た目は列車運転士と同じく、名前欄の文字を見た目用オブジェクトに出して動かす。
// ホスト側の服・名前・ペットの値は書き換えない(書き換えと戻しはゲームごと落ちる原因になったため、SetName と SnapTo だけを使う)。
public sealed class Kayakushi : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Kayakushi),
            player => new Kayakushi(player),
            CustomRoles.Kayakushi,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1002400,
            SetupOptionItem,
            "kyk",
            "#ff8a3d",
            OptionSort: (0, -17),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public Kayakushi(PlayerControl player) : base(RoleInfo, player)
    {
        context = new RoleAbilityContext(this);
        usesLeft = OptionUses.GetInt();
    }

    static OptionItem OptionKillCooldown, OptionCooldown, OptionRadius, OptionHitRadius, OptionWarning, OptionPattern, OptionUses, OptionFriendlyFire, OptionCanKill;
    enum OptionName { KayakushiCooldown, KayakushiRadius, KayakushiHitRadius, KayakushiWarning, KayakushiPattern, KayakushiUses, KayakushiFriendlyFire, KayakushiCanKill }
    static readonly string[] PatternNames = { "KayakushiPatternRandom", "KayakushiPatternKiku", "KayakushiPatternBotan", "KayakushiPatternStar", "KayakushiPatternWillow" };

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.KayakushiCooldown, new(2.5f, 180f, 2.5f), 35f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRadius = FloatOptionItem.Create(RoleInfo, 12, OptionName.KayakushiRadius, new(1f, 5f, 0.25f), 2.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionHitRadius = FloatOptionItem.Create(RoleInfo, 13, OptionName.KayakushiHitRadius, new(0.25f, 1.5f, 0.05f), 0.6f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionWarning = FloatOptionItem.Create(RoleInfo, 14, OptionName.KayakushiWarning, new(0.5f, 5f, 0.25f), 1.5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionPattern = StringOptionItem.Create(RoleInfo, 15, OptionName.KayakushiPattern, PatternNames, 0, false);
        // 0 で無制限
        OptionUses = IntegerOptionItem.Create(RoleInfo, 16, OptionName.KayakushiUses, new(0, 15, 1), 0, false)
            .SetValueFormat(OptionFormat.Times);
        OptionFriendlyFire = BooleanOptionItem.Create(RoleInfo, 17, OptionName.KayakushiFriendlyFire, false, false);
        OptionCanKill = BooleanOptionItem.Create(RoleInfo, 18, OptionName.KayakushiCanKill, true, false);
    }

    readonly RoleAbilityContext context;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;
    int usesLeft;
    bool Unlimited => OptionUses.GetInt() <= 0;

    // 見た目用オブジェクト(玉1つ＋火花 MaxSparks 個)。会議で消えるので、試合に戻るたびに少し待って作り直す
    const int MaxSparks = 8;
    const float PoolSpawnDelay = 3f;
    // 1個作るたびに参加者の人数分の通信が出る。試合開始直後に9個を続けて作った時に、ホストがサーバーに
    // 「Hacking」で切断された(2026-12-30)ので、1個ずつ間を空ける。火薬師が何人いても、合わせてこの間隔にする
    const float TileInterval = 1f;
    static float nextTileAt;
    FireworkTile rocket;
    readonly List<FireworkTile> sparks = new();
    float poolSpawnAt = -1f;
    bool readyShown; // 「準備中…」の文字を消したか
    Firework show;

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseKillButton() => OptionCanKill.GetBool();
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    public override bool CanUseAbilityButton() => Player.IsAlive() && (Unlimited || usesLeft > 0);
    bool IUsePhantomButton.IsPhantomRole => true;
    public override string GetAbilityButtonText() => GetString("KayakushiAbilityButton");

    bool PoolReady => rocket is { Created: true } && sparks.Count == MaxSparks && sparks.All(s => s.Created);

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!CanAct || show != null || (!Unlimited && usesLeft <= 0)) return;
        if (!PoolReady)
        {
            Logger.Info("花火の準備がまだできていないため打ち上げません", nameof(Kayakushi));
            return;
        }
        ResetCooldown = true;
        if (!Unlimited) usesLeft--;
        var pattern = OptionPattern.GetValue() == 0 ? IRandom.Instance.Next(1, PatternNames.Length) : OptionPattern.GetValue();
        show = new Firework(this, Player.GetTruePosition(), pattern);
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が花火を打ち上げ 模様={PatternNames[pattern]} 残り{(Unlimited ? "無制限" : usesLeft.ToString())}", nameof(Kayakushi));
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        if (!CanAct)
        {
            StopShow();
            if (!Player.IsAlive()) RemovePool();
            return;
        }
        EnsurePool();
        if (!readyShown && PoolReady)
        {
            readyShown = true;
            UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        }
        if (show != null && !show.Tick(Time.fixedDeltaTime)) StopShow();
    }

    void EnsurePool()
    {
        if (rocket is { Failed: true } || sparks.Any(s => s.Failed)) RemovePool();
        if (rocket != null && sparks.Count == MaxSparks) return;
        if (poolSpawnAt < 0f) { poolSpawnAt = Time.time + PoolSpawnDelay; return; }
        if (Time.time < poolSpawnAt || (Time.time < nextTileAt && !ClientMode.Active)) return;
        nextTileAt = Time.time + TileInterval;
        if (rocket == null) rocket = new FireworkTile();
        else sparks.Add(new FireworkTile());
    }

    void StopShow()
    {
        if (show == null) return;
        show = null;
        rocket?.Hide();
        foreach (var s in sparks) s.Hide();
    }

    void RemovePool()
    {
        show = null;
        readyShown = false;
        rocket?.Despawn();
        rocket = null;
        foreach (var s in sparks) s.Despawn();
        sparks.Clear();
        poolSpawnAt = -1f;
    }

    public override void OnStartMeeting() => RemovePool();
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => RemovePool();
    public override void OnDestroy() { RemovePool(); disposed = true; }

    // 火花の落ちた点の近くの人を倒す
    void Burst(Vector2 point, HashSet<byte> hit)
    {
        var radius = OptionHitRadius.GetFloat();
        foreach (var target in PlayerCatch.AllAlivePlayerControls.ToArray())
        {
            if (!CanAct) return;
            if (target == null || Is(target) || !target.IsAlive() || target.inVent) continue;
            if (!OptionFriendlyFire.GetBool() && Player.IsTeammate(target) && !SuddenDeathMode.NowSuddenDeathMode) continue;
            if (Vector2.Distance(target.GetTruePosition(), point) > radius || !hit.Add(target.PlayerId)) continue;
            Logger.Info($"{target.GetNameWithRole().RemoveHtmlTags()} に花火の火花が当たった", nameof(Kayakushi));
            CustomRoleManager.OnCheckMurder(Player, target, target, target, true, deathReason: CustomDeathReason.Bombed);
        }
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Unlimited ? "" : Utils.ColorString(usesLeft > 0 ? RoleInfo.RoleColor : Color.gray, $"[{usesLeft}]");

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || seer.PlayerId != Player.PlayerId || seen.PlayerId != Player.PlayerId || !Player.IsAlive()) return "";
        if (rocket == null || !PoolReady) return Utils.ColorString(Color.gray, GetString("KayakushiPreparing"));
        return "";
    }

    void SendRPC()
    {
        if (!context.IsCurrent) return;
        using var sender = CreateSender();
        sender.Writer.Write(usesLeft);
    }
    public override void ReceiveRPC(MessageReader reader) => usesLeft = reader.ReadInt32();

    /// <summary>1発の花火。上がる → 印 → 開く(しだれ柳は時間差で落ちる) → 少し残して消す</summary>
    sealed class Firework
    {
        const float RiseTime = 1.5f;
        const float RiseHeight = 3f;
        const float SendInterval = 0.1f;
        const float FadeTime = 0.8f;
        const float WillowStep = 0.15f;

        readonly Kayakushi owner;
        readonly Vector2 origin;
        readonly int pattern;
        readonly List<Vector2> points;
        readonly float[] delays;
        readonly bool[] burst;
        readonly HashSet<byte> hit = new();
        readonly string sparkColor;
        float time;
        float sendTimer;
        int stage; // 0 上がる / 1 印 / 2 開く / 3 消える

        public Firework(Kayakushi owner, Vector2 origin, int pattern)
        {
            this.owner = owner;
            this.origin = origin;
            this.pattern = pattern;
            points = Pattern(pattern, origin, OptionRadius.GetFloat());
            delays = new float[points.Count];
            if (pattern == 4) for (var i = 0; i < delays.Length; i++) delays[i] = i * WillowStep;
            burst = new bool[points.Count];
            sparkColor = pattern switch { 1 => "#ff5c8a", 2 => "#ffd84d", 3 => "#7fd4ff", _ => "#ffb347" };
            ShowRocket(origin);
        }

        void ShowRocket(Vector2 point)
        {
            if (!owner.rocket.DrawAt(FireworkArt.RocketLook, point)) owner.rocket.Show(FireworkArt.Rocket, point);
        }

        public bool Tick(float dt)
        {
            if (!owner.PoolReady) return false;
            time += dt;
            sendTimer -= dt;
            var warning = OptionWarning.GetFloat();
            switch (stage)
            {
                case 0:
                    if (sendTimer <= 0f)
                    {
                        sendTimer = SendInterval;
                        var up = origin + new Vector2(0f, RiseHeight * Mathf.Clamp01(time / RiseTime));
                        if (!owner.rocket.DrawAt(FireworkArt.RocketLook, up)) owner.rocket.MoveTo(up);
                    }
                    if (time < RiseTime) return true;
                    stage = 1;
                    time = 0f;
                    for (var i = 0; i < points.Count; i++)
                        if (!owner.sparks[i].DrawAt(FireworkArt.MarkLook, points[i])) owner.sparks[i].Show(FireworkArt.Mark, points[i]);
                    return true;
                case 1:
                    if (time < warning) return true;
                    stage = 2;
                    time = 0f;
                    var sky = origin + new Vector2(0f, RiseHeight);
                    if (!owner.rocket.DrawAt(new(ClientArt.Bloom, 2.6f, Color: ClientLook.Hex(sparkColor)), sky))
                        owner.rocket.Show(FireworkArt.Bloom(sparkColor), sky);
                    return true;
                case 2:
                    var done = true;
                    for (var i = 0; i < points.Count; i++)
                    {
                        if (burst[i]) continue;
                        if (time < delays[i]) { done = false; continue; }
                        burst[i] = true;
                        if (!owner.sparks[i].DrawAt(new(ClientArt.Spark, 1.6f, Color: ClientLook.Hex(sparkColor)), points[i]))
                            owner.sparks[i].Show(FireworkArt.Spark(sparkColor), points[i]);
                        owner.Burst(points[i], hit);
                        if (!owner.CanAct) return false;
                    }
                    if (!done) return true;
                    stage = 3;
                    time = 0f;
                    return true;
                default:
                    return time < FadeTime;
            }
        }

        // 中心 c・半径 r の模様の火花の点(MaxSparks 個まで)
        static List<Vector2> Pattern(int pattern, Vector2 c, float r)
        {
            var list = new List<Vector2>();
            switch (pattern)
            {
                case 1: // 菊: 円の上に 8 点(中心は安全)
                    for (var i = 0; i < 8; i++) list.Add(c + Polar(r, i * 45f));
                    break;
                case 2: // 牡丹: 中心 1 点と、内側の円に 6 点
                    list.Add(c);
                    for (var i = 0; i < 6; i++) list.Add(c + Polar(r * 0.6f, 30f + i * 60f));
                    break;
                case 3: // 星: 星形の 5 つの角と中心
                    for (var i = 0; i < 5; i++) list.Add(c + Polar(r, 90f + i * 72f));
                    list.Add(c);
                    break;
                default: // しだれ柳: 垂れ下がる弧に 7 点。左右の端から順に時間差で落ちる
                    for (var i = 0; i < 7; i++)
                    {
                        var x = (i - 3) / 3f;
                        list.Add(c + new Vector2(x * r, -0.6f * r * (1f - x * x) + 0.3f * r));
                    }
                    list = list.Select((p, i) => (p, k: Mathf.Abs(i - 3))).OrderByDescending(t => t.k).Select(t => t.p).ToList();
                    break;
            }
            return list.Take(MaxSparks).ToList();
        }

        static Vector2 Polar(float r, float deg)
        {
            var a = deg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
    }
}

/// <summary>花火の見た目 1 つ分(名前欄の文字)。体は透明にし、文字の中心が指定の点に来るように置く。</summary>
public sealed class FireworkTile : CustomNetObject
{
    static readonly Vector2 ParkPosition = new(50f, 50f);
    Vector2 offset = new(0f, 0.5f);
    string art = "";

    public bool Created { get; private set; }
    public bool Failed { get; private set; }

    public FireworkTile() => CreateNetObject(ParkPosition);

    protected override bool ClientDrawn => true;
    protected override void OnDrawn() => Created = true;

    protected override void OnCreated()
    {
        // SetAppearance は呼ばない(ホストの服を書き換えて戻す処理を避ける)
        try { PlayerControl.cosmetics.currentBodySprite.BodySprite.color = Color.clear; } catch { }
        try { PlayerControl.cosmetics.colorBlindText.color = Color.clear; } catch { }
        SetName("");
        Created = true;
        SnapToPosition(ParkPosition);
    }

    protected override void OnCreateFailed() => Failed = true;

    /// <summary>絵を変えて point に置く</summary>
    public void Show(string text, Vector2 point)
    {
        if (!Created) return;
        if (text != art)
        {
            art = text;
            SetName(NameArtLift.Wrap(text));
            Measure(NameArtLift.ArtLines(text));
        }
        MoveTo(point);
    }

    public void MoveTo(Vector2 point)
    {
        if (!Created || Drawn) return;
        SnapToPosition(point - offset);
    }

    /// <summary>見えない所へ片付ける(作り直さずに次の花火で使う)</summary>
    public void Hide()
    {
        if (!Created) return;
        if (Drawn) { EndDraw(); return; }
        if (art != "") { art = ""; SetName(""); }
        SnapToPosition(ParkPosition);
    }

    // 名前の文字は体から離れた所に出る(MODなしの人に体を見せないため。NameArtLift)ので、絵の行だけの範囲の中心と体の位置のずれをホストの画面で測る
    void Measure(int artLines)
    {
        try
        {
            if (NameArtLift.TryMeasureOffset(PlayerControl, artLines, out var o, out _)) offset = o;
        }
        catch { }
    }
}

/// <summary>花火の絵(名前欄に出す文字)</summary>
public static class FireworkArt
{
    public const string Rocket = "<size=160%><#ffe08a>●</color></size>\n<size=90%><#ff9a3d>|</color></size>";
    public const string Mark = "<size=130%><#fff3a0>◎</color></size>";
    // クライアントモードの絵
    public static readonly ClientLook RocketLook = new(ClientArt.Rocket, 0.75f), MarkLook = new(ClientArt.Mark, 0.8f, Color: 0xfff3a0);
    public static string Spark(string color) => $"<size=260%><{color}>✸</color></size>";
    public static string Bloom(string color)
        => $"<size=70%><#ffd84d>たーまやー！</color></size>\n<size=320%><{color}>✺</color></size>";

    static FireworkArt()
    {
        foreach (var t in new[] { Rocket, Mark, Spark("#ffb347"), Bloom("#ffb347") })
        {
            var bytes = Encoding.UTF8.GetByteCount(t);
            if (bytes > NetworkSafety.NameByteLimit)
                Logger.Warn($"花火の絵が名前の上限を超えています: {bytes}バイト", nameof(Kayakushi));
        }
    }
}
