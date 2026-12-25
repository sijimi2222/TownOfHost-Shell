using System;
using System.Collections.Generic;
using TownOfHost.Roles.Core;

namespace TownOfHost;

// Recovery IDs for options which never entered AllOptions because their legacy IDs collided.
// ConfigId remains the role/preset reference identity; it is not changed by this mapping.
internal static class ShellOptionIds
{
    internal const int LetheMaximum = 1_800_000;
    internal const int LetheRequiredTaskCount = 1_800_001;
    internal const int LetheHideUntilTasks = 1_800_002;
    internal const int LetheGiveSealer = 1_800_003;
    internal const int LetheGiveSecurer = 1_800_004;
    internal const int ShrineMaidenSpawn = 1_800_005;
    internal const int ShrineMaidenMaximum = 1_800_006;

    // Butcher (ConfigId 1000000) took 1000000/1000001 from these two general settings.
    internal const int AutoDisplayLastResult = 1_800_007;
    internal const int SuffixMode = 1_800_008;
    // Both are saved outside presets and Butcher is not, so a non-preset value at the old ID
    // was written before Butcher existed and still belongs to the general setting.
    internal static int SingleOptionId(int savedId) => savedId switch
    {
        1_000_000 => AutoDisplayLastResult,
        1_000_001 => SuffixMode,
        _ => savedId
    };

    // Guarding's own 70800/70801 were taken by Faction's sequential per-role options once the
    // neutral roles outgrew 70720-70799. Saved files hold Faction's values there, so Guarding
    // gets unused IDs in its own block (below 1_000_000, so "reset settings" still covers them).
    internal const int GuardingSpawn = 70_890;
    internal const int GuardingMaximum = 70_891;
    // 70810-70851 belong to Guarding's assignment and details.
    internal static int NextFactionId(int id) => id == 70_810 ? 70_852 : id;

    internal static IReadOnlyList<int> RecoveredOptionIds { get; } = Array.AsReadOnly(new[]
    {
        LetheMaximum, LetheRequiredTaskCount, LetheHideUntilTasks, LetheGiveSealer,
        LetheGiveSecurer, ShrineMaidenSpawn, ShrineMaidenMaximum,
        GuardingSpawn, GuardingMaximum
    });

    internal static bool IsRecoveredOption(int id) =>
        id is >= LetheMaximum and <= SuffixMode or GuardingSpawn or GuardingMaximum;

    internal static int SpawnChanceId(CustomRoles role, int legacyId) => role switch
    {
        CustomRoles.ShrineMaiden => ShrineMaidenSpawn,
        CustomRoles.Guarding => GuardingSpawn,
        _ => legacyId
    };

    internal static int MaximumId(CustomRoles role, int legacyId) => role switch
    {
        CustomRoles.Lethe => LetheMaximum,
        CustomRoles.ShrineMaiden => ShrineMaidenMaximum,
        CustomRoles.Guarding => GuardingMaximum,
        _ => legacyId
    };
}
