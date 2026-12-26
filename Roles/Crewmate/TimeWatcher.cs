using TownOfHost.Patches;
using System;
using System.Collections.Generic;
using AmongUs.GameOptions;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Madmate;
using TownOfHost.Roles.Neutral;

namespace TownOfHost.Roles.Crewmate;

// タイムウォッチャー: クールタイムが明けた状態でペットを撫でると、視える時間のあいだ動けなくなり、
// 遡る秒数前に自分の視界内にいたプレイヤー(設定により死体も)の位置に、自分にだけ見えるダミーを置く。
public sealed class TimeWatcher : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(TimeWatcher),
            player => new TimeWatcher(player),
            CustomRoles.TimeWatcher,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            1003300,
            SetupOptionItem,
            "tmw",
            "#9FA8DA",
            (0, -3),
            introSound: () => GetIntroSound(RoleTypes.Crewmate),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public TimeWatcher(PlayerControl player) : base(RoleInfo, player, () => HasTask.True)
    {
        context = new RoleAbilityContext(this);
        readyAt = 0f;
    }

    static OptionItem OptionCooldown, OptionRewindTime, OptionViewTime, OptionShowColor, OptionShowBodies, OptionMaxCount;
    enum OptionName { TimeWatcherRewindTime, TimeWatcherViewTime, TimeWatcherShowColor, TimeWatcherShowBodies, TimeWatcherMaxCount }

    struct Seen
    {
        public Vector2 Pos;
        public int ColorId;
        public bool IsBody;
        public float Distance;
    }

    const float RecordInterval = 0.25f;
    const int GrayColorId = 15;

    readonly RoleAbilityContext context;
    readonly List<(float Time, List<Seen> Entries)> history = new();
    readonly List<TimeWatcherDummy> dummies = new();
    float recordTimer;
    float readyAt;
    LateTask releaseTask;

    internal bool IsMovementLocked => releaseTask != null;

    static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.Cooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRewindTime = FloatOptionItem.Create(RoleInfo, 11, OptionName.TimeWatcherRewindTime, new(0.5f, 180f, 0.5f), 10f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionViewTime = FloatOptionItem.Create(RoleInfo, 12, OptionName.TimeWatcherViewTime, new(0.5f, 180f, 0.5f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionShowColor = BooleanOptionItem.Create(RoleInfo, 13, OptionName.TimeWatcherShowColor, false, false);
        OptionShowBodies = BooleanOptionItem.Create(RoleInfo, 14, OptionName.TimeWatcherShowBodies, false, false);
        OptionMaxCount = IntegerOptionItem.Create(RoleInfo, 15, OptionName.TimeWatcherMaxCount, new(1, 99, 1), 5, false);
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        // エンジニアのボタンはクールタイム表示用
        AURoleOptions.EngineerCooldown = OptionCooldown.GetFloat();
        AURoleOptions.EngineerInVentMaxTime = 0f;
    }

    public override bool OnEnterVent(PlayerPhysics physics, int ventId) => false;

    public override void Add() => PetActionManager.Register(Player.PlayerId, OnPet);

    public override void OnDestroy()
    {
        PetActionManager.Unregister(Player.PlayerId);
        releaseTask?.CallStop();
        releaseTask = null;
        RemoveDummies();
        history.Clear();
    }

    public override void StartGameTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        readyAt = Time.time + OptionCooldown.GetFloat();
        history.Clear();
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        readyAt = Time.time + OptionCooldown.GetFloat();
        history.Clear();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null || player.PlayerId != Player.PlayerId || !Player.IsAlive()) return;
        if (!GameStates.IsInTask || GameStates.Intro || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        recordTimer -= Time.fixedDeltaTime;
        if (recordTimer > 0f) return;
        recordTimer = RecordInterval;
        Record();
    }

    // 視界内(壁の向こうは除く)にいるプレイヤー・死体の位置を記録する
    void Record()
    {
        if (ShipStatus.Instance == null || Player.Data == null) return;
        float radius = ShipStatus.Instance.CalculateLightRadius(Player.Data);
        var now = Time.time;
        var entries = new List<Seen>();
        if (float.IsFinite(radius) && radius > 0f)
        {
            var from = Player.GetTruePosition();
            foreach (var pc in PlayerCatch.AllAlivePlayerControls)
            {
                if (pc == null || pc.PlayerId == Player.PlayerId || pc.Data == null || pc.Data.Disconnected || pc.inVent) continue;
                var to = pc.GetTruePosition();
                if (!IsVisible(from, to, radius)) continue;
                entries.Add(new Seen
                {
                    Pos = pc.transform.position,
                    ColorId = pc.CurrentOutfit?.ColorId ?? GrayColorId,
                    IsBody = false,
                    Distance = Vector2.Distance(from, to)
                });
            }
            if (OptionShowBodies.GetBool())
            {
                foreach (var body in UnityEngine.Object.FindObjectsOfType<DeadBody>())
                {
                    if (body == null || !body.gameObject.activeInHierarchy) continue;
                    if (MadCleaner.IsCleaned(body.ParentId) || Tiger.IsPredatedBody(body.ParentId)) continue;
                    var to = body.TruePosition;
                    if (!IsVisible(from, to, radius)) continue;
                    var owner = PlayerCatch.GetPlayerById(body.ParentId);
                    entries.Add(new Seen
                    {
                        Pos = body.transform.position,
                        ColorId = owner?.Data?.DefaultOutfit?.ColorId ?? GrayColorId,
                        IsBody = true,
                        Distance = Vector2.Distance(from, to)
                    });
                }
            }
        }
        history.Add((now, entries));
        float keep = now - OptionRewindTime.GetFloat() - 1f;
        while (history.Count > 1 && history[0].Time < keep) history.RemoveAt(0);
    }

    static bool IsVisible(Vector2 from, Vector2 to, float radius)
        => Vector2.Distance(from, to) <= radius && !PhysicsHelpers.AnythingBetween(from, to, Constants.ShadowMask, false);

    List<Seen> FindSnapshot(float target)
    {
        for (int i = history.Count - 1; i >= 0; i--)
            if (history[i].Time <= target) return history[i].Entries;
        return history.Count > 0 ? history[0].Entries : null;
    }

    void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !context.CanAct || IsMovementLocked) return;
        if (Time.time < readyAt) return;

        var snapshot = FindSnapshot(Time.time - OptionRewindTime.GetFloat());
        releaseTask = new LateTask(EndView, OptionViewTime.GetFloat(), "TimeWatcher.EndView");
        Player.MarkDirtySettings();

        if (snapshot != null && snapshot.Count > 0)
        {
            var list = new List<Seen>(snapshot);
            list.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            int max = Math.Min(list.Count, OptionMaxCount.GetInt());
            bool showColor = OptionShowColor.GetBool();
            string bodyLabel = Translator.GetString("TimeWatcherBody");
            for (int i = 0; i < max; i++)
            {
                var e = list[i];
                dummies.Add(new TimeWatcherDummy(context, Player.PlayerId, e.Pos,
                    showColor ? e.ColorId : GrayColorId, e.IsBody ? bodyLabel : ""));
            }
        }
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が過去を視た(ダミー{dummies.Count}体)", "TimeWatcher");
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    void EndView()
    {
        releaseTask = null;
        RemoveDummies();
        if (!context.IsCurrent || !GameStates.InGame || GameStates.IsEnded) return;
        Player.MarkDirtySettings();
        if (!Player.IsAlive() || !GameStates.IsInTask || GameStates.CalledMeeting) return;
        readyAt = Time.time + OptionCooldown.GetFloat();
        Player.RpcResetAbilityCooldown();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    void RemoveDummies()
    {
        foreach (var dummy in dummies)
        {
            try { dummy.Remove(); }
            catch (Exception e) { Logger.Warn("TimeWatcher dummy cleanup failed: " + e.GetType().Name, "TimeWatcher"); }
        }
        dummies.Clear();
    }

    void Cancel()
    {
        bool wasLocked = IsMovementLocked;
        releaseTask?.CallStop();
        releaseTask = null;
        RemoveDummies();
        history.Clear();
        if (wasLocked && AmongUsClient.Instance.AmHost && Player != null) Player.MarkDirtySettings();
    }

    public override void OnStartMeeting() => Cancel();
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => Cancel();
    public override void OnDead(PlayerControl player)
    {
        if (player != null && Is(player)) Cancel();
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer == null || seen != seer || seer.PlayerId != Player.PlayerId || isForMeeting || !Player.IsAlive() || !IsMovementLocked) return "";
        return $"<{RoleInfo.RoleColorCode}>{Translator.GetString("TimeWatcherViewing")}</color>";
    }

    // タイムウォッチャー本人にだけ見えるダミー
    sealed class TimeWatcherDummy : CustomNetObject
    {
        readonly RoleAbilityContext context;
        readonly byte viewerId;
        readonly Vector2 target;
        readonly int colorId;
        readonly string label;
        bool removed;

        public TimeWatcherDummy(RoleAbilityContext context, byte viewerId, Vector2 target, int colorId, string label)
        {
            this.context = context;
            this.viewerId = viewerId;
            this.target = target;
            this.colorId = colorId;
            this.label = label ?? "";
            CreateNetObject(new Vector2(50f, 50f));
        }

        protected override bool CanCreate => !removed && context.CanAct;

        protected override bool ClientDrawn => true;

        protected override byte ClientViewer => viewerId;

        protected override void OnDrawn() => DrawAt(new(ClientArt.Figure, 1f, Color: ClientLook.Player(colorId), Flag: label != ""), target);

        protected override void OnCreated()
        {
            if (!CanCreate || PlayerControl == null) { Remove(); return; }
            try
            {
                SetAppearance(colorId, displayName: label);
                if (PlayerControl.cosmetics?.nameText != null) PlayerControl.cosmetics.nameText.text = label;
                foreach (var pc in PlayerCatch.AllPlayerControls)
                {
                    if (pc == null || pc.PlayerId == viewerId || pc.Data == null || pc.Data.Disconnected) continue;
                    Hide(pc);
                }
                SnapToPosition(target);
            }
            catch (Exception e)
            {
                Logger.Warn("TimeWatcher dummy setup failed: " + e.GetType().Name, "TimeWatcher");
                Remove();
            }
        }

        public void Remove()
        {
            if (removed) return;
            removed = true;
            Despawn();
        }

        public override void OnMeeting() => Remove();
    }
}
