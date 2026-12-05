using System;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using LuminaCfc = Lumina.Excel.Sheets.ContentFinderCondition;
using LuminaRoulette = Lumina.Excel.Sheets.ContentRoulette;

namespace PvPTopPlates;

/// <summary>
/// The Queue page: after a PvP match it can commend the first ally, leave the match and queue again for the same
/// content; when a PvP duty pops it can commence. Everything is off by default, each step is written to the log.
///
/// The player picks what to queue (Entries): Crystalline Conflict casual (roulette 40) or ranked (41), Frontline (7),
/// or a Rival Wings duty. A match ends when its results window opens (MKSRecord, FrontlineRecord, ManeuversRecord).
/// Leaving uses the game's own "leave duty"; queueing opens the Duty Finder on the entry and presses Join; commencing
/// presses Commence in the duty-ready window of a PvP queue.
/// </summary>
internal sealed unsafe class QueueAssistant : IDisposable
{
    private static readonly string[] ResultWindows = { "MKSRecord", "FrontlineRecord", "ManeuversRecord", "_NotificationIcMvp" };
    private static readonly byte[] PvPRoulettes = { 40, 41, 7 };

    private const string DutyFinder = "ContentsFinder";
    private const string DutyReady = "ContentsFinderConfirm";
    private const string Commendation = "VoteMvp";

    /// <summary>What can be queued again: a roulette or a duty (ContentFinderCondition) of the game data.</summary>
    public static readonly (byte Roulette, uint Duty)[] Entries =
    {
        (40, 0),        // Crystalline Conflict (Casual Match)
        (41, 0),        // Crystalline Conflict (Ranked Match)
        (7, 0),         // Frontline (daily)
        (0, 599),       // Rival Wings: Hidden Gorge
        (0, 277),       // Rival Wings: Astragalos
    };

    /// <summary>The entries' names as the game writes them in the language of the game terms.</summary>
    private static string[]? entryNames;
    private static string entryNamesLanguage = string.Empty;

    public static string[] EntryNames()
    {
        var language = $"{Loc.Index}";
        if (entryNames != null && entryNamesLanguage == language)
            return entryNames;

        var names = new string[Entries.Length];
        for (var i = 0; i < Entries.Length; i++)
        {
            var (roulette, duty) = Entries[i];
            var name = string.Empty;
            try
            {
                name = roulette != 0
                    ? Plugin.DataManager.GetExcelSheet<LuminaRoulette>(Loc.TermLanguage).GetRowOrDefault(roulette)?.Name.ExtractText() ?? string.Empty
                    : Plugin.DataManager.GetExcelSheet<LuminaCfc>(Loc.TermLanguage).GetRowOrDefault(duty)?.Name.ExtractText() ?? string.Empty;
            }
            catch (Exception)
            {
                // keep the fallback below
            }

            if (name.Length > 0)
                name = char.ToUpper(name[0]) + name[1..];
            names[i] = name.Length > 0 ? name : roulette != 0 ? $"Roulette {roulette}" : $"Duty {duty}";
            if (duty != 0)
                names[i] = $"{Loc.T("profile_rw")}: {names[i]}";
        }

        entryNames = names;
        entryNamesLanguage = language;
        return names;
    }

    private readonly Configuration configuration;

    // A result counts only this long after entering the match territory: a match cannot end sooner, so no window of
    // the countdown before the start (or of a plugin reload) can ever be taken for the end of the match.
    private const long MinimumMatchMs = 30_000;

    // The leave and the commendation belong to one match: they are armed by its result (only if the setting is on at
    // that moment), stay in its territory and expire soon after it; nothing is carried over to the next match.
    private const long LeaveWindowMs = 30_000;
    private const long RequeueWindowMs = 10 * 60_000;

    private uint territory;
    private long territoryEnteredAt;
    private uint matchTerritory;

    private long matchEnded = -1;
    private bool leaveArmed;
    private bool commendArmed;
    private bool commended;
    private long commendAt = -1;
    private long commendedAt = -1;
    private long commenceAt = -1;

    private bool requeuePending;
    private int requeueStep;
    private long requeueStepAt;

