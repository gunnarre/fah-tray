// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FahTray.Core;

public enum RunState { Fold, Pause, Finish }

/// <summary>What a status cell looks like; the UI maps each to a colour and an icon.</summary>
public enum StatusKind { Running, Paused, Transfer, Wait, Failed, Other }

/// <summary>Tray badge, lowest priority first: the highest that applies wins.</summary>
public enum TrayBadge { Folding, Finishing, Paused, Attention, Offline, Failed }

public sealed record UnitView
{
    public required string Id { get; init; }
    public required string Group { get; init; }
    public required string Project { get; init; }
    public required string Prcg { get; init; }
    public required string StatusText { get; init; }
    public required StatusKind Kind { get; init; }
    public required string Description { get; init; }
    /// <summary>0–1, or null for no bar.</summary>
    public double? Progress { get; init; }
    public string ProgressText { get; init; } = "";
    public string Eta { get; init; } = "—";
    public string EtaLong { get; init; } = "—";
    public bool EtaPastDeadline { get; init; }
    public double? Ppd { get; init; }
    public bool CountsPpd { get; init; }
    public string Tpf { get; init; } = "unknown";
    public string Timeout { get; init; } = "—";
    public bool TimeoutPassed { get; init; }
    public int Retries { get; init; }
    /// <summary>"Retries: 8 · next in 3m 05s", or null when the unit has no retries.</summary>
    public string? RetryText { get; init; }
    public string? Result { get; init; }
    /// <summary>Folding (or about to fold), as opposed to uploading or finished.</summary>
    /// <summary>Running in a group set to Finish: still folding, shown in teal.</summary>
    public bool Finishing { get; init; }
    public bool IsFoldingSlot { get; init; }
}

public sealed record GroupView
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Resources { get; init; }
    public required string ResourcesTooltip { get; init; }
    public required RunState State { get; init; }
    public required string? FailedText { get; init; }
    public required IReadOnlyList<UnitView> Units { get; init; }
    public bool Failed => FailedText is not null;
    public string Heading => $"{Title} · {Resources}";
}

public sealed class ClientView
{
    public bool Connected { get; init; }
    public string MachName { get; init; } = "";
    public IReadOnlyList<GroupView> Groups { get; init; } = [];
    public double TotalPpd { get; init; }
    /// <summary>The state all groups share, or null when they differ (or there are none).</summary>
    public RunState? AllState { get; init; }
    /// <summary>
    /// The state the all-groups buttons show as pressed: Pause when all are paused, Finish
    /// when some finish and none fold (paused groups take no part in a Finish), Fold when
    /// all fold; null otherwise.
    /// </summary>
    public RunState? MachineState { get; init; }
    /// <summary>Finish only applies to groups that are folding; a paused group can only be folded.</summary>
    public bool CanFinish => Groups.Any(g => g.State != RunState.Pause);

    /// <summary>
    /// The groups a command goes to: null for one command to all groups, or a list of
    /// group names (possibly empty) for one command each.
    /// <para>
    /// Any command for all groups is one command without a group, which the client
    /// applies to every group (Groups.cpp), as Web Control sends it. Finish for all
    /// also sets finish on paused groups, but they stay paused and show as paused, and
    /// the client clears the flag when they are folded again. (One command per group
    /// would not work: the client drops a state command that isn't later than the last
    /// one it accepted, App.cpp, so a burst loses all but the first.)
    /// </para>
    /// <para>
    /// Finish on one group is only sent when it is folding: a paused group can only be
    /// folded, as in Web Control.
    /// </para>
    /// </summary>
    public IReadOnlyList<string>? CommandTargets(string? group, RunState action)
    {
        if (group is null) return null;
        if (action == RunState.Finish && !Groups.Any(g => g.Key == group && g.State == RunState.Fold)) return [];
        return [group];
    }
    public string StateText { get; init; } = "";
    public TrayBadge Badge { get; init; }
    public string Tooltip { get; init; } = "";
    /// <summary>Why the badge is Failed, for the error notification; null otherwise.</summary>
    public string? FailureReason { get; init; }
    /// <summary>
    /// Every group is paused and no unit is folding any more: what a Finish turns into
    /// once the last unit is done (the client then sets paused and clears finish).
    /// </summary>
    public bool AllStopped { get; init; }

