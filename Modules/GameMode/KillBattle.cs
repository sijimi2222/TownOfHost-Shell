using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TownOfHost.Attributes;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.GameMode;
using UnityEngine;
using static TownOfHost.Translator;

namespace TownOfHost;

// キルバトル: 全員がキルできる。時間切れの時にキルがいちばん多い人 (チーム) か、最後まで残った人 (チーム) が勝つ。
// ホストモードでもクライアントモードでも遊べる。やられても本当には死なせず、自分のスポーン地点に戻して復活させる。
// 本当のキルになるのは、決められた回数やられた「確定死」の時だけ (MOD の無い人の画面では、死んだ人を生き返らせられないため)。
// 勝ち負けや組分けの計算は KillBattleRules.cs。判定はホストだけが行い、MOD 入りの人には KillBattler の通信で状態を知らせる。
public static class KillBattle
{
    internal const string ModeColor = "#ff5a3c";
    private const int MeetingSeconds = 30;
    private const float ArrowInterval = 0.5f; // 「0秒ごと」の時の、矢印の更新の間隔
    private const float NotifyInterval = 1f;

    internal enum Phase : byte { Meeting, Placing, Battle, SuddenDeath, Ended }
    private enum TeamModes { Choose, Host, Random }

    private static OptionItem TeamMode, RandomTeamCount, LimitedLives, Lives, CanVent, KillCooldown, CooldownPerDeath, RespawnTime,
        BoostSpeed, BoostTime, ShieldCount, ShieldTime, TimeLimit, AlarmTime, TieMode, SuddenTime, SuddenKills, SuddenArrow, SuddenArrowInterval;

    public static bool IsActive => Options.CurrentGameMode == CustomGameMode.KillBattle;

    internal static readonly Dictionary<byte, KillBattlePlayer> Players = new();
    // ロビーで決めたチーム。プレイヤーの番号は試合のたびに変わるので、接続の番号で覚える
    private static readonly Dictionary<int, byte> chosenTeams = new();
    private static readonly Dictionary<byte, Vector2> spawns = new();
    private static readonly Dictionary<byte, (float Next, string Text)> arrows = new();
    private static readonly HashSet<byte> unplaced = new(), boosted = new();

    internal static Phase Now { get; private set; }
    private static float endAt, placeAt, placeLimit, nextNotify;
    private static int teamCount, lastMark;
    private static bool alarm, namesChanged;

    private static bool Fighting => Now is Phase.Battle or Phase.SuddenDeath;
    private static float Limit => Now == Phase.SuddenDeath ? SuddenTime.GetFloat() : TimeLimit.GetFloat();
    private static int MaxDeaths => LimitedLives.GetBool() ? Lives.GetInt() : 0;
    internal static float Remaining => Fighting && Limit > 0f ? Mathf.Max(0f, endAt - Time.time) : -1f;
    internal static bool VentAllowed => CanVent.GetBool();

    // ===== 設定 =====

