using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Madmate;

namespace TownOfHost.Roles.Impostor;

// 餅つき職人: ワンクリックボタンで、近くの人に餅を食べさせる
// ・次の会議の間、その人はのどに餅がつまって、投票が数えられず、チャットも送れない
// ・同じ人に決められた数だけ食べさせると、その場で死ぬ
// ・MODの無い人のふつうのチャットは、本体が直接みんなに送るので止められない。「会議のコマンドを他の人に見せない」がONの間だけ止められる
public sealed class MochiMaker : NewYearRole, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(MochiMaker),
            player => new MochiMaker(player),
            CustomRoles.MochiMaker,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            1004400,
            SetupOptionItem,
            "mochi",
            OptionSort: (0, -33),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );
    public MochiMaker(PlayerControl player) : base(RoleInfo, player) { }

    static OptionItem OptionCooldown, OptionVote, OptionChat, OptionDeadly;
    enum OptionName { MochiMakerVote, MochiMakerChat, MochiMakerDeadly }
    static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.Cooldown, new(0f, 180f, 0.5f), 25f, false).SetValueFormat(OptionFormat.Seconds);
        OptionVote = BooleanOptionItem.Create(RoleInfo, 11, OptionName.MochiMakerVote, true, false);
        OptionChat = BooleanOptionItem.Create(RoleInfo, 12, OptionName.MochiMakerChat, true, false);
        OptionDeadly = IntegerOptionItem.Create(RoleInfo, 13, OptionName.MochiMakerDeadly, new(0, 5, 1), 2, false).SetZeroNotation(OptionZeroNotation.Off).SetValueFormat(OptionFormat.Times);
    }

    const string Title = "#c9a26b";
    readonly Dictionary<byte, int> eaten = new();
    readonly HashSet<byte> waiting = new(); // 次の会議でつまる人
    readonly HashSet<byte> stuffed = new(); // 今の会議でつまっている人

    static bool IsStuffed(byte id)
        => GameStates.IsMeeting && CustomRoleManager.AllActiveRoles.Values.Any(role => role is MochiMaker maker && maker.stuffed.Contains(id));
    /// <summary>投票が数えられない人か</summary>
    internal static bool BlocksVote(byte id) => OptionVote?.GetBool() == true && IsStuffed(id);
    /// <summary>チャットを送れない人か</summary>
    internal static bool BlocksChat(byte id) => OptionChat?.GetBool() == true && IsStuffed(id);

    /// <summary>自分で打った文を止める (MODを入れた人の手元)。true ならどこにも送らせない</summary>
    internal static bool StopsTyping(ChatController chat)
    {
        if (chat == null || PlayerControl.LocalPlayer == null || !BlocksChat(PlayerControl.LocalPlayer.PlayerId) || !PlayerControl.LocalPlayer.IsAlive()) return false;
        bool quick = chat.quickChatField != null && chat.quickChatField.Visible;
        var area = chat.freeChatField?.textArea;
        if (!quick && (area == null || !NewYearRules.IsTalk(area.text))) return false;
        if (!quick) area.Clear(); // 先に消す。ほかの送信処理が続けて動いても、何も送られない
        chat.AddChatWarning(GetString("MochiMakerNoChat"));
        return true;
    }
    /// <summary>届いた文を止めるか (ホスト)。もう全員に見えている文は止めない</summary>
    internal static bool StopsReceived(PlayerControl player, string text)
        => player != null && BlocksChat(player.PlayerId) && player.IsAlive() && NewYearRules.IsTalk(text)
            && (text.TrimStart().StartsWith('/') || ChatShield.HidingInMeeting);

    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override string GetAbilityButtonText() => GetString("MochiMakerButton");

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!context.CanAct) return;
        var target = Player.GetKillTarget(true);
        if (target == null || !target.IsAlive() || target.GetCustomRole().IsImpostor()) return;
        if (target.GetRoleClass() is Madpsycho psycho && psycho.TryPsycho(Player, 1)) return;
        ResetCooldown = true;
        var id = target.PlayerId;
        eaten[id] = eaten.GetValueOrDefault(id) + 1;
        waiting.Add(id);
        SyncState();
        if (OptionDeadly.GetInt() == 0 || eaten[id] < OptionDeadly.GetInt()) return;
        AdjustKillCooldown = false;
        CustomRoleManager.OnCheckMurder(Player, target, target, target, true, false, deathReason: CustomDeathReason.Mochi);
        _ = new LateTask(() => { if (context.CanAct) Player.SetKillCooldown(); }, Main.LagTime, "MochiMaker.Kill", true);
    }

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        stuffed.Clear();
        foreach (var id in waiting)
            if (PlayerCatch.GetPlayerById(id) is { } player && Present(player) && player.IsAlive()) stuffed.Add(id);
        waiting.Clear();
        SyncState();
        foreach (var id in stuffed.ToArray())
            _ = new LateTask(() =>
            {
                var player = PlayerCatch.GetPlayerById(id);
                if (!Talking || !Present(player) || !player.IsAlive()) return;
                var text = GetString("MochiMakerStuffed");
                if (OptionVote.GetBool()) text += "\n" + GetString("MochiMakerNoVote");
                if (OptionChat.GetBool() && (player.AmOwner || player.IsModClient() || ChatShield.HidingInMeeting)) text += "\n" + GetString("MochiMakerNoChat");
                Utils.SendMessage(text, id, $"<color={Title}>{GetString("MochiMakerTitle")}</color>");
            }, 3f, "MochiMaker.Stuffed", true);
    }
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || stuffed.Count == 0) return;
        stuffed.Clear();
        SyncState();
    }

    protected override void WriteState(MessageWriter writer)
    {
        writer.WritePacked(eaten.Count);
        foreach (var (id, count) in eaten) { writer.Write(id); writer.WritePacked(count); }
        writer.WritePacked(stuffed.Count);
        foreach (var id in stuffed) writer.Write(id);
    }
    protected override void ReadState(MessageReader reader)
    {
        eaten.Clear();
        for (int left = reader.ReadPackedInt32(); left > 0; left--) { var id = reader.ReadByte(); eaten[id] = reader.ReadPackedInt32(); }
        stuffed.Clear();
        for (int left = reader.ReadPackedInt32(); left > 0; left--) stuffed.Add(reader.ReadByte());
    }

    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        return Is(seer) && seen.IsAlive() && eaten.TryGetValue(seen.PlayerId, out var count) ? $"<color={Title}>餅{count}</color>" : "";
    }
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!Is(seer) || seen.PlayerId != seer.PlayerId || isForMeeting || !Player.IsAlive()) return "";
        var text = GetString("MochiMakerHint");
        return isForHud ? text : $"<size=50%>{text}</size>";
    }
}