    public IEnumerable<UnitView> Units => Groups.SelectMany(g => g.Units);

    static readonly Dictionary<string, string> StatusNames = new()
    {
        ["ASSIGN"] = "Assigning", ["DOWNLOAD"] = "Downloading", ["CORE"] = "Core",
        ["RUN"] = "Running", ["FINISH"] = "Finishing", ["UPLOAD"] = "Uploading",
        ["CLEAN"] = "Ended", ["WAIT"] = "Waiting", ["PAUSE"] = "Paused", ["DUMP"] = "Dumping",
        ["DUMPED"] = "Dumped", ["EXPIRED"] = "Expired", ["ABORTED"] = "Aborted",
        ["MISSING"] = "Missing Data", ["RETRIES"] = "Max Retries", ["FAILED"] = "Failed",
        ["REJECTED"] = "Rejected", ["CREDITED"] = "Credited",
    };

    static readonly Dictionary<string, string> WaitNames = new()
    {
        ["ASSIGN"] = "Assign Wait", ["DOWNLOAD"] = "Download Wait", ["CORE"] = "Core Wait",
        ["RUN"] = "Run Wait", ["UPLOAD"] = "Upload Wait", ["DUMP"] = "Dump Wait",
    };

    public static readonly IReadOnlySet<string> FailedResults =
        new HashSet<string> { "failed", "expired", "retries", "rejected", "missing", "aborted" };

    /// <summary>Upload retries at which the tray turns yellow.</summary>
    public const int AttentionRetries = 3;

    public static ClientView Offline() => new()
    {
        Connected = false,
        StateText = "Not connected to the client",
        Badge = TrayBadge.Offline,
        Tooltip = "fah-tray · Offline\nThe Folding@home client is not running or not reachable",
    };