    public static void SetupOptionItem()
    {
        const TabGroup tab = TabGroup.MainSettings;
        ObjectOptionitem.Create(1_000_130, "KillBattle", true, null, tab).SetOptionName(() => GetString("KillBattle")).SetColorcode(ModeColor).SetTag(CustomOptionTags.KillBattle);
        TeamMode = Setup(StringOptionItem.Create(112600, "KillBattleTeamMode", new[] { "KillBattleTeamChoose", "KillBattleTeamHost", "KillBattleTeamRandom" }, 0, tab, false)).SetHeader(true);
        RandomTeamCount = Setup(IntegerOptionItem.Create(112601, "KillBattleTeamCount", new(2, 15, 1), 2, tab, false)).SetParent(TeamMode)
            .SetEnabled(() => TeamMode.GetValue() == (int)TeamModes.Random);
        LimitedLives = Setup(BooleanOptionItem.Create(112602, "KillBattleLimitedLives", true, tab, false));
        Lives = Setup(IntegerOptionItem.Create(112603, "KillBattleLives", new(1, 999, 1), 5, tab, false), OptionFormat.Times).SetParent(LimitedLives);
        CanVent = Setup(BooleanOptionItem.Create(112604, "KillBattleCanVent", false, tab, false));
        KillCooldown = Setup(FloatOptionItem.Create(112605, "KillBattleKillCooldown", new(0f, 180f, 0.5f), 10f, tab, false), OptionFormat.Seconds);
        CooldownPerDeath = Setup(FloatOptionItem.Create(112606, "KillBattleCooldownPerDeath", new(0f, 180f, 0.5f), 5f, tab, false), OptionFormat.Seconds);
        RespawnTime = Setup(FloatOptionItem.Create(112607, "KillBattleRespawnTime", new(0f, 180f, 0.5f), 5f, tab, false), OptionFormat.Seconds);
        BoostSpeed = Setup(FloatOptionItem.Create(112608, "KillBattleBoostSpeed", new(0f, 5f, 0.25f), 0.5f, tab, false), OptionFormat.Multiplier);
        BoostTime = Setup(FloatOptionItem.Create(112609, "KillBattleBoostTime", new(0f, 180f, 1f), 5f, tab, false), OptionFormat.Seconds);
        ShieldCount = Setup(IntegerOptionItem.Create(112610, "KillBattleShieldCount", new(0, 99, 1), 2, tab, false));
        ShieldTime = Setup(FloatOptionItem.Create(112611, "KillBattleShieldTime", new(0f, 180f, 0.5f), 3f, tab, false), OptionFormat.Seconds);
        TimeLimit = Setup(FloatOptionItem.Create(112612, "KillBattleTimeLimit", new(0f, 600f, 10f), 60f, tab, false), OptionFormat.Seconds).SetZeroNotation(OptionZeroNotation.Infinity).SetHeader(true);
        AlarmTime = Setup(FloatOptionItem.Create(112613, "KillBattleAlarmTime", new(0f, 180f, 1f), 10f, tab, false), OptionFormat.Seconds).SetZeroNotation(OptionZeroNotation.Off);
        TieMode = Setup(StringOptionItem.Create(112614, "KillBattleTieMode", new[] { "KillBattleTieAllWin", "KillBattleTieSuddenDeath" }, 0, tab, false));
        SuddenTime = Sudden(FloatOptionItem.Create(112615, "KillBattleSuddenTime", new(1f, 180f, 1f), 60f, tab, false), OptionFormat.Seconds);
        SuddenKills = Sudden(IntegerOptionItem.Create(112616, "KillBattleSuddenKills", new(1, 99, 1), 2, tab, false));
        SuddenArrow = Sudden(BooleanOptionItem.Create(112617, "KillBattleSuddenArrow", true, tab, false));
        SuddenArrowInterval = Setup(FloatOptionItem.Create(112618, "KillBattleSuddenArrowInterval", new(0f, 180f, 0.5f), 5f, tab, false), OptionFormat.Seconds).SetParent(SuddenArrow)
            .SetEnabled(() => TieMode.GetValue() == 1);
    }

    private static OptionItem Setup(OptionItem option, OptionFormat format = OptionFormat.None)
        => option.SetValueFormat(format).SetColorcode(ModeColor).SetTag(CustomOptionTags.KillBattle);

    private static OptionItem Sudden(OptionItem option, OptionFormat format = OptionFormat.None)
        => Setup(option, format).SetParent(TieMode).SetEnabled(() => TieMode.GetValue() == 1);

    // ===== チーム =====

    internal static string TeamName(byte team)
    {
        var (japanese, english, _) = KillBattleRules.Teams[team - 1];
        return string.Format(GetString("KillBattleTeamName"), Main.UseingJapanese ? japanese : english);
    }

    private static string TeamCode(byte team) => KillBattleRules.Teams[team - 1].Color;
    private static string ColoredTeam(byte team) => $"<color={TeamCode(team)}>{TeamName(team)}</color>";

    /// <summary>試合中の名前の色 (# なし)。キルバトルでなければ null</summary>
    internal static string NameColor(byte playerId)
        => IsActive && Players.TryGetValue(playerId, out var data) ? TeamCode(data.Team).TrimStart('#') : null;

