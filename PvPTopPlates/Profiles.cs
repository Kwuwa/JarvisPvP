using System;
using Lumina.Excel.Sheets;

namespace PvPTopPlates;

/// <summary>
/// Settings profiles per PvP mode: 0 outside matches, 1 Crystalline Conflict, 2 Frontline, 3 Rival Wings. The active
/// profile's settings live in the Configuration as usual; the others are kept as settings codes (SettingsCode), so a
/// profile is shared with the same code as any settings. A profile that was never used starts as a copy.
/// </summary>
internal static class Profiles
{
    public const int Count = 4;

    /// <summary>Name of a profile in the interface language (game terms stay English in Russian).</summary>
    public static string Name(int profile) => profile switch
    {
        1 => Loc.T("profile_cc"),
        2 => Loc.T("profile_frontline"),
        3 => Loc.T("profile_rw"),
        _ => Loc.T("profile_general"),
    };

    /// <summary>
    /// The PvP mode of a territory, from its intended use in the game data: 28 / 37 Crystalline Conflict (queued /
    /// custom match), 18 Frontline, 39 Rival Wings; everything else (towns, the Wolves' Den) is 0.
    /// </summary>
    public static int ModeOf(uint territory)
    {
        if (territory == 0)
            return 0;
        try
        {
            var row = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory);
            return row?.TerritoryIntendedUse.RowId switch
            {
                28 or 37 => 1,
                18 => 2,
                39 => 3,
                _ => 0,
            };
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Stores the current settings in the active profile and loads <paramref name="profile"/>.</summary>
    public static void Switch(Configuration configuration, int profile)
    {
        profile = Math.Clamp(profile, 0, Count - 1);
        if (profile == configuration.ActiveProfile)
            return;

        configuration.Profiles[configuration.ActiveProfile] = SettingsCode.Export(configuration);
        if (configuration.Profiles.TryGetValue(profile, out var code))
            SettingsCode.Import(code, configuration);
        configuration.ActiveProfile = profile;
        configuration.Save();
        UiLog.Info($"Profile: {Name(profile)}.");
    }

    /// <summary>Switches to the profile of the current territory when profiles follow the PvP mode.</summary>
    public static void Follow(Configuration configuration, uint territory)
    {
        if (configuration.AutoProfiles)
            Switch(configuration, ModeOf(territory));
    }
}