    public static ClientView Build(JsonObject? root, bool connected, DateTimeOffset now)
    {
        if (!connected || root is null) return Offline();

        var info = root["info"] as JsonObject;
        var gpuInfo = info?["gpus"] as JsonObject;
        var groupsNode = root["groups"] as JsonObject ?? new JsonObject();
        var unitsNode = root["units"] as JsonArray ?? new JsonArray();

        string GpuDescription(string id) =>
            Str(gpuInfo?[id], "description") is { Length: > 0 } d ? d : id;

        // Groups: default group first, then the client's order.
        var groupKeys = groupsNode.Select(p => p.Key).OrderBy(k => k == "" ? 0 : 1).ToList();
        var unitsByGroup = unitsNode.OfType<JsonObject>()
            .Select((u, i) => (u, i))
            .GroupBy(x => Str(x.u, "group") ?? "")
            .ToDictionary(g => g.Key, g => g.ToList());

        // Units in a group that isn't listed still belong somewhere visible.
        foreach (var key in unitsByGroup.Keys)
            if (!groupKeys.Contains(key)) groupKeys.Add(key);

        var groups = new List<GroupView>();
        double total = 0;

        foreach (var key in groupKeys)
        {
            var g = groupsNode[key] as JsonObject;
            var config = g?["config"] as JsonObject;
            bool paused = Bool(config, "paused");
            bool finish = Bool(config, "finish");
            // Paused wins: the client accepts Finish on a paused group (it sets finish but
            // leaves the group paused), and nothing runs until it is folded again.
            var state = paused ? RunState.Pause : finish ? RunState.Finish : RunState.Fold;
            string title = key == "" ? "Default group" : $"Group {key}";

            int cpus = (int)(Num(config, "cpus") ?? 0);
            var gpuIds = (config?["gpus"] as JsonObject)?
                .Where(p => Bool(p.Value, "enabled")).Select(p => p.Key).ToList() ?? [];
            var gpuNames = gpuIds.Select(GpuDescription).ToList();

            string failed = Str(g, "failed") ?? "";
            string? failedText = null;
            if (failed.Length > 0)
            {
                int lost = (int)(Num(g, "lost_wus") ?? 0);
                failedText = lost > 0 ? $"{failed} ({lost} failed in a row)" : failed;
            }

            var units = (unitsByGroup.GetValueOrDefault(key) ?? [])
                .Select(x => (view: BuildUnit(x.u, title, state, now, GpuDescription), x.i))
                .OrderBy(x => x.view.IsFoldingSlot ? 0 : 1).ThenBy(x => x.i)
                .Select(x => x.view).ToList();

            total += units.Where(u => u.CountsPpd).Sum(u => u.Ppd ?? 0);

            groups.Add(new GroupView
            {
                Key = key,
                Title = title,
                Resources = ResourcesText(cpus, gpuNames),
                ResourcesTooltip = string.Join("\n", gpuNames),
                State = state,
                FailedText = failedText,
                Units = units,
            });
        }

        RunState? all = groups.Count > 0 && groups.All(x => x.State == groups[0].State) ? groups[0].State : null;
        var allUnits = groups.SelectMany(x => x.Units).ToList();

        // Tray badge: highest priority wins.
        string? failureReason = null;
        if (groups.FirstOrDefault(x => x.Failed) is GroupView fg)
            failureReason = $"{fg.Title}: {fg.FailedText}";
        else if (allUnits.FirstOrDefault(u => u.Result is not null && FailedResults.Contains(u.Result)) is UnitView fu)
            failureReason = $"Work unit {fu.Prcg}: {fu.StatusText}";
        else if (groupKeys.FirstOrDefault(k => (Num(groupsNode[k], "failed_wus") ?? 0) > 1) is string fk)
            failureReason = $"{(fk == "" ? "Default group" : $"Group {fk}")}: " +
                            $"{(int)(Num(groupsNode[fk], "failed_wus") ?? 0)} work units failed";
        bool anyFailed = failureReason is not null;
        bool attention = allUnits.Any(u =>
            (u.Result is null && u.Retries >= AttentionRetries) || u.EtaPastDeadline);

        var badge =
            anyFailed ? TrayBadge.Failed :
            attention ? TrayBadge.Attention :
            all == RunState.Pause ? TrayBadge.Paused :
            // Teal while a Finish runs: groups pause themselves one by one as they finish.
            groups.Any(x => x.State == RunState.Finish) && groups.All(x => x.State != RunState.Fold) ? TrayBadge.Finishing :
            TrayBadge.Folding;

        return new ClientView
        {
            Connected = true,
            MachName = Str(info, "mach_name") ?? Str(info, "hostname") ?? "",
            Groups = groups,
            TotalPpd = total,
            AllState = all,
            MachineState =
                all is not null ? all :
                groups.Any(x => x.State == RunState.Finish) && groups.All(x => x.State != RunState.Fold) ? RunState.Finish :
                null,
            StateText = DescribeState(groups, all),
            Badge = badge,
            Tooltip = BuildTooltip(badge, groups, total),
            FailureReason = failureReason,
            AllStopped = all == RunState.Pause && !allUnits.Any(u => u.IsFoldingSlot),
        };
    }