    /// <summary>ロビーの名前の横に付ける、選んだチームの色の印</summary>
    internal static string LobbyStar(PlayerControl player)
        => IsActive && TeamMode.GetValue() != (int)TeamModes.Random && player != null && chosenTeams.TryGetValue(player.GetClientId(), out var team)
            ? $"<color={TeamCode(team)}>★</color>" : "";

    internal static void ForgetTeam(int clientId) => chosenTeams.Remove(clientId);

    /// <summary>/cmd team (自分のチームを選ぶ) と /st (ホストが決める)</summary>
    internal static bool TryHandleCommand(PlayerControl sender, string[] args)
    {
        if (!IsActive || sender == null || !AmongUsClient.Instance.AmHost) return false;
        bool own = args[0] is "/team" or "/チーム", assign = args[0] is "/st" or "/setteam" && sender.AmOwner;
        if (!own && !assign) return false;

        var mode = (TeamModes)TeamMode.GetValue();
        void Reply(string text, byte to) => Utils.SendMessage(text, to, $"<color={ModeColor}>{GetString("KillBattle")}</color>");

        if (!GameStates.IsLobby) Reply(GetString("KillBattleTeamLobbyOnly"), sender.PlayerId);
        else if (mode == TeamModes.Random) Reply(GetString("KillBattleTeamIsRandom"), sender.PlayerId);
        else if (own && mode == TeamModes.Host && !sender.AmOwner) Reply(GetString("KillBattleTeamIsHost"), sender.PlayerId);
        else if (own && args.Length >= 2 && KillBattleRules.TryParseTeam(args[1], out var mine)) Choose(sender, mine);
        else if (assign && args.Length >= 2 && args[1].Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            chosenTeams.Clear();
            Reply(GetString("KillBattleTeamCleared"), sender.PlayerId);
        }
        else if (assign && args.Length >= 3 && byte.TryParse(args[1], out var id) && PlayerCatch.GetPlayerById(id) is { } target
            && KillBattleRules.TryParseTeam(args[2], out var given)) Choose(target, given);
        // ホストが番号なしで打った時は、全員に選び方を見せる
        else Reply(TeamGuide(mode), sender.AmOwner && mode == TeamModes.Choose ? byte.MaxValue : sender.PlayerId);
        return true;

        void Choose(PlayerControl player, byte team)
        {
            chosenTeams[player.GetClientId()] = team;
            string text = string.Format(GetString("KillBattleTeamChosen"), player.Data.PlayerName, ColoredTeam(team));
            Reply(text, player.PlayerId);
            if (player != sender) Reply(text, sender.PlayerId);
        }
    }

    private static string TeamGuide(TeamModes mode)
    {
        var sb = new StringBuilder(GetString(mode == TeamModes.Choose ? "KillBattleTeamGuideChoose" : "KillBattleTeamGuideHost"));
        for (byte team = 1; team <= KillBattleRules.MaxTeams; team++)
            sb.Append(team % 5 == 1 ? "\n" : "　").Append($"<color={TeamCode(team)}>{team} {(Main.UseingJapanese ? KillBattleRules.Teams[team - 1].Japanese : KillBattleRules.Teams[team - 1].English)}</color>");
        sb.Append('\n');
        foreach (var player in PlayerCatch.AllPlayerControls)
            if (chosenTeams.TryGetValue(player.GetClientId(), out var team)) sb.Append($"\n{player.Data.PlayerName} → {ColoredTeam(team)}");
        return sb.ToString();
    }

    // ===== 始まり =====

    // 試合が終わっても消さない (結果の画面でチームとキル数を使う)
    [GameModuleInitializer]
    public static void Reset()
    {
        Players.Clear(); spawns.Clear(); arrows.Clear(); unplaced.Clear(); boosted.Clear();
        Now = Phase.Meeting;
        endAt = placeAt = placeLimit = nextNotify = 0f;
        teamCount = lastMark = 0;
        alarm = namesChanged = false;
    }

