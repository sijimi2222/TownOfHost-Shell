using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Neutral;

// 列車運転士(Shellオリジナル): ファントムボタンで列車を発車させる。
// 列車は汽笛のあと、運転士が最後に歩いていた左右の向きへ、壁をすり抜けて水平にまっすぐ走り、触れた人をひく。
// 走り終えると運転士は列車の終点へ移動する(列車に乗っていた扱い)。設定人数をひいたら単独勝利。
public sealed class TrainDriver : RoleBase, IKiller, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(TrainDriver),
            player => new TrainDriver(player),
            CustomRoles.TrainDriver,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            1002100,
            SetupOptionItem,
            "trd",
            "#d4572a",
            (0, -14),
            true,
            countType: CountTypes.Crew,
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public TrainDriver(PlayerControl player) : base(RoleInfo, player, () => HasTask.False)
    {
        usesLeft = OptionUses.GetInt();
        killCount = 0;
        facing = 1f;
    }

    static OptionItem OptionCooldown, OptionSpeed, OptionDistance, OptionUses, OptionWinKills, OptionWarning;
    enum OptionName { TrainDriverCooldown, TrainDriverSpeed, TrainDriverDistance, TrainDriverUses, TrainDriverWinKills, TrainDriverWarning }

    int usesLeft;
    int killCount;
    float facing; // 右: +1 / 左: -1
    Vector2? lastPosition;
    TrainSet train;

    static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.TrainDriverCooldown, new(0f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSpeed = FloatOptionItem.Create(RoleInfo, 11, OptionName.TrainDriverSpeed, new(2f, 15f, 0.5f), 6f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionDistance = FloatOptionItem.Create(RoleInfo, 12, OptionName.TrainDriverDistance, new(5f, 60f, 2.5f), 25f, false);
        OptionUses = IntegerOptionItem.Create(RoleInfo, 13, OptionName.TrainDriverUses, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionWinKills = IntegerOptionItem.Create(RoleInfo, 14, OptionName.TrainDriverWinKills, new(1, 14, 1), 3, false)
            .SetValueFormat(OptionFormat.Players);
        OptionWarning = FloatOptionItem.Create(RoleInfo, 15, OptionName.TrainDriverWarning, new(0f, 5f, 0.5f), 2f, false)
            .SetValueFormat(OptionFormat.Seconds);
        SoloWinOption.Create(RoleInfo, 16, defo: 15);
    }

    int WinKills => OptionWinKills.GetInt();

    public bool CanUseKillButton() => false;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown() => 0f;
    public override bool CanUseAbilityButton() => Player.IsAlive() && usesLeft > 0;

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    }

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || usesLeft <= 0) return;
        if (train is { IsRunning: true }) return; // 1本ずつ
        ResetCooldown = true;
        var start = Player.GetTruePosition();
        if (!Finite(start) || !Standable(start, HermitWarp.FloorAnchors(Player)))
        {
            ResetCooldown = false;
            return;
        }
        usesLeft--;
        rideTimer = 0f;
        train = new TrainSet(start, facing, OptionSpeed.GetFloat(), OptionDistance.GetFloat(), OptionWarning.GetFloat());
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が列車を発車 向き={(facing > 0 ? "右" : "左")} 残り{usesLeft}回", nameof(TrainDriver));
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    public override void OnStartMeeting() => StopTrain();
    public override void OnDestroy() => StopTrain();
    public override void OnDead(PlayerControl player)
    {
        if (Is(player)) StopTrain();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player.PlayerId != Player.PlayerId) return;

        // 運転士が最後に歩いた左右の向きを覚える(上下だけの移動や停止中は前の向きのまま)
        var now = Player.GetTruePosition();
        if (lastPosition is Vector2 last)
        {
            var dx = now.x - last.x;
            if (Mathf.Abs(dx) > 0.01f) facing = Mathf.Sign(dx);
        }
        lastPosition = now;

        if (train == null) return;
        if (!Player.IsAlive() || !GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting || ExileController.Instance != null)
        {
            StopTrain();
            return;
        }
        if (!train.Tick(Time.fixedDeltaTime))
        {
            // 走り切った: 運転士は列車に乗っていたので終点へ
            if (train.Arrived && Player.IsAlive() && !Player.inVent) RideToEnd(train.EndPosition);
            StopTrain();
            return;
        }
        // 汽笛の間から運転室に乗せ、走っている間も一緒に動かす
        if (train.CanRide) RideAlong();
        if (!train.IsMoving) return;
        RunOver();
    }

    // 終点が壁の中や場外なら、終点に一番近い立てる場所へ移す(見つからなければ動かさない)
    void RideToEnd(Vector2 end)
    {
        var offset = Player.GetTruePosition() - (Vector2)Player.transform.position;
        if (!TryFindLanding(end, HermitWarp.FloorAnchors(Player), out var point))
        {
            Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} の終点 {end} の近くに立てる場所が無いため移動しません", nameof(TrainDriver));
            return;
        }
        if (point != end) Logger.Info($"列車の終点 {end} は壁・場外のため {point} へ移動", nameof(TrainDriver));
        if (Finite(offset)) Player.RpcSnapToForced(point - offset, SendOption.Reliable);
    }

    const float LandingStep = 0.3f;
    const float LandingMaxRadius = 6f;

    static bool TryFindLanding(Vector2 end, List<Vector2> anchors, out Vector2 point)
    {
        point = end;
        if (ShipStatus.Instance == null || !Finite(end)) return false;
        if (Standable(end, anchors)) return true;
        // 終点を中心に輪を広げ、最初に見つかった輪の中で一番近い点(同じ輪なら等距離)を選ぶ
        for (var r = LandingStep; r <= LandingMaxRadius + 0.001f; r += LandingStep)
        {
            var steps = Mathf.Max(8, Mathf.CeilToInt(2f * Mathf.PI * r / LandingStep));
            for (var i = 0; i < steps; i++)
            {
                var a = i * 2f * Mathf.PI / steps;
                var p = end + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                if (!Standable(p, anchors)) continue;
                point = p;
                return true;
            }
        }
        // それでも無ければ、床だと分かっている点(スポーン地点・ベントなど)のうち一番近いもの
        foreach (var anchor in anchors.Where(x => Standable(x, anchors)).OrderBy(x => (x - end).sqrMagnitude))
        {
            point = anchor;
            return true;
        }
        return false;
    }

    static bool Finite(Vector2 p) => float.IsFinite(p.x) && float.IsFinite(p.y);

    static bool Standable(Vector2 p, List<Vector2> anchors)
        => ShipStatus.Instance != null && Finite(p) && HermitWarp.IsStandable(p) && HermitWarp.IsReachable(p, anchors);

    // 走っている間、運転士は運転室に乗って一緒に移動する(0.1秒ごと)
    float rideTimer;
    void RideAlong()
    {
        if (!Player.IsAlive() || Player.inVent || Player.onLadder || Player.inMovingPlat) return;
        rideTimer -= Time.fixedDeltaTime;
        if (rideTimer > 0f) return;
        rideTimer = 0.1f;
        var point = train.CabPosition;
        // The visual train may cross walls and leave the map; its real passenger must not.
        if (!Standable(point, HermitWarp.FloorAnchors(Player))) return;
        var offset = Player.GetTruePosition() - (Vector2)Player.transform.position;
        if (!Finite(offset)) return;
        Player.RpcSnapToForced(point - offset, SendOption.Reliable);
    }

    void RunOver()
    {
        foreach (var pc in PlayerCatch.AllAlivePlayerControls.ToArray())
        {
            if (pc == null || pc.PlayerId == Player.PlayerId || pc.inVent) continue;
            if (!train.Hits(pc.GetTruePosition())) continue;
            Logger.Info($"{pc.GetNameWithRole().RemoveHtmlTags()} が列車にひかれた", nameof(TrainDriver));
            CustomRoleManager.OnCheckMurder(Player, pc, pc, pc, true, true, 2, CustomDeathReason.RunOver);
            if (pc.IsAlive()) continue;
            killCount++;
            SendRPC();
            UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
            if (killCount >= WinKills) TryWin();
            if (train == null) return;
        }
    }

    void TryWin()
    {
        if (!Player.IsAlive() || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
        if (!CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.TrainDriver, Player.PlayerId)) return;
        CustomWinnerHolder.NeutralWinnerIds.Add(Player.PlayerId);
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が{killCount}人ひいたので単独勝利", nameof(TrainDriver));
        StopTrain();
    }

    /// <summary>他の陣営の勝利と同時に条件を満たしていたら、勝利優先度で判定する(CheckGameEndPatchから)。</summary>
    public static bool CheckWinOnGameEnd()
    {
        if (CustomWinnerHolder.WinnerTeam is CustomWinner.TrainDriver or CustomWinner.Draw or CustomWinner.None or CustomWinner.Default) return false;
        var won = false;
        foreach (var role in CustomRoleManager.AllActiveRoles.Values.OfType<TrainDriver>()
                     .Where(r => r.Player.IsAlive() && r.killCount >= r.WinKills))
        {
            if (!CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.TrainDriver, role.Player.PlayerId)) continue;
            CustomWinnerHolder.NeutralWinnerIds.Add(role.Player.PlayerId);
            won = true;
        }
        return won;
    }

    void StopTrain()
    {
        if (train == null) return;
        train.Remove();
        train = null;
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RoleInfo.RoleColor, $"({killCount}/{WinKills})")
            + Utils.ColorString(usesLeft > 0 ? Color.white : Color.gray, $" [{usesLeft}]");

    public override string GetAbilityButtonText() => GetString("TrainDriverAbilityButton");

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(usesLeft);
        sender.Writer.Write(killCount);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        usesLeft = reader.ReadInt32();
        killCount = reader.ReadInt32();
    }
}

