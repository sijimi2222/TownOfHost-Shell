using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// カードスラッシャー(ぱるるさんの案):
// ・シェイプ画面を開くと、並んでいる人の名前の下にカードの名前が出る。その人を選ぶとカードの効果が出る(変身はしない)
// ・効果は1つだけ。効果の途中で別のカードを選ぶと、前の効果は消える
// ・時間のある効果は会議で消える。「次のキル」で使うカード(ショートキルクール・キャンセルテレポート・ヴァイプ)は会議の後も残る
// ・MODなしの人はシェイプ画面を開いたことがホストに伝わらないので、カードを選べる間は名前の下にカードの名前を出したままにする
// ・ダミーは爆弾とデコイに1個ずつの、1人あたり2個までにする
public sealed class CardSlasher : RoleBase, IImpostor, IUsePhantomButton, IKillFlashSeeable
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(CardSlasher),
            player => new CardSlasher(player),
            CustomRoles.CardSlasher,
            () => RoleTypes.Shapeshifter,
            CustomRoleTypes.Impostor,
            1003600,
            SetupOptionItem,
            "cds",
            "#d94f70",
            OptionSort: (0, -26),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public CardSlasher(PlayerControl player) : base(RoleInfo, player)
    {
        context = new RoleAbilityContext(this);
        veil = new PlayerVeil(player, BaseRole);
        cardTimer = shapeCooldown = CardCooldown;
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
    }

    const RoleTypes BaseRole = RoleTypes.Shapeshifter;

    // ===== 設定 =====
    static OptionItem OptionKillCooldown, OptionCardCooldown, OptionChoices, OptionShortKillTime, OptionSpeedAdd, OptionSpeedTime,
        OptionShieldCount, OptionShieldTime, OptionDoubleKillTime, OptionInvisibleTime, OptionInvisibleSmoke, OptionVipeTime,
        OptionBombSpeed, OptionBombFuse, OptionFakeDeathTime, OptionDarknessRange, OptionDarknessVision, OptionDarknessTime,
        OptionSelfDestructTime, OptionCounterTime, OptionButtonBreakTime, OptionSeeingTime, OptionRandomShapeTime, OptionCountdownCount;
    static readonly Dictionary<SlashCard, OptionItem> CardOptions = new();
    enum OptionName
    {
        CardSlasherCardCooldown, CardSlasherChoices,
        CardSlasherUseShortKill, CardSlasherShortKillTime,
        CardSlasherUseCancelTeleport,
        CardSlasherUseSpeedUp, CardSlasherSpeedAdd, CardSlasherSpeedTime,
        CardSlasherUseShield, CardSlasherShieldCount, CardSlasherShieldTime,
        CardSlasherUseDoubleKill, CardSlasherDoubleKillTime,
        CardSlasherUseInvisible, CardSlasherInvisibleTime, CardSlasherInvisibleSmoke,
        CardSlasherUseVipe, CardSlasherVipeTime,
        CardSlasherUseBomb, CardSlasherBombSpeed, CardSlasherBombFuse,
        CardSlasherUseFakeDeath, CardSlasherFakeDeathTime,
        CardSlasherUseDarkness, CardSlasherDarknessRange, CardSlasherDarknessVision, CardSlasherDarknessTime,
        CardSlasherUseSelfDestruct, CardSlasherSelfDestructTime,
        CardSlasherUseCounter, CardSlasherCounterTime,
        CardSlasherUseToilet,
        CardSlasherUseButtonBreak, CardSlasherButtonBreakTime,
        CardSlasherUseSeeing, CardSlasherSeeingTime,
        CardSlasherUseRandomShape, CardSlasherRandomShapeTime,
        CardSlasherUseDecoy,
        CardSlasherUseCountdown, CardSlasherCountdownCount,
    }

    static void SetupOptionItem()
    {
        CardOptions.Clear();
        OptionKillCooldown = Seconds(10, GeneralOption.KillCooldown, 0f, 180f, 30f);
        OptionCardCooldown = Seconds(11, OptionName.CardSlasherCardCooldown, 0f, 180f, 20f);
        OptionChoices = IntegerOptionItem.Create(RoleInfo, 12, OptionName.CardSlasherChoices, new(1, 14, 1), 2, false);

        var card = Card(13, SlashCard.ShortKill, OptionName.CardSlasherUseShortKill);
        OptionShortKillTime = Seconds(14, OptionName.CardSlasherShortKillTime, 0f, 180f, 5f, card);
        Card(15, SlashCard.CancelTeleport, OptionName.CardSlasherUseCancelTeleport);
        card = Card(16, SlashCard.SpeedUp, OptionName.CardSlasherUseSpeedUp);
        OptionSpeedAdd = FloatOptionItem.Create(RoleInfo, 17, OptionName.CardSlasherSpeedAdd, new(0.25f, 3f, 0.25f), 0.5f, false, card).SetValueFormat(OptionFormat.Multiplier);
        OptionSpeedTime = Seconds(18, OptionName.CardSlasherSpeedTime, 0.5f, 180f, 10f, card);
        card = Card(19, SlashCard.Shield, OptionName.CardSlasherUseShield);
        OptionShieldCount = IntegerOptionItem.Create(RoleInfo, 20, OptionName.CardSlasherShieldCount, new(1, 99, 1), 1, false, card);
        OptionShieldTime = Seconds(21, OptionName.CardSlasherShieldTime, 0.5f, 180f, 10f, card);
        card = Card(22, SlashCard.DoubleKill, OptionName.CardSlasherUseDoubleKill);
        OptionDoubleKillTime = Seconds(23, OptionName.CardSlasherDoubleKillTime, 0.5f, 180f, 10f, card);
        card = Card(24, SlashCard.Invisible, OptionName.CardSlasherUseInvisible);
        OptionInvisibleTime = Seconds(25, OptionName.CardSlasherInvisibleTime, 0.5f, 180f, 10f, card);
        OptionInvisibleSmoke = BooleanOptionItem.Create(RoleInfo, 26, OptionName.CardSlasherInvisibleSmoke, false, false, card);
        card = Card(27, SlashCard.Vipe, OptionName.CardSlasherUseVipe);
        OptionVipeTime = Seconds(28, OptionName.CardSlasherVipeTime, 0f, 60f, 10f, card);
        card = Card(29, SlashCard.Bomb, OptionName.CardSlasherUseBomb);
        OptionBombSpeed = FloatOptionItem.Create(RoleInfo, 30, OptionName.CardSlasherBombSpeed, new(1f, 2f, 0.05f), 1.25f, false, card).SetValueFormat(OptionFormat.Multiplier);
        OptionBombFuse = Seconds(31, OptionName.CardSlasherBombFuse, 1f, 60f, 20f, card);
        card = Card(32, SlashCard.FakeDeath, OptionName.CardSlasherUseFakeDeath);
        OptionFakeDeathTime = Seconds(33, OptionName.CardSlasherFakeDeathTime, 1f, 999f, 10f, card);
        card = Card(34, SlashCard.Darkness, OptionName.CardSlasherUseDarkness);
        OptionDarknessRange = FloatOptionItem.Create(RoleInfo, 35, OptionName.CardSlasherDarknessRange, new(0.5f, 10f, 0.25f), 1f, false, card).SetValueFormat(OptionFormat.Multiplier);
        OptionDarknessVision = IntegerOptionItem.Create(RoleInfo, 36, OptionName.CardSlasherDarknessVision, new(0, 100, 1), 75, false, card).SetValueFormat(OptionFormat.Percent);
        OptionDarknessTime = Seconds(37, OptionName.CardSlasherDarknessTime, 0.5f, 180f, 10f, card);
        card = Card(38, SlashCard.SelfDestruct, OptionName.CardSlasherUseSelfDestruct);
        OptionSelfDestructTime = Seconds(39, OptionName.CardSlasherSelfDestructTime, 0f, 30f, 3f, card);
        card = Card(40, SlashCard.Counter, OptionName.CardSlasherUseCounter);
        OptionCounterTime = Seconds(41, OptionName.CardSlasherCounterTime, 0.5f, 30f, 5f, card);
        Card(42, SlashCard.Toilet, OptionName.CardSlasherUseToilet);
        card = Card(43, SlashCard.ButtonBreak, OptionName.CardSlasherUseButtonBreak);
        OptionButtonBreakTime = Seconds(44, OptionName.CardSlasherButtonBreakTime, 0.5f, 999f, 20f, card);
        card = Card(45, SlashCard.Seeing, OptionName.CardSlasherUseSeeing);
        OptionSeeingTime = Seconds(46, OptionName.CardSlasherSeeingTime, 0.5f, 999f, 10f, card);
        card = Card(47, SlashCard.RandomShape, OptionName.CardSlasherUseRandomShape);
        OptionRandomShapeTime = Seconds(48, OptionName.CardSlasherRandomShapeTime, 0.5f, 999f, 15f, card);
        Card(49, SlashCard.Decoy, OptionName.CardSlasherUseDecoy);
        card = Card(50, SlashCard.Countdown, OptionName.CardSlasherUseCountdown);
        OptionCountdownCount = Seconds(51, OptionName.CardSlasherCountdownCount, 0.5f, 10f, 3f, card);
    }
    static OptionItem Seconds(int id, System.Enum name, float min, float max, float value, OptionItem parent = null)
        => FloatOptionItem.Create(RoleInfo, id, name, new(min, max, 0.5f), value, false, parent).SetValueFormat(OptionFormat.Seconds);
    static OptionItem Card(int id, SlashCard card, OptionName name)
        => CardOptions[card] = BooleanOptionItem.Create(RoleInfo, id, name, true, false);

    static float CardCooldown => OptionCardCooldown.GetFloat();
    static bool CanUse(SlashCard card) => CardOptions[card].GetBool() && (card != SlashCard.Toilet || Main.NormalOptions.MapId == 4);
    static float Duration(SlashCard card) => card switch
    {
        SlashCard.SpeedUp => OptionSpeedTime.GetFloat(),
        SlashCard.Shield => OptionShieldTime.GetFloat(),
        SlashCard.DoubleKill => OptionDoubleKillTime.GetFloat(),
        SlashCard.Invisible => OptionInvisibleTime.GetFloat(),
        SlashCard.Bomb => OptionBombFuse.GetFloat(),
        SlashCard.FakeDeath => OptionFakeDeathTime.GetFloat(),
        SlashCard.Darkness => OptionDarknessTime.GetFloat(),
        SlashCard.SelfDestruct => OptionSelfDestructTime.GetFloat(),
        SlashCard.Counter => OptionCounterTime.GetFloat(),
        SlashCard.ButtonBreak => OptionButtonBreakTime.GetFloat(),
        SlashCard.Seeing => OptionSeeingTime.GetFloat(),
        SlashCard.RandomShape => OptionRandomShapeTime.GetFloat(),
        SlashCard.Countdown => OptionCountdownCount.GetFloat(),
        _ => 0f,
    };

    // ===== 状態 =====
    readonly RoleAbilityContext context;
    readonly SlashCardHand hand = new();
    readonly PlayerVeil veil;
    bool disposed;
    bool CanAct => !disposed && context.CanAct;

    SlashCard effect;
    float effectLeft;
    int shownSeconds;
    int shield;
    float cardTimer;          // 0 になるとカードを選べる
    float shapeCooldown;      // ボタンに出すクールダウン
    bool cardsReady;          // MOD を入れた本人にも送って、表示に使う
    bool dealt;
    const float ReadyMargin = 1f; // 通信の遅れでボタンの方が先に明けても選べるよう、少しだけ早く配る

    Vector2 effectSpot;       // カウンターで止まる場所・仮死を使った場所
    float savedSpeed = -1f, forcedSpeed = -1f;
    float dissolveUntil = -1f;
    float darkCheckAt;
    readonly HashSet<byte> darkened = new();
    SlashBomb bomb;
    SlashDecoy decoy;

    public float CalculateKillCooldown()
    {
        var cooldown = OptionKillCooldown.GetFloat();
        return effect == SlashCard.ShortKill ? Mathf.Max(0.1f, cooldown - OptionShortKillTime.GetFloat()) : cooldown;
    }
    public bool CanUseKillButton() => Player.IsAlive() && effect != SlashCard.FakeDeath;
    public bool CanUseImpostorVentButton() => effect is not (SlashCard.FakeDeath or SlashCard.Counter);
    public override bool CanUseAbilityButton() => Player.IsAlive() && effect != SlashCard.FakeDeath;
    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.ShapeshifterCooldown = shapeCooldown;
        // 変身は時間が来たらホスト側で解く。ゲーム側の時間切れが先に来ないよう、少し長くしておく
        AURoleOptions.ShapeshifterDuration = OptionRandomShapeTime.GetFloat() + 5f;
        AURoleOptions.PhantomCooldown = 0.1f;
    }
    bool IUsePhantomButton.IsPhantomRole => effect == SlashCard.DoubleKill;
    bool IUsePhantomButton.UseOneclickButton => effect == SlashCard.DoubleKill;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override string GetAbilityButtonText() => GetString(effect switch
    {
        SlashCard.DoubleKill => "CardSlasherKillButton",
        SlashCard.RandomShape => "CardSlasherRevertButton",
        _ => "CardSlasherCardButton",
    });

    public override void OnDestroy()
    {
        CustomRoleManager.LowerOthers.Remove(GetLowerTextOthers);
        disposed = true;
        if (AmongUsClient.Instance?.AmHost != true) return;
        bomb?.Remove();
        decoy?.Despawn();
        decoy = null;
        if (Player == null || Player.Data == null || !GameStates.InGame) return;
        EndEffect(quick: true);
        veil.Show(false);
    }

    // ===== カードを選ぶ(シェイプ画面) =====
    public override bool CheckShapeshift(PlayerControl target, ref bool shouldAnimate)
    {
        if (target.PlayerId == Player.PlayerId)
        {
            // 変身を解くボタン。解くのはこの後の共通処理に任せる
            if (effect != SlashCard.RandomShape) return Player.shapeshifting || Main.CheckShapeshift.GetValueOrDefault(Player.PlayerId);
            effect = SlashCard.None;
            ResetAbilityLater();
            NotifyState();
            return true;
        }
        shouldAnimate = false;
        var card = hand.At(target.PlayerId);
        if (!CanAct || card == SlashCard.None || cardTimer > ReadyMargin || effect is SlashCard.FakeDeath or SlashCard.RandomShape) return false;
        // 「変身しない」の返事が先に届くように、少しだけ待ってから効果を出す
        cardTimer = Mathf.Max(CardCooldown, ReadyMargin + 0.1f);
        _ = new LateTask(() => { if (CanAct) Use(card); }, 0.15f, "CardSlasher.Use", true);
        return false;
    }

    void Use(SlashCard card)
    {
        EndEffect(quick: true);
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} がカードを使った: {card}", nameof(CardSlasher));
        cardTimer = CardCooldown;
        dealt = cardsReady = false;
        hand.Clear();
        effect = card;
        effectLeft = Duration(card);
        shownSeconds = -1;
        effectSpot = Player.transform.position;
        // 役を変えるカードは、役を変えた後にボタンを戻す
        var roleChanged = false;
        switch (card)
        {
            case SlashCard.ShortKill:
                // クールダウン中ならその場で短くする。もう明けている時は、次のキルの後を短くする
                var left = KillCooldownLeft();
                if (left > 1f)
                {
                    effect = SlashCard.None;
                    SetKillCooldownLeft(left - OptionShortKillTime.GetFloat());
                }
                else ApplyKillCooldownOption();
                break;
            case SlashCard.SpeedUp:
                SetSpeed(CurrentSpeed + OptionSpeedAdd.GetFloat());
                break;
            case SlashCard.Shield:
                shield = OptionShieldCount.GetInt();
                break;
            case SlashCard.DoubleKill:
                SetSelfRole(RoleTypes.Phantom);
                roleChanged = true;
                break;
            case SlashCard.Invisible:
                veil.Hide(OptionInvisibleSmoke.GetBool());
                break;
            case SlashCard.Vipe:
                // 溶ける時間は見ている人の設定が使われるので、先に全員へ送っておく
                UtilsOption.MarkEveryoneDirtySettings();
                break;
            case SlashCard.Bomb:
                bomb = new SlashBomb(Player, OptionBombFuse.GetFloat(), OptionBombSpeed.GetFloat());
                break;
            case SlashCard.FakeDeath:
                BecomeGhost();
                roleChanged = true;
                break;
            case SlashCard.Counter:
                SetSpeed(Main.MinSpeed);
                break;
            case SlashCard.Toilet:
                for (byte door = 79; door <= 82; door++) ShipStatus.Instance.RpcUpdateSystem(SystemTypes.Doors, door);
                break;
            case SlashCard.RandomShape:
                var models = PlayerCatch.AllAlivePlayerControls.Where(p => p != null && !Is(p)).ToArray();
                if (models.Length == 0) effect = SlashCard.None;
                else Player.RpcShapeshift(models[IRandom.Instance.Next(models.Length)], true);
                break;
            case SlashCard.Decoy:
                decoy?.Despawn();
                var looks = PlayerCatch.AllPlayerControls.Where(p => p != null && p.Data != null && !p.Data.Disconnected && !Is(p)).ToArray();
                if (looks.Length > 0) decoy = new SlashDecoy(effectSpot, looks[IRandom.Instance.Next(looks.Length)]);
                break;
        }
        if (SlashCards.Instant(card)) effect = SlashCard.None;
        if (!roleChanged) ResetAbilityLater();
        NotifyState();
        if (effect == SlashCard.Countdown) TickSeconds();
    }

    /// <param name="quick">会議や別のカードで急いで消す時は true(消えるモヤや変身の動きを出さない)</param>
    void EndEffect(bool quick)
    {
        var ended = effect;
        if (ended == SlashCard.None) return;
        effect = SlashCard.None;
        effectLeft = 0f;
        switch (ended)
        {
            case SlashCard.ShortKill:
                ApplyKillCooldownOption();
                break;
            case SlashCard.SpeedUp:
            case SlashCard.Counter:
                RestoreSpeed();
                break;
            case SlashCard.Shield:
                shield = 0;
                break;
            case SlashCard.DoubleKill:
                SetSelfRole(BaseRole);
                break;
            case SlashCard.Invisible:
                veil.Show(!quick);
                break;
            case SlashCard.Vipe:
                UtilsOption.MarkEveryoneDirtySettings();
                break;
            case SlashCard.Bomb:
                bomb?.Remove();
                bomb = null;
                break;
            case SlashCard.FakeDeath:
                ReturnFromGhost();
                break;
            case SlashCard.Darkness:
                SetDarkened(new HashSet<byte>());
                break;
            case SlashCard.RandomShape:
                if (Player != null && Player.Data != null) Player.RpcShapeshift(Player, !quick);
                ResetAbilityLater();
                break;
            case SlashCard.Countdown:
                UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
                break;
        }
    }

    // ===== 毎フレーム =====
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.IsCurrent || !Is(player)) return;
        veil.Tick();
        if (!CanAct)
        {
            if (!Player.IsAlive() && effect != SlashCard.None)
            {
                EndEffect(quick: true);
                NotifyState();
            }
            return;
        }
        TickCards();
        if (effect == SlashCard.None || SlashCards.UntilNextKill(effect)) return;

        switch (effect)
        {
            case SlashCard.Bomb:
                bomb.Tick();
                if (bomb.Finished)
                {
                    EndEffect(quick: false);
                    NotifyState();
                    return;
                }
                break;
            case SlashCard.Counter:
                if (Vector2.Distance(Player.transform.position, effectSpot) > 0.02f) Player.RpcSnapToForced(effectSpot);
                break;
            case SlashCard.Darkness:
                TickDarkness();
                break;
        }
        effectLeft -= Time.fixedDeltaTime;
        if (effectLeft > 0f || effect == SlashCard.Bomb)
        {
            TickSeconds();
            return;
        }
        var selfDestruct = effect == SlashCard.SelfDestruct;
        EndEffect(quick: false);
        NotifyState();
        if (!selfDestruct) return;
        MyState.DeathReason = CustomDeathReason.Suicide;
        Player.RpcMurderPlayerV2(Player);
    }

    void TickCards()
    {
        if (cardTimer > 0f) cardTimer -= Time.fixedDeltaTime;
        if (cardTimer > ReadyMargin || effect is SlashCard.FakeDeath or SlashCard.RandomShape) return;
        var holders = PlayerCatch.AllAlivePlayerControls.Where(p => p != null && !Is(p)).Select(p => p.PlayerId).OrderBy(id => id).ToArray();
        if (!dealt)
        {
            dealt = true;
            hand.Deal(SlashCards.All.Where(CanUse), holders, OptionChoices.GetInt(), max => IRandom.Instance.Next(max));
        }
        else if (!hand.MoveFrom(holders) && cardsReady) return;
        cardsReady = true;
        SendRPC();
        // ほかの人の名前の下に出すので、本人の画面の全員の名前を送り直す
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    void TickSeconds()
    {
        var seconds = Mathf.CeilToInt(effect == SlashCard.Bomb ? bomb.SecondsLeft : effectLeft);
        if (seconds == shownSeconds) return;
        shownSeconds = seconds;
        SendRPC();
        // カウントダウンだけは全員に見せる
        if (effect == SlashCard.Countdown) UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        else UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    // ===== 本人の役の切り替え =====
    // 役を変えると本人の画面のキルとカードのクールダウンが狂うので、残り時間を入れ直す
    void SetSelfRole(RoleTypes role)
    {
        if (!Player.IsAlive()) return;
        // 試合中にほかの役職へ変わった時は、新しい役職の役を上書きしない(幽霊のままにはしない)
        if (disposed && !ghost) return;
        ghost = role == RoleTypes.ImpostorGhost;
        var left = KillCooldownLeft();
        PlayerVeil.SetRoleFor(Player, Player, role);
        _ = new LateTask(() =>
        {
            if (!CanAct || effect == SlashCard.FakeDeath) return;
            SetKillCooldownLeft(left - 0.2f);
            ResetAbility();
        }, 0.2f, "CardSlasher.RoleChanged", true);
    }

    void ResetAbility()
    {
        shapeCooldown = Mathf.Max(0.1f, cardTimer);
        Player.RpcResetAbilityCooldown(Sync: true);
    }
    void ResetAbilityLater() => _ = new LateTask(() => { if (CanAct) ResetAbility(); }, 0.1f, "CardSlasher.ResetAbility", true);

    // ===== キルクール =====
    float killSetAt = -10f, killSetTo;
    bool ghost;               // 仮死で、本人の画面を幽霊にしている
    float KillCooldownLeft()
    {
        // SetKillCooldown の直後の1秒ほどは、共通の値が一時的に変わっている
        if (Time.time < killSetAt + 1.5f) return Mathf.Max(0f, killSetTo - (Time.time - killSetAt));
        return IUsePhantomButton.GetRemainingKillCooldown(Player);
    }
    void SetKillCooldownLeft(float seconds)
    {
        seconds = Mathf.Max(0.1f, seconds);
        Player.ResetKillCooldown();
        IUsePhantomButton.IPPlayerKillCooldown[Player.PlayerId] = 0f;
        var total = IUsePhantomButton.GetRemainingKillCooldown(Player);
        Player.SetKillCooldown(seconds);
        IUsePhantomButton.IPPlayerKillCooldown[Player.PlayerId] = Mathf.Max(0f, total - seconds);
        killSetAt = Time.time;
        killSetTo = seconds;
    }
    void ApplyKillCooldownOption()
    {
        Player.ResetKillCooldown();
        Player.SyncSettings();
    }

    // ===== キル =====
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!Is(info.AttemptKiller) || info.IsSuicide || !info.CanKill || !info.DoKill || info.KillPower <= info.GuardPower) return;
        switch (effect)
        {
            case SlashCard.FakeDeath:
                info.DoKill = false;
                break;
            case SlashCard.CancelTeleport:
            case SlashCard.Invisible: // 透明の間に相手の所へ飛ぶと、ほかの人の画面で一瞬見えてしまう
                info.DoKill = false;
                if (KillInPlace(info.AttemptTarget, info.KillPower)) Player.SetKillCooldown();
                break;
            case SlashCard.Vipe:
                // 死体が溶けるかは、見ている人の画面でのキルした人の役で決まる
                PlayerVeil.SetRoleForAll(Player, RoleTypes.Viper);
                _ = new LateTask(() =>
                {
                    if (!context.IsCurrent) return;
                    PlayerVeil.RestoreRoleForOthers(Player, BaseRole);
                    SetSelfRole(BaseRole);
                }, 0.6f, "CardSlasher.VipeEnd", true);
                break;
        }
    }

    /// <summary>相手がその場で倒れるキル(キルした人は動かない)。守りなどで防がれたら false</summary>
    bool KillInPlace(PlayerControl target, int power = 1)
    {
        CustomRoleManager.OnCheckMurder(Player, target, target, target, true, Killpower: power, deathReason: CustomDeathReason.Kill);
        return !target.IsAlive();
    }

    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (info.IsSuicide || !SlashCards.UntilNextKill(effect)) return;
        var used = effect;
        if (used == SlashCard.Vipe)
        {
            if (info.IsFakeSuicide) return;
            // 死体が出るまでは、溶ける時間の設定を残す
            dissolveUntil = Time.time + 2f;
            _ = new LateTask(UtilsOption.MarkEveryoneDirtySettings, 2.1f, "CardSlasher.VipeOption", true);
        }
        effect = SlashCard.None;
        if (used == SlashCard.ShortKill)
        {
            // このキルのクールダウンは短いまま始まっている。設定を元に戻し、短くした分を進めておく
            _ = new LateTask(() =>
            {
                if (!context.IsCurrent) return;
                ApplyKillCooldownOption();
                IUsePhantomButton.IPPlayerKillCooldown[Player.PlayerId] = IUsePhantomButton.IPPlayerKillCooldown.GetValueOrDefault(Player.PlayerId) + OptionShortKillTime.GetFloat();
            }, 0.5f, "CardSlasher.ShortKillEnd", true);
        }
        NotifyState();
    }

    // ダブルキル: ファントムボタンでもキルする。キルボタンのクールダウンは変えない
    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        if (AmongUsClient.Instance?.AmHost != true || !CanAct || effect != SlashCard.DoubleKill) return;
        var target = Player.GetKillTarget(true);
        if (target == null || !KillInPlace(target)) return;
        // この後すぐにシェイプへ戻すので、共通処理の戻し方は使わない
        AdjustKillCooldown = false;
        ResetCooldown = null;
        EndEffect(quick: false);
        NotifyState();
    }

    public override bool OnCheckMurderAsTarget(MurderInfo info)
    {
        if (info.IsSuicide || !info.DoKill) return true;
        var killer = info.AttemptKiller;
        switch (effect)
        {
            case SlashCard.FakeDeath:
                return false;
            case SlashCard.Invisible:
                // 見えない所に死体が出ないように、先に姿を戻す
                EndEffect(quick: true);
                NotifyState();
                return true;
            case SlashCard.Shield:
                info.GuardPower = 1;
                shield--;
                Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} のシールド残り{shield}枚", nameof(CardSlasher));
                if (shield <= 0) EndEffect(quick: false);
                NotifyState();
                return true;
            case SlashCard.Counter: // 賢者(Sage)と同じ
                info.DoKill = false;
                _ = new LateTask(() =>
                {
                    if (killer == null || !killer.IsAlive() || !context.IsCurrent || GameStates.CalledMeeting) return;
                    PlayerState.GetByPlayerId(killer.PlayerId).DeathReason = CustomDeathReason.Counter;
                    killer.SetRealKiller(Player);
                    killer.RpcMurderPlayerV2(killer);
                }, 0.1f, "CardSlasher.Counter", true);
                EndEffect(quick: false);
                NotifyState();
                return false;
        }
        return true;
    }

    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        if (effect is SlashCard.FakeDeath or SlashCard.Counter) return false;
        if (effect != SlashCard.Invisible || OptionInvisibleSmoke.GetBool()) return true;
        // モヤなしの透明化はベントの動きで見えてしまうので、入れない。出入りの動きの後に隠し直す
        foreach (var delay in new[] { 0.6f, 1.3f }) _ = new LateTask(veil.Refresh, delay, "CardSlasher.HideAgain", true);
        return false;
    }

    public bool? CheckKillFlash(MurderInfo info) => effect == SlashCard.Seeing;

    public override bool CancelReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target, ref DontReportreson reason)
    {
        if (effect == SlashCard.ButtonBreak && target == null)
        {
            reason = DontReportreson.CantUseButton;
            return true;
        }
        if (effect != SlashCard.FakeDeath || !Is(reporter)) return false;
        reason = DontReportreson.Other;
        return true;
    }

    // ===== 仮死 =====
    // 本人の画面でだけ幽霊にする(壁を抜けられる)。ほかの人からは見えない。ゲームの人数の上では生きたまま
    void BecomeGhost()
    {
        veil.Hide(false);
        // ホスト自身を死んだ扱いにすると全員に伝わってしまうので、壁だけ抜けられるようにする
        if (Player.AmOwner) Player.Collider.enabled = false;
        else SetSelfRole(RoleTypes.ImpostorGhost);
    }

    void ReturnFromGhost()
    {
        if (Player == null || Player.Data == null) return;
        var here = (Vector2)Player.transform.position;
        // 壁の中や外で終わると動けなくなるので、部屋の中でなければ使った場所に戻す
        if (Player.AmOwner) Player.Collider.enabled = true;
        else SetSelfRole(BaseRole);
        if (here.GetPlainShipRoom() == null) Player.RpcSnapToForced(effectSpot, SendOption.Reliable);
        veil.Show(false);
        if (Player.AmOwner) ResetAbilityLater();
    }

    // ===== ダークネス =====
    // 近くにいる人の視野を狭くする。効果の間、自分が動くと範囲も一緒に動く
    void TickDarkness()
    {
        if (Time.time < darkCheckAt) return;
        darkCheckAt = Time.time + 0.5f;
        var pos = Player.GetTruePosition();
        SetDarkened(PlayerCatch.AllAlivePlayerControls
            .Where(p => p != null && !Is(p) && (!Player.IsTeammate(p) || SuddenDeathMode.NowSuddenDeathMode))
            .Where(p => Vector2.Distance(pos, p.GetTruePosition()) <= OptionDarknessRange.GetFloat())
            .Select(p => p.PlayerId).ToHashSet());
    }
    void SetDarkened(HashSet<byte> now)
    {
        var changed = darkened.Except(now).Concat(now.Except(darkened)).ToArray();
        darkened.Clear();
        darkened.UnionWith(now);
        foreach (var id in changed) PlayerCatch.GetPlayerById(id)?.MarkDirtySettings();
    }

    /// <summary>PlayerGameOptionsSender から。ダークネスで視野を狭くする</summary>
    internal static void ApplyDarkness(PlayerControl player, IGameOptions opt)
    {
        foreach (var role in CustomRoleManager.AllActiveRoles.Values)
        {
            if (role is not CardSlasher slasher || !slasher.darkened.Contains(player.PlayerId)) continue;
            var factor = OptionDarknessVision.GetInt() / 100f;
            opt.SetFloat(FloatOptionNames.CrewLightMod, opt.GetFloat(FloatOptionNames.CrewLightMod) * factor);
            opt.SetFloat(FloatOptionNames.ImpostorLightMod, opt.GetFloat(FloatOptionNames.ImpostorLightMod) * factor);
        }
    }

    /// <summary>PlayerGameOptionsSender から。ヴァイプを使う間だけ、死体が溶ける時間を変える</summary>
    internal static float DissolveTime(float normal)
    {
        foreach (var role in CustomRoleManager.AllActiveRoles.Values)
            if (role is CardSlasher slasher && (slasher.effect == SlashCard.Vipe || Time.time < slasher.dissolveUntil))
                return Mathf.Max(0.1f, OptionVipeTime.GetFloat());
        return normal;
    }

    // ===== 足の速さ =====
    float CurrentSpeed => Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var now) ? now : Main.NormalOptions.PlayerSpeedMod;
    void SetSpeed(float speed)
    {
        savedSpeed = CurrentSpeed;
        forcedSpeed = speed;
        Main.AllPlayerSpeed[Player.PlayerId] = speed;
        Player.SyncSettings();
    }
    void RestoreSpeed()
    {
        if (savedSpeed < 0f) return;
        // 効果の間にほかの役職が速さを変えていたら、そちらを優先する
        if (Mathf.Abs(CurrentSpeed - forcedSpeed) < 0.0001f)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed;
            Player.MarkDirtySettings();
        }
        savedSpeed = forcedSpeed = -1f;
    }

    // ===== 会議 =====
    void ClearForMeeting()
    {
        if (AmongUsClient.Instance?.AmHost != true) return;
        if (!SlashCards.UntilNextKill(effect)) EndEffect(quick: true);
        veil.Show(false);
        decoy?.Despawn();
        decoy = null;
        hand.Clear();
        dealt = cardsReady = false;
        cardTimer = shapeCooldown = CardCooldown;
        SendRPC();
    }
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => ClearForMeeting();
    public override void OnStartMeeting() => ClearForMeeting();

    // ===== 表示 =====
    public override bool NotifyRolesCheckOtherName => true;

    void NotifyState()
    {
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    void SendRPC()
    {
        if (!context.IsCurrent) return;
        using var sender = CreateSender();
        sender.Writer.Write((byte)effect);
        sender.Writer.Write((short)shownSeconds);
        sender.Writer.Write((byte)shield);
        sender.Writer.Write(cardsReady);
        sender.Writer.Write((byte)hand.Count);
        foreach (var (id, card) in hand.Slots)
        {
            sender.Writer.Write(id);
            sender.Writer.Write((byte)card);
        }
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        effect = (SlashCard)reader.ReadByte();
        shownSeconds = reader.ReadInt16();
        shield = reader.ReadByte();
        cardsReady = reader.ReadBoolean();
        hand.Clear();
        for (int i = reader.ReadByte(); i > 0; i--)
        {
            var id = reader.ReadByte();
            hand.Set(id, (SlashCard)reader.ReadByte());
        }
    }

    static string CardName(SlashCard card) => GetString(SlashCards.NameKey(card));

    // 並んでいる人の名前の下に、カードの名前を出す
    public override string GetSuffix(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || Is(seen) || !cardsReady || !Player.IsAlive()) return "";
        // MOD を入れた本人には、シェイプ画面を開いている間だけ出す(マップの上の名前に出し続けない)
        if (Player.AmOwner && Minigame.Instance?.TryCast<ShapeshifterMinigame>() == null) return "";
        var card = hand.At(seen.PlayerId);
        return card == SlashCard.None ? "" : $"<size=1.5><#ffd84d>【{CardName(card)}】</color></size>";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive()) return "";
        var text = "";
        if (effect != SlashCard.None)
        {
            text = CardName(effect);
            if (SlashCards.UntilNextKill(effect)) text += $" {GetString("CardSlasherNextKill")}";
            else if (shownSeconds >= 0) text += $" {shownSeconds}s";
            if (effect == SlashCard.Shield) text += $" ×{shield}";
        }
        if (cardsReady && hand.Count > 0)
            text += (text == "" ? "" : "｜") + $"<#ffd84d>{string.Join(" / ", hand.Slots.Values.Select(CardName))}</color>";
        return text == "" ? "" : Utils.ColorString(RoleInfo.RoleColor, text);
    }

    // カウントダウン: 波動砲(HadouHo)のチャージと同じ文字を、ほかの全員に見せる
    string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seen != seer || isForMeeting || effect != SlashCard.Countdown || Is(seer) || shownSeconds < 0 || !Player.IsAlive()) return "";
        return $"\n<size=100%><color=#ff0000>チャージ中... {shownSeconds}s</color></size>";
    }
}
