using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// 除夜の鐘つき: キルするたびに、全員の画面に「ゴーン…（○回目）」と出る
// ・決められた回数だけ鳴らすと、そのあとのキルクールが短くなる
public sealed class JoyaBell : NewYearRole, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(JoyaBell),
            player => new JoyaBell(player),
            CustomRoles.JoyaBell,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            1004500,
            SetupOptionItem,
            "joya",
            OptionSort: (0, -34),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );
    public JoyaBell(PlayerControl player) : base(RoleInfo, player) { }

    static OptionItem OptionNeed, OptionFast;
    enum OptionName { JoyaBellNeed, JoyaBellFast }
    static void SetupOptionItem()
    {
        OptionNeed = IntegerOptionItem.Create(RoleInfo, 10, OptionName.JoyaBellNeed, new(1, 14, 1), 3, false).SetValueFormat(OptionFormat.Times);
        OptionFast = FloatOptionItem.Create(RoleInfo, 11, OptionName.JoyaBellFast, new(0f, 180f, 0.5f), 10f, false).SetValueFormat(OptionFormat.Seconds);
    }

    const string Gold = "#e0b341";
    int rings;
    bool Awake => rings >= OptionNeed.GetInt();
    public float CalculateKillCooldown() => Awake ? OptionFast.GetFloat() : RoleKillCooldownOption.Resolve(this, Options.DefaultKillCooldown);

    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (!context.IsCurrent || info.IsSuicide || info.IsFakeSuicide) return;
        rings++;
        SyncState();
        Notify(Everyone, string.Format(GetString("JoyaBellRing"), rings), Gold, 5f);
        // 短くなる最初のキルだけは、もう前の長さでクールが始まっているので付け直す
        if (rings == OptionNeed.GetInt())
            _ = new LateTask(() => { if (context.CanAct) Player.SetKillCooldown(Mathf.Max(0.1f, OptionFast.GetFloat())); }, 0.3f, "JoyaBell.Fast", true);
    }

    protected override void WriteState(MessageWriter writer) => writer.WritePacked(rings);
    protected override void ReadState(MessageReader reader) => rings = reader.ReadPackedInt32();

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => $"<color={(Awake ? Gold : "#888888")}>({rings}/{OptionNeed.GetInt()})</color>";
}