/// <summary>
/// 1本の列車(機関車1両＋客車2両)。車両ごとに見た目用オブジェクトを1つ使い、
/// 先頭は start から進行方向へ進む。車両は後ろへ連なる。
/// </summary>
public sealed class TrainSet
{
    // 非ホストへは確実に届く送り方(Reliable の SnapTo)で、0.1秒ごとに位置を送る
    const float SendInterval = 0.1f;
    const float Gap = 0.12f;        // 車両の間のすき間(ワールドの長さ)
    const float HitShrink = 0.85f;  // 見た目より少しだけ小さい当たり判定にする

    readonly Vector2 start;
    readonly float facing;
    readonly float speed;
    readonly float distance;
    readonly List<TrainTile> tiles = new();
    float warning;
    float traveled;
    float sendTimer;
    bool horned;

    public bool IsRunning { get; private set; } = true;
    public bool Arrived { get; private set; }
    public bool IsMoving => IsRunning && warning <= 0f && tiles[0].Created;
    public Vector2 EndPosition => start + new Vector2(facing * distance, 0f);
    /// <summary>運転室(機関車の後ろ寄り)の、線路の高さの位置</summary>
    public Vector2 CabPosition => start + new Vector2(facing * traveled, 0f);
    public bool CanRide => IsRunning && tiles[0].Created;
    // 運転室(機関車の後ろ寄り)が運転士の位置に来るよう、鼻先を前に出す量
    float Lead => tiles[0].Size.x * 0.75f;

