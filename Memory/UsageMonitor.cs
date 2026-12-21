using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Kovaram.Memory;

internal readonly record struct HardwareUsage(int? Cpu, int? Gpu, IReadOnlyDictionary<uint, double>? GpuProcesses = null);

internal sealed class UsageMonitor : IDisposable
{
    private const uint MoreData = 0x800007D2;
    private const uint FormatDouble = 0x200;
    private readonly object _gate = new();
    private QueryHandle? _query;
    private nint _cpu;
    private nint _gpu;
    private bool _disposed;

    public HardwareUsage Sample(bool includeGpuProcesses = false)
    {
        lock (_gate)
        {
            if (_disposed) return default;
            if (_query is null)
            {
                if (PdhOpenQueryW(null, 0, out _query) != 0) return default;
                PdhAddEnglishCounterW(_query, @"\Processor Information(_Total)\% Processor Time", 0, out _cpu);
                PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _gpu);
            }

            if (_query.IsInvalid || PdhCollectQueryData(_query) != 0) return default;
            int? cpu = _cpu != 0 && PdhGetFormattedCounterValue(_cpu, FormatDouble, 0, out var value) == 0 &&
                value.IsValid ? Percent(value.Value) : null;
            Dictionary<uint, double>? processes = includeGpuProcesses ? new() : null;
            return new(cpu, ReadGpu(processes), processes);
        }
    }

    private int? ReadGpu(Dictionary<uint, double>? processes)
    {
        uint bytes = 0;
        if (_gpu == 0 || PdhGetFormattedCounterArrayW(_gpu, FormatDouble, ref bytes, out _, 0) != MoreData ||
            bytes == 0 || bytes > 16 * 1024 * 1024) return null;

        nint buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            if (PdhGetFormattedCounterArrayW(_gpu, FormatDouble, ref bytes, out uint count, buffer) != 0)
                return null;
            var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            int stride = Marshal.SizeOf<CounterItem>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + i * stride);
                if (!item.Value.IsValid) continue;
                string? name = Marshal.PtrToStringUni(item.Name);
                if (name is null) continue;
                int adapter = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                int type = name.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
                if (adapter < 0 || type <= adapter) continue;

                // Sum process instances per engine, then show the busiest engine across adapters.
                string engine = name[adapter..type];
                double utilization = Math.Max(0, item.Value.Value);
                engines[engine] = engines.GetValueOrDefault(engine) + utilization;
                if (processes is not null && utilization > 0 && adapter > 4 &&
                    name.StartsWith("pid_", StringComparison.OrdinalIgnoreCase) &&
                    uint.TryParse(name.AsSpan(4, adapter - 4), out uint pid))
                    processes[pid] = Math.Max(processes.GetValueOrDefault(pid), utilization);
            }
            return engines.Count == 0 ? null : Percent(engines.Values.Max());
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static int Percent(double value) => (int)Math.Round(Math.Clamp(value, 0, 100));

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _query?.Dispose();
        }
    }

    private sealed class QueryHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public QueryHandle() : base(ownsHandle: true) { }
        protected override bool ReleaseHandle() => PdhCloseQuery(handle) == 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue
    {
        public uint Status;
        public double Value;
        public readonly bool IsValid => Status is 0 or 1 && double.IsFinite(Value);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public nint Name;
        public CounterValue Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(string? source, nuint data, out QueryHandle query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounterW(QueryHandle query, string path, nuint data, out nint counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(QueryHandle query);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bytes, out uint count, nint buffer);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(nint query);
}
