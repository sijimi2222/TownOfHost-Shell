using AmongUs.GameOptions;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Madmate;

namespace TownOfHost.Roles.Impostor;

// イビル福袋屋: ワンクリックボタンで、近くの人に福袋を渡す。ふつうにキルもできる
// ・福袋はキルするごとに増える。中身は外れと大外れ (爆発) が多い
public sealed class EvilFukubukuro : LuckyBagRole, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(EvilFukubukuro),
            player => new EvilFukubukuro(player),
            CustomRoles.EvilFukubukuro,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1004300,
            SetupOptionItem,
            "efuku",
            OptionSort: (0, -32),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );
    public EvilFukubukuro(PlayerControl player) : base(RoleInfo, player) => bagCount = OptionInitial.GetInt();

    static OptionItem OptionInitial, OptionPerKill, OptionCooldown, OptionCountBomb, OptionGood, OptionBad, OptionBomb;
    enum OptionName { FukubukuroInitial, FukubukuroPerKill, FukubukuroCountBomb, FukubukuroGood, FukubukuroBad, FukubukuroBomb }
    static void SetupOptionItem()
    {
        OptionInitial = IntegerOptionItem.Create(RoleInfo, 10, OptionName.FukubukuroInitial, new(0, 15, 1), 1, false).SetValueFormat(OptionFormat.Times);
        OptionPerKill = IntegerOptionItem.Create(RoleInfo, 11, OptionName.FukubukuroPerKill, new(0, 15, 1), 1, false).SetValueFormat(OptionFormat.Times);
        OptionCountBomb = BooleanOptionItem.Create(RoleInfo, 12, OptionName.FukubukuroCountBomb, false, false);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 13, GeneralOption.Cooldown, new(0f, 180f, 0.5f), 20f, false).SetValueFormat(OptionFormat.Seconds);
        OptionGood = IntegerOptionItem.Create(RoleInfo, 14, OptionName.FukubukuroGood, new(0, 100, 5), 20, false).SetValueFormat(OptionFormat.Percent);
        OptionBad = IntegerOptionItem.Create(RoleInfo, 15, OptionName.FukubukuroBad, new(0, 100, 5), 50, false).SetValueFormat(OptionFormat.Percent);
        OptionBomb = IntegerOptionItem.Create(RoleInfo, 16, OptionName.FukubukuroBomb, new(0, 100, 5), 30, false).SetValueFormat(OptionFormat.Percent);
    }

    internal override LuckyBagResult Draw()
    {
        int good = OptionGood.GetInt(), bad = OptionBad.GetInt(), bomb = OptionBomb.GetInt();
        return LuckyBagRules.Draw(IRandom.Instance.Next(System.Math.Max(1, LuckyBagRules.Total(good, bad, bomb))), 0, good, bad, bomb);
    }

    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override bool CanUseAbilityButton() => Player.IsAlive() && bagCount > 0;
    public override string GetAbilityButtonText() => GetString("FukubukuroButton");

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!context.CanAct || bagCount <= 0) return;
        var target = Player.GetKillTarget(true);
        if (target == null || !target.IsAlive() || target.GetCustomRole().IsImpostor()) return;
        if (target.GetRoleClass() is Madpsycho psycho && psycho.TryPsycho(Player, 1)) return;
        ResetCooldown = GiveTo(target);
    }

    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (!info.IsSuicide && !info.IsFakeSuicide) AddByKill();
    }
    internal override void BagKilled()
    {
        if (OptionCountBomb.GetBool() && Player != null && Player.IsAlive()) AddByKill();
    }
    void AddByKill()
    {
        if (!context.IsCurrent || OptionPerKill.GetInt() == 0) return;
        bagCount += OptionPerKill.GetInt();
        SyncState();
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!Is(seer) || seen.PlayerId != seer.PlayerId || isForMeeting || !Player.IsAlive() || bagCount <= 0) return "";
        var text = GetString("FukubukuroEvilHint");
        return isForHud ? text : $"<size=50%>{text}</size>";
    }
}