    public TrainSet(Vector2 start, float facing, float speed, float distance, float warning)
    {
        this.start = start;
        this.facing = facing >= 0f ? 1f : -1f;
        this.speed = speed;
        this.distance = distance;
        this.warning = warning;
        horned = warning > 0f;
        var left = this.facing < 0f;
        tiles.Add(new TrainTile(TrainArt.Engine, left, horned));
        tiles.Add(new TrainTile(TrainArt.Car, left, false));
        tiles.Add(new TrainTile(TrainArt.Car, left, false));
        Layout(send: false);
    }

    /// <summary>1フレーム進める。走り終わった・続けられないなら false。</summary>
    public bool Tick(float deltaTime)
    {
        if (!IsRunning) return false;
        if (tiles.Any(t => t.Failed)) return false;
        if (!tiles[0].Created) return true; // 生成待ち
        if (warning > 0f)
        {
            warning -= deltaTime;
            if (warning <= 0f && horned)
            {
                horned = false;
                tiles[0].SetHorn(false);
            }
        }
        else
        {
            traveled += speed * deltaTime;
            if (traveled >= distance)
            {
                traveled = distance;
                Arrived = true;
                return false;
            }
        }
        sendTimer -= deltaTime;
        // 汽笛の間は止まっているので送らない(各車両は生成時に一度だけ位置を送る)
        var send = warning <= 0f && sendTimer <= 0f;
        if (send) sendTimer = SendInterval;
        Layout(send);
        return true;
    }

