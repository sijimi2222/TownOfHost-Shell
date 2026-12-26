using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// 1人を、ほかの人の画面から見えなくする(透明化・仮死で使う)。ホストだけが使う。
/// ・モヤなし: ほかの人の画面でだけ、マップの外に置き続ける(HideSid)
/// ・モヤあり: ほかの人の画面でその人をファントムにして、ゲーム本体の「消える」を再生する(必ずモヤが出る)
///   MOD を入れた参加者はこの通信を受け付けないので、その人にはモヤなしの方を使う
/// ホスト自身の画面では位置を動かせない(判定がずれる)ので、絵だけを消す。
/// </summary>
internal sealed class PlayerVeil
{
    readonly PlayerControl player;
    readonly RoleTypes baseRole;
    readonly List<PlayerControl> moved = new();     // モヤなしで隠した相手
    readonly List<PlayerControl> vanished = new();  // モヤありで隠した相手
    ushort startSid;
    int refreshes;
    float refreshAt;
    float restoreRoleAt = -1f;
    bool hideOnHost;
    public bool Active { get; private set; }
    static readonly Vector2 Outside = new(50f, 50f); // ダミーを片付けておく場所と同じ(通信で送れる一番端)
    const float RefreshInterval = 5f, AppearTime = 2.5f;

    public PlayerVeil(PlayerControl player, RoleTypes baseRole)
    {
        this.player = player;
        this.baseRole = baseRole;
    }

    public void Hide(bool smoke)
    {
        FinishAppear();
        if (Active || player == null) return;
        Active = true;
        startSid = player.NetTransform.lastSequenceId;
        refreshes = 0;
        refreshAt = Time.time + RefreshInterval;
        moved.Clear();
        vanished.Clear();
        foreach (var viewer in PlayerCatch.AllPlayerControls)
        {
            if (!Usable(viewer) || viewer.PlayerId == player.PlayerId) continue;
            if (smoke && (viewer.AmOwner || !viewer.IsModClient())) vanished.Add(viewer);
            else if (!viewer.AmOwner) moved.Add(viewer);
        }
        hideOnHost = !smoke && !player.AmOwner;
        foreach (var viewer in vanished)
        {
            SetRoleFor(player, viewer, RoleTypes.Phantom);
            if (viewer.AmOwner) player.SetRoleInvisibility(true, true, true);
            else Send(viewer, sender => sender.StartRpc(player.NetId, RpcCalls.StartVanish).EndRpc());
        }
        SendOutside();
        if (player.AmOwner) SetOwnAlpha(0.5f);
    }

    /// <summary>毎フレーム</summary>
    public void Tick()
    {
        if (restoreRoleAt >= 0f && Time.time >= restoreRoleAt) FinishAppear();
        if (!Active) return;
        if (hideOnHost && player.Visible) player.Visible = false;
        if (Time.time >= refreshAt) Refresh();
    }

    /// <summary>はしごやベントなどで見えてしまった時のために、隠し直す</summary>
    public void Refresh()
    {
        if (!Active) return;
        refreshAt = Time.time + RefreshInterval;
        refreshes++;
        SendOutside();
    }

    /// <param name="smoke">モヤありで隠した時に、現れるモヤも出すか(急ぐ時は出さない)</param>
    public void Show(bool smoke)
    {
        if (!Active) { FinishAppear(); return; }
        Active = false;
        if (player == null) return;
        var here = (Vector2)player.transform.position;
        var (first, second) = HideSid.Show(startSid, refreshes);
        foreach (var viewer in moved.Where(Usable))
            Send(viewer, sender => sender
                .StartRpc(player.NetTransform.NetId, RpcCalls.SnapTo).WriteVector2(here).Write(first).EndRpc()
                .StartRpc(player.NetTransform.NetId, RpcCalls.SnapTo).WriteVector2(here).Write(second).EndRpc());
        moved.Clear();
        if (hideOnHost && !player.inVent) player.Visible = true;
        hideOnHost = false;
        if (player.AmOwner) SetOwnAlpha(1f);
        if (vanished.Count == 0) return;
        if (!smoke) { FinishAppear(); return; }
        Appear(true);
        restoreRoleAt = Time.time + AppearTime;
    }

    // 役を先に戻すと、現れる途中で止まって見えないままになる。すぐに現れる通信を送ってから役を戻す
    void FinishAppear()
    {
        if (Active || vanished.Count == 0) return;
        restoreRoleAt = -1f;
        Appear(false);
        foreach (var viewer in vanished.Where(Usable)) SetRoleFor(player, viewer, RoleSeenBy(viewer));
        vanished.Clear();
    }