    static UnitView BuildUnit(JsonObject u, string groupTitle, RunState groupState, DateTimeOffset now,
        Func<string, string> gpuDescription)
    {
        var assign = u["assignment"] as JsonObject;
        var wu = u["wu"] as JsonObject;
        string state = Str(u, "state") ?? "";
        string? result = Str(u, "result") is { Length: > 0 } r ? r.ToLowerInvariant() : null;
        var wait = Time(u, "wait");
        bool waiting = result is null && wait is not null && now < wait;
        bool paused = !string.IsNullOrEmpty(Str(u, "pause_reason")) ||
                      (groupState == RunState.Pause && state == "RUN");
        bool finishing = state == "RUN" && groupState == RunState.Finish;

        string text;
        StatusKind kind;
        if (result is not null)
        {
            text = StatusNames.GetValueOrDefault(result.ToUpperInvariant(), result);
            kind = FailedResults.Contains(result) ? StatusKind.Failed : StatusKind.Other;
        }
        else if (waiting) { text = WaitNames.GetValueOrDefault(state, "Waiting"); kind = StatusKind.Wait; }
        else if (finishing) { text = "Finishing"; kind = StatusKind.Running; }
        else if (paused) { text = "Paused"; kind = StatusKind.Paused; }
        else if (state == "RUN") { text = "Running"; kind = StatusKind.Running; }
        else if (state is "UPLOAD" or "DOWNLOAD") { text = StatusNames[state]; kind = StatusKind.Transfer; }
        else { text = StatusNames.GetValueOrDefault(state, state); kind = StatusKind.Other; }

        // Where the unit runs.
        // A unit past RUN holds no devices (Group.cpp), so fall back to what it was assigned.
        static List<string> Ids(JsonNode? n) =>
            (n as JsonArray)?.Select(x => x?.GetValue<string>()).OfType<string>().ToList() ?? [];
        var gpuIds = Ids(u["gpus"]) is { Count: > 0 } held ? held : Ids(assign?["gpus"]);
        int cpus = (int)(Num(u, "cpus") is > 0 and double c ? c : Num(assign, "cpus") ?? 0);
        string desc = gpuIds.Count > 0
            ? string.Join(", ", gpuIds.Select(gpuDescription))
            : Format.Plural(cpus, "CPU");

        // Progress bar.
        double? wuProgress = Num(u, "wu_progress");
        double transfer = Num(u, "progress") ?? 0;
        double? progress;
        string progressText;
        if (kind == StatusKind.Failed) { progress = null; progressText = ""; }
        else if (waiting)
        {
            double remaining = (wait!.Value - now).TotalSeconds;
            double delay = Num(u, "delay") ?? 0;
            progress = delay > 0 ? Math.Clamp(1 - remaining / delay, 0, 1) : 0;
            progressText = $"retry in {Format.Interval(remaining)}";
        }
        else
        {
            progress = Math.Clamp(kind == StatusKind.Transfer ? transfer : wuProgress ?? transfer, 0, 1);
            progressText = (progress.Value * 100).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }

        // Times.
        var assignTime = Time(assign, "time");
        double? deadlineSecs = assignTime is not null && Num(assign, "deadline") is double dl
            ? (assignTime.Value - now).TotalSeconds + dl : null;
        DateTimeOffset? timeoutAt = assignTime is not null && Num(assign, "timeout") is double to
            ? assignTime.Value.AddSeconds(to) : null;

        bool running = kind == StatusKind.Running;
        double? etaSecs = running ? EtaSeconds(u["eta"]) : null;
        string eta = "—", etaLong = running ? "—" : text;
        bool pastDeadline = false;
        if (etaSecs is double e)
        {
            eta = Format.Interval(e);
            etaLong = Format.LongInterval(e);
            pastDeadline = deadlineSecs is double d && d < e;
        }

        double runTime = Num(u, "run_time") ?? 0;
        if (state == "RUN" && Time(u, "start_time") is DateTimeOffset start)
            runTime += Math.Max(0, (now - start).TotalSeconds);
        string tpf = wuProgress is > 0 && runTime > 0 ? Format.LongInterval(runTime / (wuProgress.Value * 100)) : "unknown";

        int retries = (int)(Num(u, "retries") ?? 0);
        string? retryText = retries > 0 && result is null
            ? waiting ? $"Retries: {retries} · next in {Format.Interval((wait!.Value - now).TotalSeconds)}" : $"Retries: {retries}"
            : null;

        string project = Num(assign, "project") is double p ? ((long)p).ToString(CultureInfo.InvariantCulture) : "—";
        string prcg = wu is not null && Num(wu, "run") is double run
            ? $"{project} ({(long)run}, {(long)(Num(wu, "clone") ?? 0)}, {(long)(Num(wu, "gen") ?? 0)})"
            : project;

        return new UnitView
        {
            Id = Str(u, "id") ?? Num(u, "number")?.ToString(CultureInfo.InvariantCulture) ?? "",
            Group = Str(u, "group") ?? "",
            Project = project,
            Prcg = prcg,
            StatusText = text,
            Kind = kind,
            Description = desc,
            Progress = progress,
            ProgressText = progressText,
            Eta = eta,
            EtaLong = etaLong,
            EtaPastDeadline = pastDeadline,
            Ppd = running ? Num(u, "ppd") ?? 0 : null,
            CountsPpd = running && groupState != RunState.Pause,
            Tpf = tpf,
            Timeout = timeoutAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "—",
            TimeoutPassed = timeoutAt is not null && timeoutAt < now,
            Retries = retries,
            RetryText = retryText,
            Result = result,
            Finishing = kind == StatusKind.Running && finishing,
            IsFoldingSlot = result is null && state is "ASSIGN" or "DOWNLOAD" or "CORE" or "RUN",
        };
    }