    // 運転室が start + 進行方向 * traveled に来るように(鼻先はその Lead 先)、各車両の中心を決める
    void Layout(bool send)
    {
        var back = 0f;
        foreach (var tile in tiles)
        {
            var w = tile.Size.x;
            var centerAlong = traveled + Lead - back - w / 2f;
            tile.Place(start + new Vector2(facing * centerAlong, 0f), send);
            back += w + Gap;
        }
    }

    public bool Hits(Vector2 point)
    {
        foreach (var tile in tiles)
        {
            if (!tile.Created) continue;
            var d = point - tile.Center;
            if (Mathf.Abs(d.x) <= tile.Size.x * 0.5f * HitShrink && Mathf.Abs(d.y) <= tile.Size.y * 0.5f * HitShrink) return true;
        }
        return false;
    }

    public void Remove()
    {
        IsRunning = false;
        foreach (var tile in tiles) tile.Despawn();
    }
}

/// <summary>列車の車両1両分の見た目(名前欄に色付きの■を並べたドット絵)。</summary>
public sealed class TrainTile : CustomNetObject
{
    // 測れなかった時の目安: 1マスのワールドの長さ
    const float FallbackCell = 0.19f;

    readonly string[] art;
    readonly bool left;
    bool horn;
    Vector2 offset;            // ダミーの位置から見た、絵の中心のずれ
    Vector2 pendingCenter;

    public bool Created { get; private set; }
    public bool Failed { get; private set; }
    public Vector2 Size { get; private set; }
    public Vector2 Center { get; private set; }

    public TrainTile(string[] art, bool left, bool horn)
    {
        this.art = art;
        this.left = left;
        this.horn = horn;
        var cols = art.Max(r => r.Length);
        Size = new Vector2(cols * FallbackCell, art.Length * FallbackCell);
        offset = new Vector2(0f, Size.y * 0.5f + 0.35f);
        CreateNetObject(new Vector2(50f, 50f));
    }

    protected override void OnCreated()
    {
        // SetAppearance は呼ばない(ダミーにホストの服を着せると、非ホストに体が見えてしまう)。
        try { PlayerControl.cosmetics.currentBodySprite.BodySprite.color = Color.clear; } catch { }
        try { PlayerControl.cosmetics.colorBlindText.color = Color.clear; } catch { }
        SendArt(TrainArt.Render(art, left, null));
        Measure();
        Created = true;
        if (horn) SendArt(TrainArt.Render(art, left, TrainArt.Horn));
        SnapToPosition(pendingCenter - offset);
    }

    protected override void OnCreateFailed()
    {
        Failed = true;
    }

    protected override bool ClientDrawn => true;

    // ホストモードで実際に測った大きさ (機関車・客車)。当たる範囲を同じにする
    protected override void OnDrawn()
    {
        Size = IsEngine ? new Vector2(1.89f, 1.07f) : new Vector2(1.55f, 0.97f);
        Created = true;
    }

    bool IsEngine => art == TrainArt.Engine;
    bool placed;

    void DrawTrain()
    {
        if (!placed) return;
        // 文字の絵と同じく、線路の高さに絵の中心が来る
        DrawAt(new(IsEngine ? ClientArt.Engine : ClientArt.Car, Size.x, Number: left ? -1 : 1, Flag: horn), pendingCenter);
    }

    public void SetHorn(bool value)
    {
        if (horn == value || !Created) return;

        horn = value;

        if (Drawn) { DrawTrain(); return; }
        SendArt(TrainArt.Render(art, left, horn ? TrainArt.Horn : null));
    }

