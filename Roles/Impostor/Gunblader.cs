using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// ガンブレイダー(Shellオリジナル):
// ・ペットボタンで「しまう → 剣 → 銃 → しまう」と持ち替える。持ち替えた直後の1秒は攻撃できない
// ・剣: ファントムボタンで向いている方を扇形に斬る。当たった人は全員キル。倒した人数だけ弾が増える
// ・銃: ファントムボタンで弾を1発撃つ。最初に当たった1人だけキルし、壁で止まる
// ・剣でも銃でも1キルで1ポイント。決めた数がたまると、次の攻撃が1回だけ強くなる(剣=大剣、銃=スーパーショット)
//   強化攻撃は空振りでもポイントを使い切り、強化攻撃のキルではポイントは増えない
// ・弾とポイントは会議をまたいで残る。武器は会議で自動でしまう
// ダミーは武器に1個、弾に1個の、1人あたり2個だけ使う。
// キルは「倒れた人が自分で倒れた」見え方で行う(Nova・ギムレットと同じ)。撃った人が相手の所へ瞬間移動せず、
// 通常キルの設定が OFF でも取り消されない(CheckForInvalidMurdering はキルボタンを使えない人の普通のキルを取り消すため)。
public sealed class Gunblader : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Gunblader),
            player => new Gunblader(player),
            CustomRoles.Gunblader,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1003500,
            SetupOptionItem,
            "gbd",
            "#8fb3c9",
            OptionSort: (0, -25),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public Gunblader(PlayerControl player) : base(RoleInfo, player)
    {
        context = new RoleAbilityContext(this);
        gauge = new GunbladeGauge(OptionStartAmmo.GetInt(), OptionMaxAmmo.GetInt(), OptionPower.GetBool(),
            OptionPowerPoints.GetInt(), (GunbladePowerKind)OptionPowerKind.GetValue());
        phantomCooldown = OptionSlashCooldown.GetFloat();
    }

    static OptionItem OptionSlashCooldown, OptionShotCooldown, OptionSlashSize, OptionStartAmmo, OptionMaxAmmo,
        OptionRange, OptionPierceWall, OptionSpeed, OptionPower, OptionPowerPoints, OptionPowerKind, OptionBigSwordSize,
        OptionSuperWidth, OptionSuperPierceWall, OptionCanKill, OptionKillCooldown, OptionCanVent, OptionHitTeam;
    enum OptionName
    {
        GunbladerSlashCooldown, GunbladerShotCooldown, GunbladerSlashSize, GunbladerStartAmmo, GunbladerMaxAmmo,
        GunbladerRange, GunbladerPierceWall, GunbladerSpeed, GunbladerPower, GunbladerPowerPoints, GunbladerPowerKind,
        GunbladerBigSwordSize, GunbladerSuperWidth, GunbladerSuperPierceWall, GunbladerCanKill, GunbladerHitTeam
    }

    static void SetupOptionItem()
    {
        OptionSlashCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.GunbladerSlashCooldown, new(2.5f, 180f, 2.5f), 25f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionShotCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.GunbladerShotCooldown, new(2.5f, 180f, 2.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSlashSize = FloatOptionItem.Create(RoleInfo, 12, OptionName.GunbladerSlashSize, new(0.5f, 2f, 0.05f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionStartAmmo = IntegerOptionItem.Create(RoleInfo, 13, OptionName.GunbladerStartAmmo, new(0, 5, 1), 0, false);
        OptionMaxAmmo = IntegerOptionItem.Create(RoleInfo, 14, OptionName.GunbladerMaxAmmo, new(1, 10, 1), 3, false);
        OptionRange = FloatOptionItem.Create(RoleInfo, 15, OptionName.GunbladerRange, new(3f, 30f, 1f), 10f, false);
        OptionPierceWall = BooleanOptionItem.Create(RoleInfo, 16, OptionName.GunbladerPierceWall, false, false);
        OptionSpeed = FloatOptionItem.Create(RoleInfo, 17, OptionName.GunbladerSpeed, new(0.5f, 1.5f, 0.05f), 0.9f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionPower = BooleanOptionItem.Create(RoleInfo, 18, OptionName.GunbladerPower, true, false);
        OptionPowerPoints = IntegerOptionItem.Create(RoleInfo, 19, OptionName.GunbladerPowerPoints, new(1, 10, 1), 3, false, OptionPower);
        OptionPowerKind = StringOptionItem.Create(RoleInfo, 20, OptionName.GunbladerPowerKind, EnumHelper.GetAllNames<GunbladePowerKind>(), 0, false, OptionPower);
        OptionBigSwordSize = FloatOptionItem.Create(RoleInfo, 21, OptionName.GunbladerBigSwordSize, new(1.1f, 3f, 0.1f), 1.5f, false, OptionPower)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionSuperWidth = FloatOptionItem.Create(RoleInfo, 22, OptionName.GunbladerSuperWidth, new(1f, 4f, 0.25f), 2f, false, OptionPower)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionSuperPierceWall = BooleanOptionItem.Create(RoleInfo, 23, OptionName.GunbladerSuperPierceWall, true, false, OptionPower);
        OptionCanKill = BooleanOptionItem.Create(RoleInfo, 24, OptionName.GunbladerCanKill, false, false);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 25, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false, OptionCanKill)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 26, GeneralOption.CanVent, true, false);
        OptionHitTeam = BooleanOptionItem.Create(RoleInfo, 27, OptionName.GunbladerHitTeam, false, false);
    }

    readonly RoleAbilityContext context;
    readonly GunbladeGauge gauge;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;

    GunbladeWeapon weapon;
    float readyAt;            // これより前は攻撃できない(持ち替えの隙)
    float attackAt;           // これより前は攻撃できない(クールダウン。ボタンの表示が遅れても二重に出さない)
    float phantomCooldown;    // ボタンに出すクールダウン(斬った後と撃った後で違う)
    const float SwitchDelay = 1f;
    const float BodyRadius = 0.3f;

    // 向き(最後に歩いた向き)
    Vector2 facing = Vector2.right;
    Vector2? lastPos;

    // 斬撃
    bool swinging, swingPowered;
    float swingStart, swingFrom, swingSign;
    int swingFrame;
    readonly HashSet<byte> swingTried = new();
    const int SwingFrames = 6;
    const float SwingFrameTime = 0.05f, SwingArc = 140f, SwingHold = 0.15f;

    // 弾
    bool shotFlying, shotPowered;
    Vector2 shotPos, shotDir;
    float shotTraveled, shotSendAt;
    readonly HashSet<byte> shotTried = new();
    const float ShotSpeed = 16f, ShotSendInterval = 0.1f, BulletRadius = 0.15f;

    float savedSpeed = -1f, forcedSpeed = -1f;

    // 見た目(全員に見える)。会議で消えるので、試合に戻るたびに作り直す
    SantaTile weaponTile, bulletTile;
    float poolSpawnAt = -1f;
    const float PoolSpawnDelay = 3f, SendInterval = 0.15f;
    bool poolReady;           // MOD を入れた本人にも送って、表示に使う
    string shownKey = "";
    Vector2 shownAt;
    float nextSendAt;

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseKillButton() => Player.IsAlive() && OptionCanKill.GetBool();
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public override bool OnEnterVent(PlayerPhysics physics, int ventId) => OptionCanVent.GetBool() && !swinging;
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = phantomCooldown;
    public override bool CanUseAbilityButton() => Player.IsAlive();
    bool IUsePhantomButton.IsPhantomRole => true;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override string GetAbilityButtonText() => GetString(weapon switch
    {
        GunbladeWeapon.Sword => gauge.Powered(weapon) ? "GunbladerBigSwordButton" : "GunbladerSlashButton",
        GunbladeWeapon.Gun => gauge.Powered(weapon) ? "GunbladerSuperButton" : "GunbladerShotButton",
        _ => "GunbladerStowedButton",
    });

    public override void Add() => PetActionManager.Register(Player.PlayerId, OnPetUsed);

    public override void OnDestroy()
    {
        if (PetActionManager.Handlers.TryGetValue(Player.PlayerId, out var handler) && handler == (Action)OnPetUsed)
            PetActionManager.Unregister(Player.PlayerId);
        PutAway();
        RemovePool();
        disposed = true;
    }

    // ===== ペットボタン: しまう → 剣 → 銃 → しまう =====

    void OnPetUsed()
    {
        if (AmongUsClient.Instance?.AmHost != true || !CanAct) return;
        if (swinging || Player.inVent || OnLadder() || !PoolCreated) return;
        weapon = weapon switch
        {
            GunbladeWeapon.Stowed => GunbladeWeapon.Sword,
            GunbladeWeapon.Sword => GunbladeWeapon.Gun,
            _ => GunbladeWeapon.Stowed,
        };
        readyAt = Time.time + SwitchDelay;
        nextSendAt = 0f;
        if (weapon == GunbladeWeapon.Stowed) PutAway();
        else SetSpeed();
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} の武器: {weapon}", nameof(Gunblader));
        NotifyState();
    }

    bool OnLadder() => Player.onLadder || Player.inMovingPlat
        || Player.MyPhysics == null || Player.MyPhysics.Animations.IsPlayingAnyLadderAnimation();

    void PutAway()
    {
        weapon = GunbladeWeapon.Stowed;
        swinging = false;
        RestoreSpeed();
        HideWeapon();
    }

    // ===== ファントムボタン: 斬る・撃つ =====

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = false;
        ResetCooldown = false;
        if (AmongUsClient.Instance?.AmHost != true || !CanAct) return;
        if (weapon == GunbladeWeapon.Stowed || swinging || shotFlying || !PoolCreated) return;
        if (Time.time < readyAt || Time.time < attackAt || Player.inVent || OnLadder()) return;
        if (ClientAim.TryGet(Player, out var aim)) facing = aim;
        if (weapon == GunbladeWeapon.Sword) StartSwing();
        else if (!Shoot()) return;

        phantomCooldown = (weapon == GunbladeWeapon.Sword ? OptionSlashCooldown : OptionShotCooldown).GetFloat();
        // 通信の遅れでボタンの方が先に明けても押せるよう、少しだけ短く見る
        attackAt = Time.time + Mathf.Max(0f, phantomCooldown - 0.5f);
        // クールダウンの長さが武器で変わるので、設定を送ってからボタンを戻す
        _ = new LateTask(() =>
        {
            if (CanAct) Player.RpcResetAbilityCooldown(Sync: true);
        }, 0.1f, "Gunblader.ResetCooldown", true);
        NotifyState();
    }

    void StartSwing()
    {
        gauge.BeginSlash(out swingPowered);
        swinging = true;
        swingStart = Time.time;
        swingFrame = -1;
        swingTried.Clear();
        var center = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
        // 左右どちらを向いていても、上から下へ振り下ろす向きにする(ハイパーソーと同じ)
        swingSign = Mathf.Cos(center * Mathf.Deg2Rad) >= 0f ? -1f : 1f;
        swingFrom = center - swingSign * SwingArc * 0.5f;
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が斬った 強化={swingPowered}", nameof(Gunblader));
    }

    bool Shoot()
    {
        if (!gauge.TryShoot(out shotPowered)) return false;
        shotFlying = true;
        shotTried.Clear();
        shotPos = Player.GetTruePosition();
        shotDir = facing.normalized;
        shotTraveled = 0f;
        shotSendAt = 0f;
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が撃った 強化={shotPowered} 残り{gauge.Ammo}発", nameof(Gunblader));
        return true;
    }

    // ===== 毎フレーム =====

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        if (!CanAct)
        {
            EndShot();
            if (weapon != GunbladeWeapon.Stowed) PutAway();
            if (!Player.IsAlive()) RemovePool();
            return;
        }
        EnsurePool();
        if (poolReady != PoolCreated)
        {
            poolReady = PoolCreated;
            NotifyState();
        }
        TrackFacing();
        if (shotFlying) TickShot();
        if (weapon == GunbladeWeapon.Stowed) return;
        if (swinging) TickSwing();
        else if (Player.inVent) HideWeapon();
        else ShowWeapon(GunbladeMath.Quantize(Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg), gauge.Powered(weapon));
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
        else if (Player.cosmetics.FlipX) facing = Vector2.left;
        lastPos = pos;
        if (weapon != GunbladeWeapon.Stowed) ClientAim.Want(Player, AimStyle.Weapon);
        if (ClientAim.TryGet(Player, out var aim)) facing = aim;
    }

    void TickSwing()
    {
        var t = Time.time - swingStart;
        if (t >= SwingFrames * SwingFrameTime + SwingHold)
        {
            swinging = false;
            nextSendAt = 0f;
            return;
        }
        var frame = Mathf.Min(SwingFrames, Mathf.FloorToInt(t / SwingFrameTime));
        var swept = swingSign * SwingArc * (frame / (float)SwingFrames);
        if (frame != swingFrame)
        {
            swingFrame = frame;
            ShowWeapon(GunbladeMath.Quantize(swingFrom + swept), swingPowered, force: true);
        }

        var origin = Player.GetTruePosition();
        var length = BladeLength(swingPowered);
        var killed = false;
        foreach (var target in Targets(swingTried))
        {
            var pos = target.GetTruePosition();
            if (!GunbladeMath.InSweep(origin, pos, swingFrom, swept, length, BodyRadius) || WallBetween(origin, pos)) continue;
            swingTried.Add(target.PlayerId);
            if (!Kill(target)) continue;
            gauge.OnSlashKill(swingPowered);
            killed = true;
        }
        if (killed) NotifyState();
    }

    void TickShot()
    {
        var pierceWall = (shotPowered ? OptionSuperPierceWall : OptionPierceWall).GetBool();
        var range = OptionRange.GetFloat();
        var step = Mathf.Min(ShotSpeed * Time.fixedDeltaTime, range - shotTraveled);
        var next = shotPos + shotDir * step;
        var hitWall = !pierceWall && WallBetween(shotPos, next);
        var radius = BodyRadius + BulletRadius * ShotWidth;

        var hits = new List<(PlayerControl target, float along)>();
        foreach (var target in Targets(shotTried))
        {
            var pos = target.GetTruePosition();
            if (!GunbladeMath.HitsPath(shotPos, next, pos, radius, out var along)) continue;
            // 壁の向こうにいる人には当てない(弾の太さの分が壁を抜けないように)
            if (!pierceWall && WallBetween(shotPos, pos)) continue;
            hits.Add((target, along));
        }
        var killed = false;
        foreach (var (target, _) in hits.OrderBy(h => h.along))
        {
            shotTried.Add(target.PlayerId);
            if (Kill(target))
            {
                gauge.OnShotKill(shotPowered);
                killed = true;
            }
            // 普通の弾は、守られていても最初に当たった1人で止まる
            if (shotPowered) continue;
            hitWall = true;
            break;
        }
        if (killed) NotifyState();

        shotPos = next;
        shotTraveled += step;
        if (hitWall || shotTraveled >= range - 0.001f)
        {
            EndShot();
            return;
        }
        if (Time.time < shotSendAt) return;
        shotSendAt = Time.time + ShotSendInterval;
        // 絵は体の高さに出す
        var body = (Vector2)Player.transform.position - Player.GetTruePosition();
        if (bulletTile != null && bulletTile.DrawAt(GunbladeArt.BulletLook(shotPowered, ShotWidth, Mathf.Atan2(shotDir.y, shotDir.x) * Mathf.Rad2Deg), shotPos + body)) return;
        bulletTile?.ShowCell(GunbladeArt.Bullet(shotPowered, ShotWidth), shotPos + body, Vector2.zero, Vector2.zero, GunbladeArt.BulletCells);
    }

    float ShotWidth => shotPowered ? OptionSuperWidth.GetFloat() : 1f;

    void EndShot()
    {
        if (!shotFlying) return;
        shotFlying = false;
        bulletTile?.Hide();
    }

    List<PlayerControl> Targets(HashSet<byte> tried) => PlayerCatch.AllAlivePlayerControls
        .Where(t => t != null && !Is(t) && t.IsAlive() && !t.inVent && !tried.Contains(t.PlayerId))
        .Where(t => OptionHitTeam.GetBool() || !Player.IsTeammate(t) || SuddenDeathMode.NowSuddenDeathMode)
        .ToList();

    static bool WallBetween(Vector2 from, Vector2 to) => PhysicsHelpers.AnythingBetween(from, to, Constants.ShadowMask, false);

    /// <summary>キルする。守りなどで防がれたら false</summary>
    bool Kill(PlayerControl target)
    {
        CustomRoleManager.OnCheckMurder(Player, target, target, target, true, deathReason: CustomDeathReason.Kill);
        return !target.IsAlive();
    }

    // ===== 足の速さ =====

    void SetSpeed()
    {
        if (savedSpeed >= 0f) return;
        savedSpeed = Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var now) ? now : Main.NormalOptions.PlayerSpeedMod;
        forcedSpeed = savedSpeed * OptionSpeed.GetFloat();
        Main.AllPlayerSpeed[Player.PlayerId] = forcedSpeed;
        Player.MarkDirtySettings();
    }

    void RestoreSpeed()
    {
        if (savedSpeed < 0f) return;
        // 出している間にほかの役職が速さを変えていたら、そちらを優先する
        if (Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var now) && Mathf.Abs(now - forcedSpeed) < 0.0001f)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed;
            Player.MarkDirtySettings();
        }
        savedSpeed = forcedSpeed = -1f;
    }

    // ===== 武器の表示 =====

    // 銃の絵の大きさは、斬撃の大きさの設定では変えない
    float ArtSize(bool powered) => weapon != GunbladeWeapon.Sword ? 1f
        : OptionSlashSize.GetFloat() * (powered ? OptionBigSwordSize.GetFloat() : 1f);

    // 刃の届く長さは、画面に出ている絵の大きさに合わせる
    float BladeLength(bool powered)
    {
        var art = GunbladeArt.Weapon(GunbladeWeapon.Sword, powered, 0, ArtSize(powered));
        var cell = weaponTile != null && weaponTile.CellWorld > 0f ? weaponTile.CellWorld : art.FallbackCell;
        return art.CellsPerUnit * cell;
    }

    void ShowWeapon(int angle, bool powered, bool force = false)
    {
        if (!PoolCreated) return;
        var key = $"{weapon}:{powered}:{angle}";
        var home = (Vector2)Player.transform.position;
        if (!force)
        {
            if (Time.time < nextSendAt) return;
            if (key == shownKey && Vector2.Distance(home, shownAt) < 0.05f) return;
        }
        nextSendAt = Time.time + SendInterval;
        if (weaponTile.DrawHeld(GunbladeArt.Look(weapon, powered, angle, ArtSize(powered)), Player, GunbladeArt.SwordCell(ArtSize(powered))))
        {
            shownKey = key;
            shownAt = home;
            return;
        }
        var art = GunbladeArt.Weapon(weapon, powered, angle, ArtSize(powered));
        weaponTile.ShowCell(art.Text, home + new Vector2(0f, -0.1f), art.CenterCells, Vector2.zero, art.WidthCells);
        shownKey = key;
        shownAt = home;
    }

    void HideWeapon()
    {
        if (shownKey == "") return;
        shownKey = "";
        weaponTile?.Hide();
    }

    bool PoolCreated => weaponTile is { Created: true, Failed: false } && bulletTile is { Created: true, Failed: false };

    void EnsurePool()
    {
        if (weaponTile is { Failed: false } && bulletTile is { Failed: false }) return;
        if (weaponTile != null || bulletTile != null)
        {
            EndShot();
            PutAway();
            RemovePool();
        }
        if (poolSpawnAt < 0f) { poolSpawnAt = Time.time + PoolSpawnDelay; return; }
        if (Time.time < poolSpawnAt) return;
        poolSpawnAt = -1f;
        weaponTile = new SantaTile();
        bulletTile = new SantaTile();
    }

    void RemovePool()
    {
        weaponTile?.Despawn();
        bulletTile?.Despawn();
        weaponTile = bulletTile = null;
        shotFlying = false;
        poolSpawnAt = -1f;
        shownKey = "";
        poolReady = false;
    }

    // ===== 会議 =====

    void ClearForMeeting()
    {
        if (AmongUsClient.Instance?.AmHost != true) return;
        EndShot();
        PutAway();
        RemovePool();
        // 会議の後は、斬る方のクールダウンから始める
        phantomCooldown = OptionSlashCooldown.GetFloat();
        attackAt = 0f;
        SendRPC();
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => ClearForMeeting();
    public override void OnStartMeeting() => ClearForMeeting();

    // ===== 本人への表示 =====

    void NotifyState()
    {
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write((byte)weapon);
        sender.Writer.Write(poolReady);
        sender.Writer.Write((byte)gauge.Ammo);
        sender.Writer.Write((byte)gauge.Points);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        weapon = (GunbladeWeapon)reader.ReadByte();
        poolReady = reader.ReadBoolean();
        int ammo = reader.ReadByte(), points = reader.ReadByte();
        gauge.Apply(ammo, points);
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive()) return "";
        if (!poolReady) return Utils.ColorString(Color.gray, GetString("GunbladerPreparing"));
        var name = GetString(weapon switch
        {
            GunbladeWeapon.Sword => "GunbladerSword",
            GunbladeWeapon.Gun => "GunbladerGun",
            _ => "GunbladerStowed",
        });
        var text = $"{name}｜{GetString("GunbladerAmmo")} {new string('●', gauge.Ammo)}{new string('○', gauge.MaxAmmo - gauge.Ammo)}";
        if (gauge.PowerEnabled)
            text += "｜" + (gauge.Full
                ? $"<#ffcc33>{GetString(PowerText())}</color>"
                : new string('★', gauge.Points) + new string('☆', gauge.NeedPoints - gauge.Points));
        return Utils.ColorString(RoleInfo.RoleColor, text);
    }

    // 今の武器で使えない強化(「大剣だけ」で銃を持っている時など)は、たまっていることだけを出す
    string PowerText() => !gauge.Powered(weapon) ? "GunbladerPowerFull"
        : weapon == GunbladeWeapon.Sword ? "GunbladerBigSwordReady" : "GunbladerSuperReady";
}