    void Appear(bool smoke)
    {
        foreach (var viewer in vanished.Where(Usable))
        {
            if (viewer.AmOwner) player.SetRoleInvisibility(false, smoke, false);
            else Send(viewer, sender => sender.StartRpc(player.NetId, RpcCalls.StartAppear).Write(smoke).EndRpc());
        }
    }

    void SendOutside()
    {
        var sid = HideSid.Hide(startSid, refreshes);
        foreach (var viewer in moved.Where(Usable))
            Send(viewer, sender => sender.StartRpc(player.NetTransform.NetId, RpcCalls.SnapTo).WriteVector2(Outside).Write(sid).EndRpc());
    }

    void SetOwnAlpha(float alpha)
    {
        try { player.cosmetics.SetPhantomRoleAlpha(alpha); } catch { }
    }

    // ===== 役の見え方 =====
    static bool Usable(PlayerControl pc) => pc != null && pc.Data != null && !pc.Data.Disconnected && (pc.AmOwner || pc.GetClientId() != -1);

    static void Send(PlayerControl viewer, Action<CustomRpcSender> write)
    {
        var sender = CustomRpcSender.Create("CardSlasher.Veil", SendOption.Reliable);
        sender.StartMessage(viewer.GetClientId());
        write(sender);
        sender.EndMessage();
        sender.SendMessage();
    }

    /// <summary>viewer の画面でだけ、player の役を変える</summary>
    public static void SetRoleFor(PlayerControl player, PlayerControl viewer, RoleTypes role)
    {
        if (!Usable(viewer) || player == null) return;
        if (viewer.AmOwner) RoleManager.Instance.SetRole(player, role);
        else player.RpcSetRoleDesync(role, viewer.GetClientId());
    }

    // バイパーのキルの後の戻し方(CustomRoleManager)に合わせて、クルーの画面ではクルーに戻す
    RoleTypes RoleSeenBy(PlayerControl viewer) => SeenRole(player, viewer, baseRole);
    static RoleTypes SeenRole(PlayerControl player, PlayerControl viewer, RoleTypes baseRole)
        => viewer.PlayerId == player.PlayerId || viewer.AmOwner || viewer.IsModClient() || viewer.GetCustomRole().IsImpostor() ? baseRole : RoleTypes.Crewmate;

    /// <summary>全員の画面で役を変える(ヴァイプのキルで使う)</summary>
    public static void SetRoleForAll(PlayerControl player, RoleTypes role)
    {
        foreach (var viewer in PlayerCatch.AllPlayerControls) SetRoleFor(player, viewer, role);
    }

    /// <summary>本人以外の画面で役を元に戻す</summary>
    public static void RestoreRoleForOthers(PlayerControl player, RoleTypes baseRole)
    {
        foreach (var viewer in PlayerCatch.AllPlayerControls)
            if (Usable(viewer) && viewer.PlayerId != player.PlayerId) SetRoleFor(player, viewer, SeenRole(player, viewer, baseRole));
    }
}

/// <summary>
/// 爆弾回し屋と同じ爆弾。自分の上から始まり、触れた人へ移る。時間が来た時に持っている人が死ぬ。
/// 直前に持っていた人へは返せない(2人だけの時は返せる)。インポスターの仲間には移らない。
/// </summary>
internal sealed class SlashBomb
{
    readonly PlayerControl owner;
    readonly float holderSpeed;
    PlayerControl holder;
    byte lastHolder = byte.MaxValue;
    float timeLeft, lastPassAt, savedSpeed = -1f, forcedSpeed, sendAt;
    int shownSeconds = -1;
    FireworkTile label;
    const float PassInterval = 1f, PassRange = 1f, SendInterval = 0.15f;
    public bool Finished { get; private set; }
    public int SecondsLeft => Mathf.CeilToInt(timeLeft);

    public SlashBomb(PlayerControl owner, float fuse, float holderSpeed)
    {
        this.owner = owner;
        this.holderSpeed = holderSpeed;
        timeLeft = fuse;
        label = new FireworkTile();
        GiveTo(owner);
    }

    void GiveTo(PlayerControl target)
    {
        RestoreSpeed();
        holder = target;
        lastPassAt = Time.time;
        savedSpeed = Main.AllPlayerSpeed.TryGetValue(holder.PlayerId, out var s) ? s : Main.NormalOptions.PlayerSpeedMod;
        forcedSpeed = savedSpeed * holderSpeed;
        Main.AllPlayerSpeed[holder.PlayerId] = forcedSpeed;
        holder.MarkDirtySettings();
        shownSeconds = -1;
    }

