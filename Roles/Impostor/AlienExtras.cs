using System.Collections.Generic;

using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using UnityEngine;
using static TownOfHost.Roles.Impostor.Alien;

namespace TownOfHost.Roles.Impostor;

/// <summary>エイリアン・ジャッカルエイリアンの、能力ごとのキルクールダウンの設定</summary>
internal sealed class AlienKillCooldowns
{
    readonly Dictionary<AlienMode, (OptionItem Use, OptionItem Seconds)> options = new();

    /// <summary>「〇〇になる確率」の下に、ON/OFF と秒数を足す (番号は idOffset と idOffset + 1)</summary>
    internal void Add(SimpleRoleInfo roleInfo, int idOffset, AlienMode mode, OptionItem parent)
    {
        var use = BooleanOptionItem.Create(roleInfo, idOffset, "AlienChangeKillCooldown", false, false, parent);
        var seconds = FloatOptionItem.Create(roleInfo, idOffset + 1, "AlienModeKillCooldown", new(0f, 180f, 0.5f), 30f, false, use)
            .SetValueFormat(OptionFormat.Seconds);
        options[mode] = (use, seconds);
    }

    /// <summary>今の能力のキルクールダウン。変えていない能力では、いつもの値</summary>
    internal float Get(AlienMode mode, float normal)
        => options.TryGetValue(mode, out var option) && option.Use.GetBool() ? option.Seconds.GetFloat() : normal;

    /// <summary>ホスト: 能力が変わった後に、新しいキルクールダウンを配る</summary>
    internal static void Apply(RoleBase role)
    {
        var player = role.Player;
        // 役が登録される前(試合の始まり)は、この後のいつもの処理で配られる
        if (AmongUsClient.Instance?.AmHost != true || player == null || !ReferenceEquals(player.GetRoleClass(), role)) return;

        Main.AllPlayerKillCooldown.TryGetValue(player.PlayerId, out var before);
        player.ResetKillCooldown();
        var now = Main.AllPlayerKillCooldown[player.PlayerId];
        if (Mathf.Abs(now - before) < 0.01f) return;
        player.SyncSettings();

        // エアシップは、湧く場所を選んだ後にキルクールダウンが始まるので、設定を配るだけでよい
        if (Main.NormalOptions.MapId == 4) return;
        _ = new LateTask(() =>
        {
            if (player == null || !player.IsAlive() || !ReferenceEquals(player.GetRoleClass(), role)) return;
            if (!GameStates.IsInTask || GameStates.CalledMeeting) return;
            player.SetKillCooldown();
        }, 1f, "AlienModeKillCooldown", true);
    }
}

/// <summary>
/// エイリアンたちがヴァンパイアの時に残す血痕。
/// ヴァンパイアと同じく、噛んだ場所に、次の会議の後に出る。会議で能力が変わっても出す。
/// </summary>
internal sealed class AlienBloodstains
{
    const float SpawnInterval = 0.6f; // 続けて作ると表示が欠けるので、間を空ける(ヴァンパイアと同じ)

    readonly List<Vector2> pending = new();
    readonly List<VampireBloodStain> active = new();
    readonly float lifeTime;
    readonly bool leave;
    bool meetingPassed, disposed;

    internal AlienBloodstains(OptionItem leaveOption, OptionItem lifeTimeOption)
    {
        leave = leaveOption.GetBool();
        lifeTime = lifeTimeOption.GetFloat();
    }

    internal void Bitten(PlayerControl target)
    {
        if (leave) pending.Add(target.GetTruePosition());
    }

    internal void Tick()
    {
        if (!leave || !GameStates.IsInTask) return;
        if (meetingPassed && pending.Count > 0)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                var position = pending[i];
                _ = new LateTask(() =>
                {
                    if (disposed || !GameStates.IsInTask || GameStates.CalledMeeting || AmongUsClient.Instance?.AmHost != true) return;
                    active.Add(new VampireBloodStain(position, lifeTime));
                }, i * SpawnInterval, $"Alien.SpawnBloodstain.{i}", true);
            }
            pending.Clear();
        }
        meetingPassed = false;

        for (int i = active.Count - 1; i >= 0; i--)
        {
            active[i].Tick(Time.fixedDeltaTime);
            if (!active[i].IsAlive) active.RemoveAt(i);
        }
    }

    /// <summary>会議の前に消す。残っていると、MODを入れていない人の会議画面が開かなくなる</summary>
    internal void MeetingStart()
    {
        meetingPassed = true;
        foreach (var stain in active) stain.Remove();
        active.Clear();
    }

    internal void Dispose()
    {
        disposed = true;
        MeetingStart();
        pending.Clear();
    }
}