    /// <summary>8 CPUs · GTX 1050 Ti · 2 GPUs · 6 CPUs + 1 GPU · no CPUs or GPUs.</summary>
    public static string ResourcesText(int cpus, IReadOnlyList<string> gpuNames)
    {
        string? c = cpus > 0 ? Format.Plural(cpus, "CPU") : null;
        string? g = gpuNames.Count switch
        {
            0 => null,
            1 when c is null => Format.ShortGpuName(gpuNames[0]),
            _ => Format.Plural(gpuNames.Count, "GPU"),
        };
        return (c, g) switch
        {
            (null, null) => "no CPUs or GPUs",
            (null, _) => g!,
            (_, null) => c,
            _ => $"{c} + {g}",
        };
    }

    static string DescribeState(List<GroupView> groups, RunState? all)
    {
        if (groups.Count == 0) return "No resource groups";
        if (groups.All(g => g.Failed && g.State == RunState.Pause))
            return "Paused by client · too many failed units";
        if (all is RunState a && !groups.Any(g => g.Failed))
            return a switch { RunState.Fold => "Running", RunState.Pause => "Paused", _ => "Finishing" };

        int fold = groups.Count(g => g.State == RunState.Fold);
        int finish = groups.Count(g => g.State == RunState.Finish);
        int failed = groups.Count(g => g.State == RunState.Pause && g.Failed);
        int paused = groups.Count(g => g.State == RunState.Pause && !g.Failed);
        var parts = new List<string>();
        if (fold > 0) parts.Add($"{fold} folding");
        if (finish > 0) parts.Add($"{finish} finishing");
        if (paused > 0) parts.Add($"{paused} paused");
        if (failed > 0) parts.Add($"{failed} failed");
        string head = fold + finish > 0 ? "Running" : "Paused";
        return parts.Count == 1 ? head : $"{head} · {string.Join(", ", parts)}";
    }

    static string BuildTooltip(TrayBadge badge, List<GroupView> groups, double total)
    {
        string word = badge switch
        {
            TrayBadge.Failed => "Failed",
            TrayBadge.Attention => "Needs attention",
            TrayBadge.Paused => "Paused",
            TrayBadge.Finishing => "Finishing",
            _ => "Folding",
        };
        // Short on purpose: Windows cuts tray tooltips at 127 characters, so a line per
        // unit doesn't fit on a machine with several slots. Details are in the window.
        var units = groups.SelectMany(g => g.Units).ToList();
        int slots = units.Count(u => u.IsFoldingSlot);
        int folding = units.Count(u => u.IsFoldingSlot && u.Kind == StatusKind.Running);
        int waiting = units.Count(u => u.Kind == StatusKind.Wait);

        string text = $"fah-tray · {word}\n{Format.Number(total)} PPD";
        if (slots > 0) text += $" · {folding} of {slots} folding";
        if (waiting > 0) text += $"\n{waiting} upload{(waiting == 1 ? "" : "s")} waiting";
        return text.Length <= 127 ? text : text[..127];
    }

    static double? EtaSeconds(JsonNode? eta)
    {
        if (eta is not JsonValue v) return null;
        if (v.GetValueKind() == JsonValueKind.Number) return Math.Max(0, v.GetValue<double>());
        return v.TryGetValue<string>(out var s) ? Format.ParseInterval(s) is double d ? Math.Max(0, d) : null : null;
    }

    // JSON helpers that tolerate missing or oddly typed fields.
    static string? Str(JsonNode? n, string key) =>
        (n as JsonObject)?[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static double? Num(JsonNode? n, string key)
    {
        if ((n as JsonObject)?[key] is not JsonValue v) return null;
        if (v.GetValueKind() == JsonValueKind.Number) return v.GetValue<double>();
        return v.TryGetValue<string>(out var s) &&
               double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    static bool Bool(JsonNode? n, string key) =>
        (n as JsonObject)?[key] is JsonValue v && v.GetValueKind() == JsonValueKind.True;

    static DateTimeOffset? Time(JsonNode? n, string key) =>
        Str(n, key) is { Length: > 0 } s &&
        DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;
}