    internal static void AssignTeams(List<PlayerControl> members)
    {
        var ids = members.Select(p => p.PlayerId).ToList();
        int Next(int max) => IRandom.Instance.Next(max);
        Dictionary<byte, byte> teams;
        if (TeamMode.GetValue() == (int)TeamModes.Random) teams = KillBattleRules.RandomTeams(ids, RandomTeamCount.GetInt(), Next);
        else
        {
            var chosen = new Dictionary<byte, byte>();
            foreach (var player in members)
                if (chosenTeams.TryGetValue(player.GetClientId(), out var team)) chosen[player.PlayerId] = team;
            teams = KillBattleRules.ChosenTeams(ids, chosen, Next);
        }
        foreach (var (id, team) in teams) Players[id] = new() { Team = team };
        teamCount = teams.Values.Distinct().Count();
    }

    internal static (int Discussion, int Voting) MeetingTime => (0, MeetingSeconds);

    /// <summary>最初の会議で全員に見せる、組分けと決まり</summary>
    internal static string MeetingText()
    {
        var sb = new StringBuilder();
        sb.Append(TimeLimit.GetFloat() > 0f ? string.Format(GetString("KillBattleRuleTime"), TimeLimit.GetFloat()) : GetString("KillBattleRuleNoTime"));
        if (MaxDeaths > 0) sb.Append('\n').Append(string.Format(GetString("KillBattleRuleLives"), MaxDeaths));
        sb.Append('\n');
        foreach (var team in Players.GroupBy(p => p.Value.Team).OrderBy(g => g.Key))
            sb.Append($"\n{ColoredTeam(team.Key)}: {string.Join(", ", team.Select(p => PlayerName(p.Key)))}");
        return sb.Append('\n').ToString();
    }

    private static string PlayerName(byte id) => Main.AllPlayerNames.TryGetValue(id, out var name) ? name.RemoveHtmlTags() : "?";