    void RestoreSpeed()
    {
        if (holder == null || savedSpeed < 0f) return;
        // 持っている間にほかの役職が速さを変えていたら、そちらを優先する
        if (Main.AllPlayerSpeed.TryGetValue(holder.PlayerId, out var now) && Mathf.Abs(now - forcedSpeed) < 0.0001f)
        {
            Main.AllPlayerSpeed[holder.PlayerId] = savedSpeed;
            holder.MarkDirtySettings();
        }
        savedSpeed = -1f;
    }

    public void Tick()
    {
        if (Finished) return;
        if (holder == null || holder.Data == null || holder.Data.Disconnected || !holder.IsAlive()) { Remove(); return; }
        timeLeft -= Time.fixedDeltaTime;
        if (timeLeft <= 0f) { Explode(); return; }
        TryPass();
        UpdateLabel();
    }

    void TryPass()
    {
        if (Time.time - lastPassAt < PassInterval || holder.inVent) return;
        var others = PlayerCatch.AllAlivePlayerControls
            .Where(p => p != null && p.PlayerId != holder.PlayerId && !p.inVent)
            .Where(p => p.PlayerId == owner.PlayerId || !owner.IsTeammate(p) || SuddenDeathMode.NowSuddenDeathMode).ToList();
        var pos = holder.GetTruePosition();
        var to = others.Where(p => others.Count <= 1 || p.PlayerId != lastHolder)
            .Select(p => (p, d: Vector2.Distance(pos, p.GetTruePosition())))
            .Where(t => t.d <= PassRange).OrderBy(t => t.d).Select(t => t.p).FirstOrDefault();
        if (to == null) return;
        lastHolder = holder.PlayerId;
        GiveTo(to);
        Logger.Info($"爆弾が {to.GetNameWithRole().RemoveHtmlTags()} に移った (残り{timeLeft:0.0}秒)", nameof(CardSlasher));
    }

    void Explode()
    {
        var victim = holder;
        Remove();
        Logger.Info($"爆弾が {victim.GetNameWithRole().RemoveHtmlTags()} の上で爆発", nameof(CardSlasher));
        if (victim.PlayerId == owner.PlayerId)
        {
            PlayerState.GetByPlayerId(victim.PlayerId).DeathReason = CustomDeathReason.Bombed;
            victim.RpcMurderPlayerV2(victim);
        }
        else CustomRoleManager.OnCheckMurder(owner, victim, victim, victim, true, true, 2, CustomDeathReason.Bombed);
    }

    void UpdateLabel()
    {
        if (label is not { Created: true }) return;
        if (label.DrawOn(Neutral.BombArt.Look(SecondsLeft), holder, Neutral.BombArt.Above)) return;
        if (SecondsLeft == shownSeconds && Time.time < sendAt) return;
        sendAt = Time.time + SendInterval;
        var point = (Vector2)holder.transform.position + new Vector2(0f, 1.1f);
        if (SecondsLeft == shownSeconds) { label.MoveTo(point); return; }
        shownSeconds = SecondsLeft;
        label.Show(Neutral.BombArt.Label(shownSeconds), point);
    }

    public void Remove()
    {
        if (Finished) return;
        Finished = true;
        RestoreSpeed();
        label?.Despawn();
        label = null;
    }
}

/// <summary>ランダムな人の見た目をしたデコイ。会議で消える(CustomNetObject.OnMeeting)</summary>
internal sealed class SlashDecoy : CustomNetObject
{
    readonly Vector2 spot;
    readonly int colorId;
    readonly string skin, hat, visor, name;

    public SlashDecoy(Vector2 spot, PlayerControl model)
    {
        this.spot = spot;
        var look = model.Data.DefaultOutfit;
        colorId = look.ColorId;
        skin = look.SkinId;
        hat = look.HatId;
        visor = look.VisorId;
        name = Main.AllPlayerNames.TryGetValue(model.PlayerId, out var original) ? original : model.Data.GetLogPlayerName();
        CreateNetObject(spot);
    }

    protected override void OnCreated()
    {
        SetAppearance(colorId, skin, hat, "", visor, displayName: name);
        if (PlayerControl?.cosmetics?.nameText != null) PlayerControl.cosmetics.nameText.text = name;
        SnapToPosition(spot);
    }
}