    // MODなしの人に体を見せないため、文字だけを体から遠く離して送る(NameArtLift)
    int shownLines = 1;
    void SendArt(string rendered)
    {
        shownLines = NameArtLift.ArtLines(rendered);
        SetName(NameArtLift.Wrap(rendered));
    }

    public void Place(Vector2 center, bool send)
    {
        pendingCenter = center;
        Center = center;

        if (!Created) return;

        if (Drawn)
        {
            if (send || !placed) { placed = true; DrawTrain(); }
            return;
        }
        Position = center - offset;
        if (send) SnapToPosition(Position);
    }

    // 名前の文字は体の上に出るので、実際に描かれた範囲と中心のずれをホストの画面で測る
    void Measure()
    {
        try
        {
            if (!NameArtLift.TryMeasureOffset(PlayerControl, shownLines, out var o, out var size)) return;
            if (size.x < 0.2f || size.y < 0.2f) return;
            Size = size;
            offset = o;
            Logger.Info($"列車の車両: 大きさ={size} ずれ={offset}", nameof(TrainDriver));
        }
        catch (System.Exception e)
        {
            Logger.Warn($"列車の大きさを測れませんでした: {e.GetType().Name}", nameof(TrainDriver));
        }
    }
}

/// <summary>列車のドット絵。右向き(先頭が右)で描き、左向きは左右反転する。</summary>
public static class TrainArt
{
    public const string Horn = "<size=60%><#fd5>ポォーッ！ 列車が来るぞ！</color></size>";

    // . 透明 / r 赤 / R 濃い赤 / k 黒 / y 金 / l ライト / s,S 煙 / g 緑 / G 濃い緑 / w 窓 / b 鉄
    static readonly Dictionary<char, string> Colors = new()
    {
        ['r'] = "#c33", ['R'] = "#822", ['k'] = "#222", ['y'] = "#ec4", ['l'] = "#ffb",
        ['s'] = "#bbb", ['S'] = "#eee", ['g'] = "#485", ['G'] = "#263", ['w'] = "#fe9", ['b'] = "#678",
    };

    public static readonly string[] Engine =
    {
        "...........SS...",
        "..........s..S..",
        "kkkkkk....kkk...",
        "kwwwwk.....k..y.",
        "rrrrrrRRRRRRRRRl",
        "rrrrrrRRRRRRRRRR",
        "yyyyyyyyyyyyyyyb",
        "bkkkbbbkkkbbkkk.",
        ".kkk...kkk..kkk.",
    };

    public static readonly string[] Car =
    {
        ".............",
        ".............",
        ".GGGGGGGGGGG.",
        "GGGGGGGGGGGGG",
        "gwwgwwgwwgwwg",
        "gwwgwwgwwgwwg",
        "yyyyyyyyyyyyy",
        "bbbbbbbbbbbbb",
        ".kkk.....kkk.",
    };

    // voffset で絵を下げると、測った範囲に反映されず列車が下にずれるため使わない(体は透明にしている)
    const string Header = "<size=90%><line-height=0.8em><mspace=0.8em>";
    const string Footer = "</mspace></line-height></size>";

    public static string Render(string[] art, bool left, string top)
    {
        var sb = new StringBuilder();
        if (top != null) sb.Append(top).Append('\n');
        sb.Append(Header);
        for (var i = 0; i < art.Length; i++)
        {
            var row = left ? new string(art[i].Reverse().ToArray()) : art[i];
            char? current = null;
            foreach (var c in row)
            {
                if (current != c)
                {
                    sb.Append(c == '.' ? "<#0000>" : $"<{Colors[c]}>");
                    current = c;
                }
                sb.Append(c == '.' ? '.' : '■');
            }
            if (i < art.Length - 1) sb.Append('\n');
        }
        var name = sb.Append(Footer).ToString();
        var bytes = Encoding.UTF8.GetByteCount(name);
        if (bytes > NetworkSafety.NameByteLimit)
            Logger.Warn($"列車の絵が名前の上限を超えています: {bytes}バイト", nameof(TrainDriver));
        return name;
    }
}
