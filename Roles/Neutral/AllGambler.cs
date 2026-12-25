using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.AddOns.Common;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Neutral;

// オールギャンブラー(Shellオリジナル): 毎ターン、能力値がすべて1〜100のサイコロで決まるキル役の第三陣営
// ・会議が始まった時に次のターンの分を振り、結果を本人にだけ送る。最初のターンは試合開始時に振り、名前の下にだけ出す
// ・攻撃率を外す・攻撃力が0の時は、相手の能力やガードを使わせずにキルだけ失敗する
// ・防御力はシールドの枚数。防御率の判定に成功した時だけ1枚使って防ぐ(強さ1のガードなので、攻撃力2以上には破られる)
// ・大きさは参加者の画面へ送る方法がゲームに無いので、出目を見せるだけ
public sealed class AllGambler : RoleBase, ILNKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(AllGambler),
            player => new AllGambler(player),
            CustomRoles.AllGambler,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Neutral,
            1003700,
            SetupOptionItem,
            "agb",
            "#e0a526",
            (0, -27),
            true,
            introSound: () => GetIntroSound(RoleTypes.Impostor),
            countType: CountTypes.AllGambler,
            assignInfo: new RoleAssignInfo(CustomRoles.AllGambler, CustomRoleTypes.Neutral)
            {
                AssignCountRule = new(1, 1, 1)
            },
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public AllGambler(PlayerControl player) : base(RoleInfo, player, () => HasTask.False)
    {
        context = new RoleAbilityContext(this);
        originalColor = player.Data.DefaultOutfit.ColorId;
    }

    // ニュートラルの役ごとに並ぶほかの設定(シェリフなど)で使う番号。連番に混ぜると、後ろの設定の保存値がずれる
    internal const int SheriffOptionId = 1003790;
    internal const int SwitchSheriffOptionId = 1003791;
    // 1003792 はオボロス(Obolus.cs)で使う
    internal const int FactionOptionId = 1003793;

    // ===== 設定 =====
    static OptionItem OptionAttackMin, OptionAttackMax, OptionDefenseMin, OptionDefenseMax, OptionCooldownMin, OptionCooldownMax,
        OptionVisionMin, OptionVisionMax, OptionSpeedMin, OptionSpeedMax, OptionCanVent, OptionCanSabotage;
    static readonly Dictionary<GambleCount, OptionItem> CountOptions = new();
    static readonly Dictionary<CustomRoleTypes, OptionItem> RoleOptions = new();
    enum OptionName
    {
        AllGamblerAttackMin, AllGamblerAttackMax, AllGamblerDefenseMin, AllGamblerDefenseMax,
        AllGamblerCooldownMin, AllGamblerCooldownMax, AllGamblerVisionMin, AllGamblerVisionMax,
        AllGamblerSpeedMin, AllGamblerSpeedMax,
        AllGamblerKnowCrewmateCount, AllGamblerKnowImpostorCount, AllGamblerKnowNeutralCount,
        AllGamblerKnowMadmateCount, AllGamblerKnowKillerCount, AllGamblerKnowHijackerCount,
        AllGamblerKnowImpostorRoles, AllGamblerKnowCrewmateRoles, AllGamblerKnowMadmateRoles, AllGamblerKnowNeutralRoles,
    }

    static void SetupOptionItem()
    {
        CountOptions.Clear();
        RoleOptions.Clear();
        SoloWinOption.Create(RoleInfo, 9, defo: 0);
        OptionAttackMin = Whole(10, OptionName.AllGamblerAttackMin, 0);
        OptionAttackMax = Whole(11, OptionName.AllGamblerAttackMax, 10);
        OptionDefenseMin = Whole(12, OptionName.AllGamblerDefenseMin, 0);
        OptionDefenseMax = Whole(13, OptionName.AllGamblerDefenseMax, 10);
        OptionCooldownMin = Decimal(14, OptionName.AllGamblerCooldownMin, new(0f, 180f, 0.25f), 0f, OptionFormat.Seconds);
        OptionCooldownMax = Decimal(15, OptionName.AllGamblerCooldownMax, new(0f, 180f, 0.25f), 180f, OptionFormat.Seconds);
        OptionVisionMin = Decimal(16, OptionName.AllGamblerVisionMin, new(0f, 10f, 0.05f), 0f, OptionFormat.Multiplier);
        OptionVisionMax = Decimal(17, OptionName.AllGamblerVisionMax, new(0f, 10f, 0.05f), 5f, OptionFormat.Multiplier);
        OptionSpeedMin = Decimal(18, OptionName.AllGamblerSpeedMin, new(0.25f, 5f, 0.25f), 0.5f, OptionFormat.Multiplier);
        OptionSpeedMax = Decimal(19, OptionName.AllGamblerSpeedMax, new(0.25f, 5f, 0.25f), 2.5f, OptionFormat.Multiplier);
        CountOptions[GambleCount.Crewmate] = Whole(20, OptionName.AllGamblerKnowCrewmateCount, 50);
        CountOptions[GambleCount.Impostor] = Whole(21, OptionName.AllGamblerKnowImpostorCount, 50);
        CountOptions[GambleCount.Neutral] = Whole(22, OptionName.AllGamblerKnowNeutralCount, 50);
        CountOptions[GambleCount.Madmate] = Whole(23, OptionName.AllGamblerKnowMadmateCount, 50);
        CountOptions[GambleCount.Killer] = Whole(24, OptionName.AllGamblerKnowKillerCount, 50);
        CountOptions[GambleCount.Hijacker] = Whole(25, OptionName.AllGamblerKnowHijackerCount, 50);
        RoleOptions[CustomRoleTypes.Impostor] = Whole(26, OptionName.AllGamblerKnowImpostorRoles, 50);
        RoleOptions[CustomRoleTypes.Crewmate] = Whole(27, OptionName.AllGamblerKnowCrewmateRoles, 50);
        RoleOptions[CustomRoleTypes.Madmate] = Whole(28, OptionName.AllGamblerKnowMadmateRoles, 50);
        RoleOptions[CustomRoleTypes.Neutral] = Whole(29, OptionName.AllGamblerKnowNeutralRoles, 50);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 30, GeneralOption.CanVent, true, false);
        OptionCanSabotage = BooleanOptionItem.Create(RoleInfo, 31, GeneralOption.CanUseSabotage, false, false);
    }
    static OptionItem Whole(int id, OptionName name, int value)
        => IntegerOptionItem.Create(RoleInfo, id, name, new(0, 100, 1), value, false);
    static OptionItem Decimal(int id, OptionName name, FloatValueRule rule, float value, OptionFormat format)
        => FloatOptionItem.Create(RoleInfo, id, name, rule, value, false).SetValueFormat(format);

    // ===== 状態 =====
    static readonly GambleCount[] CountKinds = System.Enum.GetValues<GambleCount>();
    const byte Unknown = byte.MaxValue;
    readonly RoleAbilityContext context;
    readonly GambleDice dice = new();
    // ターンの初めの生存人数。知識が足りない種類は Unknown
    readonly byte[] counts = Enumerable.Repeat(Unknown, CountKinds.Length).ToArray();
    readonly int originalColor;
    int shields;
    bool shining;
    bool missed;       // 直前の攻撃を外した
    float colorTimer;
    int shownColor = -1;

    static int Random(int max) => IRandom.Instance.Next(max);

    int Attack => (int)dice.Value(GambleStat.Attack, OptionAttackMin.GetInt(), OptionAttackMax.GetInt(), 1f);
    int Defense => (int)dice.Value(GambleStat.Defense, OptionDefenseMin.GetInt(), OptionDefenseMax.GetInt(), 1f);
    float Cooldown => dice.Value(GambleStat.KillSpeed, OptionCooldownMin.GetFloat(), OptionCooldownMax.GetFloat(), 0.25f, lowIsGood: true);
    float Vision => dice.Value(GambleStat.Vision, OptionVisionMin.GetFloat(), OptionVisionMax.GetFloat(), 0.05f);
    float Speed => dice.Value(GambleStat.Speed, OptionSpeedMin.GetFloat(), OptionSpeedMax.GetFloat(), 0.05f);

    public float CalculateKillCooldown() => dice.Rolled ? Mathf.Max(0.1f, Cooldown) : Options.DefaultKillCooldown;
    public bool CanUseSabotageButton() => OptionCanSabotage.GetBool();
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public override bool OnInvokeSabotage(SystemTypes systemType) => OptionCanSabotage.GetBool();
    public override void ApplyGameOptions(IGameOptions opt)
    {
        if (!dice.Rolled) return;
        opt.SetFloat(FloatOptionNames.CrewLightMod, Vision);
        opt.SetFloat(FloatOptionNames.ImpostorLightMod, Vision);
    }
    /// <summary>移動速度。足止めなどの倍率を残すため、普段の速さとの比で掛ける</summary>
    internal static void ApplySpeed(PlayerControl player, ref float speed)
    {
        if (player.GetRoleClass() is not AllGambler gambler || !gambler.dice.Rolled || !player.IsAlive() || !Amnesia.CheckAbility(player)) return;
        var normal = Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);
        if (normal > 0f) speed *= gambler.Speed / normal;
    }

    // ===== サイコロ =====
    public override void Add()
    {
        if (AmongUsClient.Instance.AmHost) Roll();
    }
    void Roll()
    {
        dice.Roll(Random);
        shields = Defense;
        shining = dice.Succeeds(GambleStat.App, Random);
        missed = false;
        Logger.Info($"{Player?.Data?.GetLogPlayerName()} {string.Join(" ", GambleDice.Stats.Select(s => $"{s}:{dice[s]}"))} 輝く:{shining}", nameof(AllGambler));
    }
    public override void StartGameTasks() => BeginTurn();
    // 試合の途中でこの役になった時
    public override void ChengeRoleAdd()
    {
        if (AmongUsClient.Instance.AmHost) _ = new LateTask(BeginTurn, 0.5f, "AllGambler.Changed", true);
    }
    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        Roll();
        System.Array.Fill(counts, Unknown);
        // 最初から会議になる設定の時は AfterMeetingTasks が呼ばれないので、ここでも反映しておく
        Player.ResetKillCooldown();
        Player.MarkDirtySettings();
        SendRPC();
        _ = new LateTask(() =>
        {
            if (!context.IsCurrent || !Player.IsAlive() || !GameStates.IsMeeting) return;
            var title = UtilsRoleText.GetRoleColorAndtext(CustomRoles.AllGambler);
            Utils.SendMessage(ResultText(), Player.PlayerId, title);
            Utils.SendMessage(KnowledgeText(), Player.PlayerId, title);
        }, 3f, "AllGambler.Result", true);
    }
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        Player.ResetKillCooldown();
        // 追放された人を数えないよう、少し待ってから人数を数える
        _ = new LateTask(BeginTurn, 1f, "AllGambler.Turn", true);
    }
    void BeginTurn()
    {
        if (!context.IsCurrent || !Player.IsAlive()) return;
        foreach (var kind in CountKinds)
            counts[(int)kind] = dice.Knows(CountOptions[kind].GetInt()) ? (byte)Living().Count(pc => Belongs(pc, kind)) : Unknown;
        Player.MarkDirtySettings();
        NotifyState();
    }

    // ===== 知識 =====
    static IEnumerable<PlayerControl> Living() => PlayerCatch.AllAlivePlayerControls.Where(pc => !pc.Is(CustomRoles.GM));
    static bool Belongs(PlayerControl pc, GambleCount kind) => kind switch
    {
        GambleCount.Crewmate => pc.Is(CustomRoleTypes.Crewmate),
        GambleCount.Impostor => pc.Is(CustomRoleTypes.Impostor),
        GambleCount.Neutral => pc.Is(CustomRoleTypes.Neutral),
        GambleCount.Madmate => pc.Is(CustomRoleTypes.Madmate),
        GambleCount.Killer => IsKillingSide(pc),
        // 乗っ取り役: キル役以外で、自分の条件を満たすと勝利を横取りできるニュートラル
        GambleCount.Hijacker => pc.Is(CustomRoleTypes.Neutral) && !IsKillingSide(pc) && SoloWinOption.AllData.ContainsKey(pc.GetCustomRole()),
        _ => false,
    };
    static bool IsKillingSide(PlayerControl pc) => pc.Is(CustomRoleTypes.Impostor) || pc.IsNeutralKiller()
        || (pc.Is(CustomRoleTypes.Neutral) && pc.GetRoleClass() is IKiller { IsKiller: true });

    // ===== キル =====
    /// <summary>攻撃力と攻撃率を反映する。相手の能力やガードより先に呼ぶ</summary>
    /// <returns>false: 攻撃は失敗した</returns>
    internal bool TryAttack(MurderInfo info)
    {
        if (!dice.Rolled || info.IsSuicide) return true;
        // パワフルなどで上がっている分は足す
        info.KillPower = Attack + info.KillPower - 1;
        missed = info.KillPower <= 0 || !dice.Succeeds(GambleStat.HitRate, Random);
        Logger.Info($"攻撃力{info.KillPower} 攻撃率{dice[GambleStat.HitRate]}% => {(missed ? "失敗" : "成功")}", nameof(AllGambler));
        if (missed) Player.SetKillCooldown(target: info.AttemptTarget);
        NotifyState();
        return !missed;
    }

    public override bool OnCheckMurderAsTarget(MurderInfo info)
    {
        if (info.IsSuicide || !info.DoKill || !info.CanKill || shields <= 0 || info.KillPower > 1) return true;
        if (!dice.Succeeds(GambleStat.GuardRate, Random)) return true;
        info.GuardPower = 1;
        shields--;
        Logger.Info($"シールドで防いだ 残り{shields}枚", nameof(AllGambler));
        NotifyState();
        return true;
    }

    /// <summary>聞き耳: 誰かがキルされる時、出目の確率で音と場所が分かる(サイキックと同じ仕組み)</summary>
    internal static void HearDeath(PlayerControl killer, PlayerControl target)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (var gambler in CustomRoleManager.AllActiveRoles.Values.OfType<AllGambler>().ToArray())
        {
            var me = gambler.Player;
            if (me == null || !me.IsAlive() || me == killer || me == target || !gambler.dice.Rolled || !Amnesia.CheckAbility(me)) continue;
            if (!gambler.dice.Succeeds(GambleStat.Hearing, Random)) continue;
            if (me == PlayerControl.LocalPlayer) target.StartCoroutine(target.CoSetRole(RoleTypes.Noisemaker, true));
            else target.RpcSetRoleDesync(RoleTypes.Noisemaker, me.GetClientId());
            target.SyncSettings();
        }
    }

    // ===== 輝く(APP) =====
    static readonly byte[] ShineColors = { 8, 1, 10, 2, 11, 14, 5, 4, 17, 0, 3, 13, 7, 15, 6, 12, 9, 16 }; // ウルトラスターと同じ順
    const float ShineInterval = 0.7f;
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!shining || !context.CanAct || GameStates.ExiledAnimate || !MyState.HasSpawned || Camouflage.IsCamouflage) return;
        colorTimer -= Time.fixedDeltaTime;
        if (colorTimer > 0f) return;
        colorTimer = ShineInterval;
        shownColor = (shownColor + 1) % ShineColors.Length;
        player.RpcSetColor(ShineColors[shownColor]);
    }
    void StopShining()
    {
        if (shownColor < 0) return;
        shownColor = -1;
        colorTimer = 0f;
        Player.RpcSetColor((byte)originalColor);
    }
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => StopShining();
    public override void OnMurderPlayerAsTarget(MurderInfo info) => StopShining();
    public override void OnDestroy()
    {
        if (AmongUsClient.Instance?.AmHost != true || Player == null || Player.Data == null || !GameStates.InGame) return;
        StopShining();
    }

    // ===== 表示 =====
    static string Number(float value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    static string CountName(GambleCount kind) => GetString($"AllGamblerCount{kind}");

    string ResultText() => string.Format(GetString("AllGamblerResult"), GambleDice.Stats.Select(s => (object)dice[s]).ToArray())
        + "\n" + string.Format(GetString("AllGamblerNext"), Attack, dice[GambleStat.HitRate], Number(Cooldown), shields,
            dice[GambleStat.GuardRate], Number(Speed), Number(Vision), dice[GambleStat.Hearing])
        + (shining ? "\n" + GetString("AllGamblerShining") : "");

    string KnowledgeText()
    {
        var living = Living().ToArray();
        var lines = new List<string>();
        foreach (var kind in CountKinds)
            if (dice.Knows(CountOptions[kind].GetInt()))
                lines.Add(string.Format(GetString("AllGamblerCountLine"), CountName(kind), living.Count(pc => Belongs(pc, kind))));
        foreach (var (type, option) in RoleOptions)
        {
            if (!dice.Knows(option.GetInt())) continue;
            // 誰がその役かは分からないよう、役の番号順に並べる
            var roles = living.Where(pc => pc.Is(type)).GroupBy(pc => pc.GetCustomRole()).OrderBy(group => (int)group.Key)
                .Select(group => UtilsRoleText.GetRoleName(group.Key) + (group.Count() > 1 ? $"×{group.Count()}" : "")).ToArray();
            lines.Add(string.Format(GetString("AllGamblerRolesLine"), GetString($"AllGamblerCount{type}"),
                roles.Length == 0 ? GetString("AllGamblerNobody") : string.Join(GetString("AllGamblerSeparator"), roles)));
        }
        if (lines.Count == 0) lines.Add(GetString("AllGamblerKnowNothing"));
        return GetString("AllGamblerKnowledge") + "\n" + string.Join("\n", lines);
    }

    void NotifyState()
    {
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }
    void SendRPC()
    {
        if (!context.IsCurrent) return;
        using var sender = CreateSender();
        foreach (var stat in GambleDice.Stats) sender.Writer.Write((byte)dice[stat]);
        sender.Writer.Write((byte)shields);
        sender.Writer.Write(shining);
        sender.Writer.Write(missed);
        foreach (var count in counts) sender.Writer.Write(count);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        foreach (var stat in GambleDice.Stats) dice[stat] = reader.ReadByte();
        shields = reader.ReadByte();
        shining = reader.ReadBoolean();
        missed = reader.ReadBoolean();
        for (var i = 0; i < counts.Length; i++) counts[i] = reader.ReadByte();
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive() || !dice.Rolled) return "";
        var text = string.Format(GetString("AllGamblerStatus"), Attack, dice[GambleStat.HitRate], shields, dice[GambleStat.GuardRate],
            Number(Cooldown), Number(Speed), Number(Vision), dice[GambleStat.Hearing]);
        var known = CountKinds.Where(kind => counts[(int)kind] != Unknown).Select(kind => $"{CountName(kind)}{counts[(int)kind]}").ToArray();
        if (known.Length > 0) text += "\n" + string.Join(" ", known);
        if (missed) text += "\n" + GetString("AllGamblerMissed");
        return $"<size={(isForHud ? "70%" : "50%")}><{RoleInfo.RoleColorCode}>{text}</color></size>";
    }
}