    internal static void AfterMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || Now != Phase.Meeting) return;
        // 会議の後に役職を配り直す処理 (AntiBlackout.ResetSetRole) が終わるのを待つ
        Now = Phase.Placing;
        placeAt = Time.time + 3f;
        placeLimit = Time.time + 16f;
    }

    private static List<Vector2> SpawnPoints()
    {
        RandomSpawn.SpawnMap map = Main.NormalOptions.MapId switch
        {
            1 => new RandomSpawn.MiraHQSpawnMap(),
            2 => new RandomSpawn.PolusSpawnMap(),
            4 => new RandomSpawn.AirshipSpawnMap(),
            5 => new RandomSpawn.FungleSpawnMap(),
            _ => new RandomSpawn.SkeldSpawnMap(),
        };
        return map.Positions.Values.Distinct().ToList();
    }

    private static void Place()
    {
        var points = SpawnPoints();
        var teams = Players.Values.Select(p => p.Team).Distinct().OrderBy(t => t).ToList();
        var picks = KillBattleRules.SpreadOut(points.Select(p => (p.x, p.y)).ToList(), teams.Count, IRandom.Instance.Next(points.Count));
        for (int i = 0; i < teams.Count; i++) spawns[teams[i]] = points[picks[i]];

        foreach (var (id, data) in Players)
        {
            if (!Alive(id, out var player)) continue;
            MoveToSpawn(player, data);
            player.ResetKillCooldown();
            player.SetKillCooldown();
            // 味方は同じインポスターに見せて、キルの相手に選べなくする
            if (player.AmOwner || player.GetClientId() < 0) continue;
            foreach (var (mateId, mate) in Players)
                if (mateId != id && mate.Team == data.Team && Alive(mateId, out var matePlayer))
                    matePlayer.RpcSetRoleDesync(AmongUs.GameOptions.RoleTypes.Impostor, player.GetClientId());
        }
        Begin(Phase.Battle);
    }

    private static void Begin(Phase phase)
    {
        Now = phase;
        endAt = Time.time + Limit;
        lastMark = int.MaxValue;
        arrows.Clear();
        SyncAll();
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
    }

    // ===== 試合中 =====

    private static bool Alive(byte id, out PlayerControl player)
    {
        player = PlayerCatch.GetPlayerById(id);
        return player != null && player.Data != null && !player.Data.Disconnected && player.IsAlive() && Players.TryGetValue(id, out var data) && !data.Out;
    }

    private static bool Connected(byte id) => PlayerCatch.GetPlayerById(id)?.Data is { Disconnected: false };

    internal static bool CanKill(PlayerControl player)
        => Fighting && player.IsAlive() && Players.TryGetValue(player.PlayerId, out var data) && !data.Out && !data.Waiting;

    internal static float CooldownOf(byte id)
        => KillCooldown.GetFloat() + (Players.TryGetValue(id, out var data) ? data.Deaths * CooldownPerDeath.GetFloat() : 0f);

    /// <summary>本当にキルしてよい時 (確定死) だけ true</summary>
    internal static bool OnCheckMurder(PlayerControl killer, PlayerControl target)
    {
        if (killer.PlayerId == target.PlayerId) return true;
        if (!Fighting || !Players.TryGetValue(killer.PlayerId, out var attacker) || !Players.TryGetValue(target.PlayerId, out var victim)) return false;
        if (attacker.Team == victim.Team || attacker.Waiting || attacker.Out) return false;

        var at = target.GetTruePosition();
        var hit = victim.Hit(Time.time, RespawnTime.GetFloat(), MaxDeaths);
        if (hit == KillBattleHit.Blocked) return false;
        namesChanged = true;
        if (hit == KillBattleHit.Shielded)
        {
            killer.SetKillCooldown(target: target); // 盾が割れる絵
            Tell(killer, target);
            return false;
        }

        attacker.Kills++;
        attacker.RoundKills++;
        boosted.Remove(target.PlayerId);
        ClientEffect.Flash(new(ClientArt.Spark, hit == KillBattleHit.Out ? 2.6f : 1.8f, Color: ClientLook.Hex(TeamCode(attacker.Team))), at, 0.9f);
        if (hit == KillBattleHit.Out)
        {
            Tell(killer, target);
            return true;
        }

        SetSpeed(target, Main.MinSpeed);
        target.KillFlash();
        MoveToSpawn(target, victim);
        target.ResetKillCooldown();
        target.SetKillCooldown();
        killer.SetKillCooldown();
        if (spawns.TryGetValue(victim.Team, out var spawn))
            ClientEffect.Show(() => victim.Waiting && Fighting ? (new ClientLook(ClientArt.Beacon, 1.2f, Color: ClientLook.Hex(TeamCode(victim.Team))), spawn) : null);
        UtilsGameLog.AddGameLog("Kill", string.Format(GetString("KillBattleLog"), UtilsName.GetPlayerColor(target), UtilsName.GetPlayerColor(killer)));
        Tell(killer, target);
        return false;
    }

    private static void Revive(PlayerControl player, KillBattlePlayer data)
    {
        data.Revive(Time.time, ShieldCount.GetInt(), ShieldTime.GetFloat(), BoostTime.GetFloat());
        bool fast = BoostTime.GetFloat() > 0f && BoostSpeed.GetFloat() > 0f;
        if (fast) boosted.Add(player.PlayerId);
        SetSpeed(player, Main.NormalOptions.PlayerSpeedMod + (fast ? BoostSpeed.GetFloat() : 0f));
        if (data.Shielded(Time.time) && player.GetRoleClass() is KillBattler role)
            ClientEffect.Follow(role, () => data.Shielded(Time.time) ? new ClientLook(ClientArt.Bubble, 1.5f, Number: data.Shields) : default);
        namesChanged = true;
        Tell(player);
    }

    private static void SetSpeed(PlayerControl player, float speed)
    {
        Main.AllPlayerSpeed[player.PlayerId] = speed;
        player.MarkDirtySettings();
    }

    // はしごや動く床の途中では動かせないので、終わってから戻す
    private static void MoveToSpawn(PlayerControl player, KillBattlePlayer data)
    {
        if (player.onLadder || player.inMovingPlat) { unplaced.Add(player.PlayerId); return; }
        unplaced.Remove(player.PlayerId);
        if (spawns.TryGetValue(data.Team, out var spawn)) player.RpcSnapToForced(spawn, Hazel.SendOption.Reliable);
    }

    /// <summary>ホストが毎フレーム呼ぶ</summary>
    internal static void OnFixedUpdate()
    {
        if (!IsActive || !AmongUsClient.Instance.AmHost || !GameStates.IsInGame || !GameStates.IsInTask || GameStates.IsMeeting
            || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
        float now = Time.time;
        if (Now == Phase.Placing)
        {
            bool landed = Main.NormalOptions.MapId != 4 || now >= placeLimit
                || Players.Keys.All(id => !Alive(id, out _) || PlayerState.GetByPlayerId(id).HasSpawned);
            if (now >= placeAt && landed) Place();
            return;
        }
        if (!Fighting) return;

        foreach (var (id, data) in Players)
        {
            if (!Alive(id, out var player)) continue;
            if (unplaced.Contains(id)) MoveToSpawn(player, data);
            if (data.Waiting && now >= data.WaitEnd && !unplaced.Contains(id)) Revive(player, data);
            if (!data.Waiting && now >= data.BoostEnd && boosted.Remove(id)) SetSpeed(player, Main.NormalOptions.PlayerSpeedMod);
            if (!data.Waiting && data.Shields > 0 && now >= data.ShieldEnd)
            {
                data.Shields = 0;
                namesChanged = true;
                Tell(player);
            }
            if (Now == Phase.SuddenDeath && arrows.TryGetValue(id, out var old) && now >= old.Next && Arrows(player) != old.Text)
                UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: player);
        }

        if (!alarm && Limit > 0f && AlarmTime.GetFloat() > 0f && Remaining <= AlarmTime.GetFloat()) StartAlarm();

        // MOD の無い人の残り時間は名前の文字なので、10秒ごとにだけ書き直す
        int mark = Limit > 0f ? Mathf.CeilToInt(Remaining / 10f) : 0;
        if (mark != lastMark)
        {
            lastMark = mark;
            namesChanged = true;
        }
        if (namesChanged && now >= nextNotify)
        {
            namesChanged = false;
            nextNotify = now + NotifyInterval;
            UtilsNotifyRoles.NotifyRoles();
        }
    }

    private static void Tell(params PlayerControl[] players)
    {
        foreach (var player in players) (player.GetRoleClass() as KillBattler)?.Sync();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: players);
    }

    internal static void SyncAll()
    {
        foreach (var role in CustomRoleManager.AllActiveRoles.Values.OfType<KillBattler>()) role.Sync();
    }

    // ===== 終わりを知らせる警報 =====

    /// <summary>警報のカウントダウンに入れる秒数</summary>
    internal static float AlarmCountdown => Mathf.Max(1f, Remaining);

    private static void StartAlarm()
    {
        alarm = true;
        Main.IsActiveSabotage = true;
        ShipStatus.Instance.RpcUpdateSystem(Utils.GetCriticalSabotageSystemType(), 128);
    }

    private static void StopAlarm()
    {
        if (!alarm) return;
        alarm = false;
        Main.IsActiveSabotage = false;
        var system = ShipStatus.Instance.Systems[Utils.GetCriticalSabotageSystemType()];
        if (system.TryCast<ReactorSystemType>() is { } reactor) { reactor.ClearSabotage(); reactor.IsDirty = true; }
        else if (system.TryCast<HeliSabotageSystem>() is { } heli) { heli.ClearSabotage(); heli.IsDirty = true; }
    }

    // ===== 勝ち負け =====

    private static bool CheckGameEnd()
    {
        if (!Fighting || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return false;
        bool sudden = Now == Phase.SuddenDeath;
        var here = Players.Where(p => Connected(p.Key)).Select(p => p.Value).ToList();
        var alive = AliveTeams();
        if (teamCount >= 2 && alive.Count <= 1) return Win(alive.Count == 1 ? alive : KillBattleRules.Leaders(here, sudden));

        var leaders = KillBattleRules.Leaders(here, sudden);
        if (sudden && here.Where(p => p.Team == leaders[0]).Sum(p => p.RoundKills) >= SuddenKills.GetInt()) return Win(leaders);
        if (Limit <= 0f || Remaining > 0f) return false;
        if (sudden || leaders.Count == 1 || TieMode.GetValue() == 0) return Win(leaders);

        // 同じキル数。まだ生きている人がいるチームだけで続ける
        var rivals = leaders.Intersect(alive).ToList();
        if (rivals.Count == 0) return Win(leaders);
        if (rivals.Count == 1) return Win(rivals);
        StartSuddenDeath(rivals);
        return false;
    }

    private static List<byte> AliveTeams() => Players.Where(p => Alive(p.Key, out _)).Select(p => p.Value.Team).Distinct().ToList();

    private static void StartSuddenDeath(List<byte> rivals)
    {
        StopAlarm();
        teamCount = rivals.Count;
        Now = Phase.SuddenDeath;
        foreach (var (id, data) in Players)
        {
            data.RoundKills = 0;
            if (!Alive(id, out var player)) continue;
            if (!rivals.Contains(data.Team))
            {
                data.Out = true;
                PlayerState.GetByPlayerId(id).DeathReason = CustomDeathReason.etc;
                player.RpcExileV3();
                PlayerState.GetByPlayerId(id).SetDead();
                continue;
            }
            MoveToSpawn(player, data);
            player.ResetKillCooldown();
            player.SetKillCooldown();
            Revive(player, data);
        }
        Begin(Phase.SuddenDeath);
    }

    private static bool Win(ICollection<byte> teams)
    {
        Now = Phase.Ended;
        SyncAll();
        if (teams.Count == 0)
        {
            CustomWinnerHolder.ResetAndSetWinner(CustomWinner.None);
            return true;
        }
        CustomWinnerHolder.ResetAndSetWinner(CustomWinner.KillBattler);
        foreach (var (id, data) in Players)
            if (teams.Contains(data.Team)) CustomWinnerHolder.WinnerIds.Add(id);
        return true;
    }

    /// <summary>結果の画面の「○○」の部分と色。1人だけのチームは名前で出す</summary>
    internal static (string Text, string Color) WinnerText()
    {
        var teams = CustomWinnerHolder.WinnerIds.Where(Players.ContainsKey).Select(id => Players[id].Team).Distinct().OrderBy(t => t).ToList();
        if (teams.Count == 0) return (GetString("KillBattle"), ModeColor);
        var names = teams.Select(team =>
        {
            var members = Players.Where(p => p.Value.Team == team).ToList();
            return $"<color={TeamCode(team)}>{(members.Count == 1 ? PlayerName(members[0].Key) : TeamName(team))}</color>";
        });
        return (string.Join("＆", names), teams.Count == 1 ? TeamCode(teams[0]) : ModeColor);
    }

    // ===== 画面の文字 =====

    /// <summary>名前の横。キル数と、残っているシールド</summary>
    internal static string Mark(byte id)
    {
        if (!Players.TryGetValue(id, out var data) || Now is Phase.Meeting or Phase.Placing) return "";
        string mark = $"<color=#ffd84d>★{data.Kills}</color>";
        if (data.Shielded(Time.time)) mark += $"<color=#7fe3ff>◆{data.Shields}</color>";
        return mark;
    }

    internal static string StatusText(PlayerControl player, bool hud)
    {
        if (!Players.TryGetValue(player.PlayerId, out var data)) return "";
        if (!Fighting) return Now == Phase.Placing ? ColoredTeam(data.Team) + " " + GetString("KillBattleReady") : "";
        var sb = new StringBuilder(ColoredTeam(data.Team));
        if (Now == Phase.SuddenDeath) sb.Append(' ').Append(string.Format(GetString("KillBattleSuddenStatus"), TeamKills(data.Team, true), SuddenKills.GetInt()));
        else sb.Append(' ').Append(string.Format(GetString("KillBattleKills"), TeamKills(data.Team, false)));
        if (Remaining >= 0f)
            sb.Append("　").Append(hud ? string.Format(GetString("KillBattleTime"), Mathf.CeilToInt(Remaining))
                : string.Format(GetString("KillBattleTimeWithin"), Mathf.CeilToInt(Remaining / 10f) * 10));
        if (data.Out) return sb.ToString();
        if (MaxDeaths > 0) sb.Append("　").Append(string.Format(GetString("KillBattleLivesLeft"), Mathf.Max(0, MaxDeaths - data.Deaths)));
        if (data.Waiting)
        {
            float wait = hud ? data.WaitEnd - Time.time : RespawnTime.GetFloat();
            sb.Append('\n').Append(string.Format(GetString("KillBattleWaiting"), Mathf.CeilToInt(Mathf.Max(0f, wait))));
        }
        else if (data.Shielded(Time.time)) sb.Append('\n').Append(string.Format(GetString("KillBattleShield"), data.Shields));
        string way = Arrows(player);
        if (way != "") sb.Append('\n').Append(way);
        return sb.ToString();
    }

    private static int TeamKills(byte team, bool round) => Players.Values.Where(p => p.Team == team).Sum(p => round ? p.RoundKills : p.Kills);

    /// <summary>サドンデスの間、敵のいる方向。設定の秒数ごとに新しくなる</summary>
    private static string Arrows(PlayerControl seer)
    {
        if (Now != Phase.SuddenDeath || !SuddenArrow.GetBool() || !Players.TryGetValue(seer.PlayerId, out var me)) return "";
        if (arrows.TryGetValue(seer.PlayerId, out var old) && Time.time < old.Next) return old.Text;
        var sb = new StringBuilder();
        var from = seer.GetTruePosition();
        foreach (var (id, data) in Players)
        {
            if (data.Team == me.Team || !Alive(id, out var enemy)) continue;
            var way = enemy.GetTruePosition() - from;
            sb.Append($"<color={TeamCode(data.Team)}>{KillBattleRules.Arrow(way.x, way.y)}</color>");
        }
        string text = sb.ToString();
        arrows[seer.PlayerId] = (Time.time + Mathf.Max(ArrowInterval, SuddenArrowInterval.GetFloat()), text);
        return text;
    }

    // ===== MOD 入りの参加者への通信 =====

    internal static void Write(Hazel.MessageWriter writer, byte id)
    {
        var data = Players.TryGetValue(id, out var found) ? found : new KillBattlePlayer { Team = 1 };
        writer.Write(data.Team);
        writer.Write(data.Kills);
        writer.Write(data.RoundKills);
        writer.Write(data.Deaths);
        writer.Write(data.Shields);
        writer.Write(data.Waiting);
        writer.Write(data.Out);
        // 時計は人によって違うので、残りの秒数で送る
        writer.Write(data.WaitEnd - Time.time);
        writer.Write(data.ShieldEnd - Time.time);
        writer.Write((byte)Now);
        writer.Write(endAt - Time.time);
    }

    internal static void Read(Hazel.MessageReader reader, byte id)
    {
        if (!Players.TryGetValue(id, out var data)) Players[id] = data = new();
        data.Team = (byte)Mathf.Clamp(reader.ReadByte(), 1, KillBattleRules.MaxTeams);
        data.Kills = reader.ReadInt32();
        data.RoundKills = reader.ReadInt32();
        data.Deaths = reader.ReadInt32();
        data.Shields = reader.ReadInt32();
        data.Waiting = reader.ReadBoolean();
        data.Out = reader.ReadBoolean();
        data.WaitEnd = Time.time + reader.ReadSingle();
        data.ShieldEnd = Time.time + reader.ReadSingle();
        var phase = (Phase)reader.ReadByte();
        if (phase != Now) arrows.Clear();
        Now = phase;
        endAt = Time.time + reader.ReadSingle();
    }

    public sealed class KillBattleGameEndPredicate : GameEndPredicate
    {
        public override bool CheckForEndGame(out GameOverReason reason)
        {
            reason = GameOverReason.ImpostorsByKill;
            return CheckGameEnd();
        }
    }
}
