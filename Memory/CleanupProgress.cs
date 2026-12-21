using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Kovaram.Memory;

internal enum CleanupState { Running, Completed, Failed }

internal readonly record struct CleanupSample(long UsedBytes, long AvailableBytes, long StandbyBytes)
{
    public static CleanupSample Read()
    {
        var memory = MemoryReader.QueryMemoryStatus();
        var lists = MemoryReader.QueryMemoryLists();
        long available = memory.Valid ? (long)memory.AvailPhys : -1;
        return new(memory.Valid ? Math.Max(0, (long)memory.TotalPhys - available) : -1, available,
            lists.Valid ? lists.Standby * Environment.SystemPageSize : -1);
    }
}

internal readonly record struct CleanupProgress(int Step, CleanupState State, CleanupSample Memory);

internal static class CleanupPipe
{
    public const string Switch = "--progress-pipe";
    private const int FrameSize = 32;

    public static NamedPipeServerStream Open(Guid id)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        var user = identity.User ?? throw new InvalidOperationException("Windows user is unavailable.");
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(Name(id), PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 0, security);
    }

    public static async Task Receive(NamedPipeServerStream server, int helperId, Action<CleanupProgress> report, CancellationToken token)
    {
        try
        {
            await server.WaitForConnectionAsync(token).ConfigureAwait(false);
            if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid) || pid != (uint)helperId) return;
            byte[] frame = new byte[FrameSize];
            while (await server.ReadAtLeastAsync(frame, FrameSize, throwOnEndOfStream: false, token).ConfigureAwait(false) == FrameSize)
            {
                int step = BinaryPrimitives.ReadInt32LittleEndian(frame);
                var state = (CleanupState)BinaryPrimitives.ReadInt32LittleEndian(frame.AsSpan(4));
                if (step is < 0 or >= 5 || !Enum.IsDefined(state)) return;
                report(new(step, state, new CleanupSample(BinaryPrimitives.ReadInt64LittleEndian(frame.AsSpan(8)),
                    BinaryPrimitives.ReadInt64LittleEndian(frame.AsSpan(16)), BinaryPrimitives.ReadInt64LittleEndian(frame.AsSpan(24)))));
            }
        }
        catch (IOException) { }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public static int RunWorker(Guid id, EmptyKind? kind)
    {
        if (!Interop.Nt.IsElevated) return MemoryActions.Unavailable;
        using var pipe = new NamedPipeClientStream(".", Name(id), PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Identification);
        try { pipe.Connect(1500); }
        catch (TimeoutException) { }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
        using var writer = pipe.IsConnected ? new BinaryWriter(pipe) : null;
        return MemoryActions.RunSteps(kind, MemoryActions.Run, writer is null ? null : update =>
        {
            try
            {
                writer.Write(update.Step);
                writer.Write((int)update.State);
                writer.Write(update.Memory.UsedBytes);
                writer.Write(update.Memory.AvailableBytes);
                writer.Write(update.Memory.StandbyBytes);
                writer.Flush();
            }
            catch (IOException) { }
        });
    }

    private static string Name(Guid id) => $"KovaRam.Cleanup.{id:N}";

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);
}