    public QueueAssistant(Configuration configuration)
    {
        this.configuration = configuration;
        Plugin.Framework.Update += OnUpdate;
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, ResultWindows, OnMatchResult);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, DutyReady, OnDutyReady);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, Commendation, OnCommendation);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, OnAnyWindow);
    }

    public void Dispose()
    {
        Plugin.Framework.Update -= OnUpdate;
        Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, ResultWindows, OnMatchResult);
        Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, DutyReady, OnDutyReady);
        Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, Commendation, OnCommendation);
        Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, OnAnyWindow);
    }

    private static long Now => Environment.TickCount64;

    private void OnUpdate(IFramework framework)
    {
        try
        {
            TrackTerritory();
            if (commenceAt >= 0 && Now >= commenceAt)
                Commence();
            if (commendAt >= 0 && Now >= commendAt)
                Commend();
            LeaveWhenDone();
            Requeue();
        }
        catch (Exception exception)
        {
            UiLog.Warn("Queue assistant step failed.", exception);
            requeuePending = false;
            leaveArmed = commendArmed = false;
            commenceAt = commendAt = -1;
        }
    }

    // ------------------------------------------------------------------ where the player is

    /// <summary>A new territory (entering or leaving a match) drops everything armed in the previous one.</summary>
    private void TrackTerritory()
    {
        var current = Plugin.ClientState.TerritoryType;
        if (current == territory)
            return;
        territory = current;
        territoryEnteredAt = Now;
        if (leaveArmed || commendArmed || commendAt >= 0 || commenceAt >= 0)
            UiLog.Info("Queue: new area, pending match steps dropped.");
        leaveArmed = commendArmed = false;
        commendAt = commenceAt = -1;
    }

    /// <summary>True when the player is queued (or the duty popped) for a PvP roulette or a PvP duty right now.</summary>
    private static bool InPvPQueue()
    {
        var finder = ContentsFinder.Instance();
        if (finder == null)
            return false;

        var info = &finder->QueueInfo;
        if (info->QueueState is not (ContentsFinderQueueState.Queued or ContentsFinderQueueState.Ready or ContentsFinderQueueState.Pending))
            return false;

        var roulette = info->QueuedContentRouletteId;
        if (roulette != 0)
            return Array.IndexOf(PvPRoulettes, roulette) >= 0;

        foreach (var entry in info->QueuedEntries)
        {
            if (entry.Id != 0 && IsPvPDuty(entry.Id))
                return true;
        }

        return false;
    }

    private static bool IsPvPDuty(uint duty)
    {
        try
        {
            return Plugin.DataManager.GetExcelSheet<LuminaCfc>().GetRowOrDefault(duty)?.PvP == true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ duty ready: commence

    private void OnDutyReady(AddonEvent type, AddonArgs args)
    {
        if (!configuration.AutoCommence || Profiles.ModeOf(Plugin.ClientState.TerritoryType) != 0 || !InPvPQueue())
            return;
        commenceAt = Now + 1_000;     // a moment after the window opens, like a person would
    }

    private void Commence()
    {
        commenceAt = -1;
        if (!configuration.AutoCommence || !InPvPQueue())
            return;
        var window = Window(DutyReady);
        if (window == null)
            return;
        window->FireCallbackInt(8);
        UiLog.Info("Queue: duty ready, Commence pressed.");
    }

    // ------------------------------------------------------------------ match end: commend, leave

    /// <summary>
    /// The match is over: the commendation notice (_NotificationIcMvp) comes with the victory / defeat announcement,
    /// about four seconds before the results window; the results windows are the fallback (Frontline, Rival Wings).
    /// </summary>
    private void OnMatchResult(AddonEvent type, AddonArgs args)
    {
        var current = Plugin.ClientState.TerritoryType;
        if (Profiles.ModeOf(current) == 0)
            return;                                       // the commendation notice also shows after dungeons
        if (current != territory || Now - territoryEnteredAt < MinimumMatchMs)
        {
            UiLog.Info($"Queue: {args.AddonName} right after entering the area, not a match result: ignored.");
            return;
        }

        if (matchEnded >= 0 && matchTerritory == current && Now - matchEnded < 60_000)
            return;                                       // the same match: the results window after the notice
        matchEnded = Now;
        matchTerritory = current;
        leaveArmed = configuration.AutoLeave;
        commendArmed = configuration.AutoCommend;
        commended = false;
        commendedAt = -1;
        requeuePending = configuration.AutoRequeue;
        requeueStep = 0;
        requeueStepAt = Now;
        UiLog.Info($"Queue: match over ({args.AddonName}).");
        if (commendArmed)
            OpenCommendation();
    }

    /// <summary>Opens the commendation window, as the notice icon does when clicked.</summary>
    private void OpenCommendation()
    {
        var module = AgentModule.Instance();
        var agent = module == null ? null : module->GetAgentByInternalId(AgentId.ContentsMvp);
        if (agent == null)
            return;
        agent->Show();
        UiLog.Info("Queue: commendation window opened.");
    }

    private void OnCommendation(AddonEvent type, AddonArgs args)
    {
        if (!commendArmed || !configuration.AutoCommend || commended || !InMatchOfResult(120_000))
            return;
        commendAt = Now + 300;
    }

    /// <summary>Commends the first player of the commendation window (the window lists the allies only).</summary>
    private void Commend()
    {
        commendAt = -1;
        if (!commendArmed || !configuration.AutoCommend || !InMatchOfResult(120_000))
            return;
        var window = Window(Commendation);
        if (window == null)
            return;
        Callback(window, true, 0, 0);
        commended = true;
        commendedAt = Now;
        UiLog.Info("Queue: first ally commended.");
    }

    /// <summary>True while still in the match whose result was seen, at most <paramref name="window"/> ms after it.</summary>
    private bool InMatchOfResult(long window) =>
        matchEnded >= 0 && Now - matchEnded <= window && Plugin.ClientState.TerritoryType == matchTerritory;

    private void LeaveWhenDone()
    {
        if (!leaveArmed)
            return;

        // Unticking the setting cancels; the leave only happens in the match whose result was seen and shortly after it
        if (!configuration.AutoLeave)
        {
            leaveArmed = false;
            UiLog.Info("Queue: leaving cancelled (setting turned off).");
            return;
        }

        if (!InMatchOfResult(LeaveWindowMs) || Profiles.ModeOf(Plugin.ClientState.TerritoryType) == 0)
        {
            leaveArmed = false;
            UiLog.Warn("Queue: the match could not be left in time, leave it by hand.");
            return;
        }

        // Right after the result (plus the chosen delay). With commending on, the commendation comes first: wait for it
        // (at most 5 s, in case no commendation window opens), then leave.
        var from = matchEnded;
        if (commendArmed)
        {
            if (!commended && Now - matchEnded < 5_000)
                return;
            if (commended)
                from = commendedAt + 500;
        }

        if (Now - from < (long)(Math.Clamp(configuration.LeaveDelay, 0f, 5f) * 1000f))
            return;

        if (EventFramework.Instance() == null || !EventFramework.CanLeaveCurrentContent())
            return;
        leaveArmed = false;
        EventFramework.LeaveCurrentContent(false);
        UiLog.Info("Queue: left the match.");
    }

    // ------------------------------------------------------------------ queue again

    private void Requeue()
    {
        if (!requeuePending)
            return;
        if (!configuration.AutoRequeue || Now - matchEnded > RequeueWindowMs)
        {
            requeuePending = false;
            return;
        }

        // only once out of the match, loaded and free
        if (Profiles.ModeOf(Plugin.ClientState.TerritoryType) != 0 ||
            Plugin.ObjectTable.LocalPlayer == null ||
            Plugin.Condition[ConditionFlag.BetweenAreas] ||
            Plugin.Condition[ConditionFlag.BetweenAreas51] ||
            Plugin.Condition[ConditionFlag.BoundByDuty] ||
            Plugin.Condition[ConditionFlag.Casting] ||
            Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent])
        {
            requeueStepAt = Now;
            return;
        }

        var finder = ContentsFinder.Instance();
        if (requeueStep == 0 && finder != null && finder->QueueInfo.QueueState != ContentsFinderQueueState.None)
        {
            requeuePending = false;          // already in a queue (the player queued by hand)
            UiLog.Info("Queue: already in a queue, nothing to do.");
            return;
        }

        var (roulette, duty) = Entries[Math.Clamp(configuration.RequeueEntry, 0, Entries.Length - 1)];

        switch (requeueStep)
        {
            case 0:
                // the chosen delay once back in town (at least a moment for the town to load)
                if (Now - requeueStepAt < Math.Max(300L, (long)(Math.Clamp(configuration.RequeueDelay, 0f, 5f) * 1000f)))
                    return;
                var agent = AgentContentsFinder.Instance();
                if (agent == null)
                    return;
                if (roulette != 0)
                    agent->OpenRouletteDuty(roulette, false);
                else
                    agent->OpenRegularDuty(duty, false);
                requeueStep = 1;
                requeueStepAt = Now;
                break;

            case 1:
                if (Now - requeueStepAt < 400)
                    return;
                var window = Window(DutyFinder);
                var finderAgent = AgentContentsFinder.Instance();
                var selected = finderAgent != null &&
                               finderAgent->HasRouletteSelected == (roulette != 0) &&
                               finderAgent->SelectedDuty.Id == (roulette != 0 ? roulette : duty);
                if (window == null || !selected)
                {
                    // Join only when the Duty Finder shows exactly the chosen entry: otherwise it would queue for
                    // whatever was selected before (once it queued a dungeon)
                    if (Now - requeueStepAt > 5_000)
                    {
                        var shown = finderAgent == null
                            ? "none"
                            : $"{(finderAgent->HasRouletteSelected ? "roulette" : "duty")} {finderAgent->SelectedDuty.Id}, tab {finderAgent->SelectedTab}";
                        UiLog.Warn($"Queue: the Duty Finder did not select the chosen entry (shows {shown}); nothing was queued, queue by hand.");
                        requeuePending = false;
                    }

                    return;
                }

                Callback(window, false, 12, 0);            // Join
                requeueStep = 2;
                requeueStepAt = Now;
                UiLog.Info("Queue: Join pressed in the Duty Finder.");
                break;

            default:
                if (Now - requeueStepAt < 3_000)
                    return;
                requeuePending = false;
                if (finder == null || finder->QueueInfo.QueueState == ContentsFinderQueueState.None)
                {
                    UiLog.Warn("Queue: not in the queue after Join, queue again by hand.");
                }
                else if (!QueuedFor(&finder->QueueInfo, roulette, duty))
                {
                    UiLog.Error("Queue: the queue is for something else than the chosen entry: withdraw it in the Duty Finder!");
                    Plugin.ChatGui.PrintError("[Jarvis PvP] The automatic queue is for something else than the chosen PvP entry. Withdraw it in the Duty Finder.");
                }
                else
                {
                    UiLog.Info("Queue: queued again.");
                }

                break;
        }
    }

    // ------------------------------------------------------------------ helpers

    private static bool QueuedFor(ContentsFinderQueueInfo* info, byte roulette, uint duty)
    {
        if (roulette != 0)
            return info->QueuedContentRouletteId == roulette;
        foreach (var entry in info->QueuedEntries)
        {
            if (entry.Id == duty)
                return true;
        }

        return false;
    }

    /// <summary>With "Record game events" on: the windows that open in PvP, to find the right ones.</summary>
    private void OnAnyWindow(AddonEvent type, AddonArgs args)
    {
        if (configuration.RecordEvents && (Plugin.ClientState.IsPvP || matchEnded >= 0 && Now - matchEnded < 120_000))
            UiLog.Event($"window opened: {args.AddonName}");
    }

    private static AtkUnitBase* Window(string name)
    {
        var window = (AtkUnitBase*)Plugin.GameGui.GetAddonByName(name, 1).Address;
        return window != null && window->IsVisible ? window : null;
    }

    private static void Callback(AtkUnitBase* window, bool close, params int[] values)
    {
        var atkValues = stackalloc AtkValue[values.Length];
        for (var i = 0; i < values.Length; i++)
            atkValues[i].SetInt(values[i]);
        window->FireCallback((uint)values.Length, atkValues, close);
    }
}
