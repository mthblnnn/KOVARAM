using System.ComponentModel;
using System.Diagnostics;
using Kovaram.Interop;

namespace Kovaram.Memory;

public enum EmptyKind
{
    WorkingSets,
    SystemWorkingSet,
    ModifiedPageList,
    StandbyList,
    Priority0StandbyList,
}

public readonly record struct ActionResult(bool Ok, string Message, int Status = 0);

/// <summary>Actions du menu Empty : équivalentes aux commandes -Ew/-Es/-Em/-Et/-E0.</summary>
public static class MemoryActions
{
    private static readonly (EmptyKind Kind, string Switch)[] Commands =
    [
        (EmptyKind.WorkingSets, "-ew"),
        (EmptyKind.SystemWorkingSet, "-es"),
        (EmptyKind.ModifiedPageList, "-em"),
        (EmptyKind.StandbyList, "-et"),
        (EmptyKind.Priority0StandbyList, "-e0"),
    ];
    private static readonly EmptyKind[] CleanupOrder =
    [
        EmptyKind.WorkingSets, EmptyKind.SystemWorkingSet, EmptyKind.ModifiedPageList,
        EmptyKind.Priority0StandbyList, EmptyKind.StandbyList,
    ];
    internal const string CleanupSwitch = "--full-cleanup";
    internal const int Unavailable = 64;

    internal static int RunSequence() => Nt.IsElevated ? RunSequence(Run) : Unavailable;

    internal static int RunSequence(Func<EmptyKind, ActionResult> run) => RunSteps(null, run);

    internal static IReadOnlyList<EmptyKind> Steps(EmptyKind? kind) => kind is { } single ? [single] : CleanupOrder;

    internal static int RunSteps(EmptyKind? kind, Func<EmptyKind, ActionResult> run, Action<CleanupProgress>? report = null)
    {
        var steps = Steps(kind);
        int failures = 0;
        for (int step = 0; step < steps.Count; step++)
        {
            report?.Invoke(new(step, CleanupState.Running, CleanupSample.Read()));
            bool ok = run(steps[step]).Ok;
            if (!ok) failures |= 1 << step;
            report?.Invoke(new(step, ok ? CleanupState.Completed : CleanupState.Failed, CleanupSample.Read()));
        }
        return failures;
    }

    private static string DescribeSequence(int result)
    {
        if (result < 0 || result >= 1 << CleanupOrder.Length) return "Full cleanup could not run.";
        if (result == 0) return "Full cleanup complete · 5 of 5 commands succeeded.";
        var failed = CleanupOrder.Where((_, step) => (result & (1 << step)) != 0).Select(Name);
        return "Windows declined: " + string.Join(", ", failed) + ".";
    }

    public static ActionResult Run(EmptyKind kind)
    {
        var r = Cleaner.Run(kind);
        string freed = r.FreedBytes > 0 ? $" (+{Nt.FormatBytes((ulong)r.FreedBytes)})" : "";
        return new ActionResult(r.Ok, r.Message + freed);
    }

    public static string Name(EmptyKind kind) => Cleaner.Name(kind);

    internal static string RunInteractive(EmptyKind? kind = null, Action<CleanupProgress>? report = null)
    {
        using var gate = new Mutex(false, @"Local\Kovaram.Optimize.v2");
        try
        {
            if (!gate.WaitOne(0)) return "Another memory operation is in progress.";
        }
        catch (AbandonedMutexException) { }

        try
        {
            if (Nt.IsElevated && report is null) return kind is { } single ? Run(single).Message : DescribeSequence(RunSequence());
            if (Nt.IsElevated) return Describe(kind, RunSteps(kind, Run, report));
            var cli = kind.HasValue ? Commands.Single(command => command.Kind == kind).Switch : CleanupSwitch;
            Guid id = Guid.NewGuid();
            using var server = report is null ? null : CleanupPipe.Open(id);
            var start = new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" };
            start.ArgumentList.Add(cli);
            if (server is not null)
            {
                start.ArgumentList.Add(CleanupPipe.Switch);
                start.ArgumentList.Add(id.ToString("N"));
            }
            using var helper = Process.Start(start);
            if (helper is null) return "The memory command could not start.";
            using var receiveCancellation = new CancellationTokenSource();
            Task? receiver = server is null ? null : CleanupPipe.Receive(server, helper.Id, report!, receiveCancellation.Token);
            helper.WaitForExit();
            if (receiver is not null && !receiver.Wait(TimeSpan.FromSeconds(1)))
            {
                receiveCancellation.Cancel();
                receiver.GetAwaiter().GetResult();
            }
            return Describe(kind, helper.ExitCode);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return kind.HasValue ? $"{Name(kind.Value)} cancelled." : "Full cleanup cancelled.";
        }
        finally { gate.ReleaseMutex(); }
    }

    private static string Describe(EmptyKind? kind, int result) => kind is not { } single
        ? DescribeSequence(result)
        : result == 0 ? $"{Name(single)} completed." : $"{Name(single)} failed (exit code {result}).";

    public static bool TryParseSwitch(string arg, out EmptyKind kind)
    {
        string option = arg.Trim().ToLowerInvariant();
        if (option.StartsWith('/')) option = "-" + option[1..];
        foreach (var command in Commands)
        {
            if (command.Switch != option) continue;
            kind = command.Kind;
            return true;
        }
        kind = default;
        return false;
    }
}
