using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Kovaram.Interop;

/// <summary>Constantes et appels NT utilisés par l'outil.</summary>
internal static class Nt
{
    public const int SystemBasicInformation = 0;
    public const int SystemProcessInformation = 5;
    public const int SystemFileCacheInformation = 0x15; // 21
    public const int SystemSuperfetchInformation = 0x4F; // 79
    public const int SystemMemoryListInformation = 0x50; // 80

    public const int SuperfetchPfnQuery = 6;
    public const int SuperfetchPrivSourceQuery = 8;
    public const int SuperfetchMemoryRangesQuery = 17;

    public const uint SuperfetchMagic = 0x6B756843; // « Chuk » en mémoire (vérifié sur 26200)
    public const uint SuperfetchVersion = 45;

    public const int MemoryEmptyWorkingSets = 2;
    public const int MemoryFlushModifiedList = 3;
    public const int MemoryPurgeStandbyList = 4;
    public const int MemoryPurgeLowPriorityStandbyList = 5;

    public const int SeIncreaseQuotaPrivilege = 5;
    public const int SeProfileSingleProcessPrivilege = 13;
    public const int SeDebugPrivilege = 20;

    public const uint StatusSuccess = 0;
    public const uint StatusBufferTooSmall = 0xC0000023;
    public const uint StatusInfoLengthMismatch = 0xC0000004;
    public const uint StatusAccessDenied = 0xC0000022;
    public const uint StatusPrivilegeNotHeld = 0xC0000061;
    public const uint StatusInvalidParameter = 0xC000000D;
    public const uint StatusBufferOverflow = 0x80000005;

    [DllImport("ntdll.dll")]
    public static extern int NtQuerySystemInformation(int systemInformationClass, IntPtr systemInformation,
        int systemInformationLength, out int returnLength);

    [DllImport("ntdll.dll")]
    public static extern int NtSetSystemInformation(int systemInformationClass, IntPtr systemInformation,
        int systemInformationLength);

    [DllImport("ntdll.dll")]
    public static extern int RtlAdjustPrivilege(int privilege, [MarshalAs(UnmanagedType.U1)] bool enable,
        [MarshalAs(UnmanagedType.U1)] bool forThread, [MarshalAs(UnmanagedType.U1)] out bool oldValue);

    [DllImport("ntdll.dll")]
    public static extern int NtOpenFile(out IntPtr fileHandle, uint desiredAccess,
        ref ObjectAttributes objectAttributes, out IoStatusBlock ioStatusBlock, uint shareAccess, uint openOptions);

    [DllImport("ntdll.dll")]
    public static extern int NtDeviceIoControlFile(IntPtr fileHandle, IntPtr eventHandle, IntPtr apcRoutine,
        IntPtr apcContext, out IoStatusBlock ioStatusBlock, uint ioControlCode, IntPtr inputBuffer,
        int inputBufferLength, IntPtr outputBuffer, int outputBufferLength);

    [DllImport("ntdll.dll")]
    public static extern int NtClose(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protect);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool VirtualFree(IntPtr address, UIntPtr size, uint freeType);

    [DllImport("psapi.dll", SetLastError = true)]
    public static extern bool GetPerformanceInfo(out PerformanceInformation info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetSystemFileCacheSize(UIntPtr minimumFileCacheSize,
        UIntPtr maximumFileCacheSize, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);

    public const uint MemCommit = 0x1000;
    public const uint MemReserve = 0x2000;
    public const uint MemRelease = 0x8000;
    public const uint PageReadWrite = 0x04;

    public static bool IsSuccess(int status) => status >= 0;

    public static string StatusName(int status)
    {
        uint s = unchecked((uint)status);
        return s switch
        {
            StatusSuccess => "STATUS_SUCCESS",
            StatusBufferTooSmall => "STATUS_BUFFER_TOO_SMALL",
            StatusInfoLengthMismatch => "STATUS_INFO_LENGTH_MISMATCH",
            StatusAccessDenied => "STATUS_ACCESS_DENIED",
            StatusPrivilegeNotHeld => "STATUS_PRIVILEGE_NOT_HELD",
            StatusInvalidParameter => "STATUS_INVALID_PARAMETER",
            StatusBufferOverflow => "STATUS_BUFFER_OVERFLOW",
            0xC0000017 => "STATUS_NO_MEMORY",
            0xC0000002 => "STATUS_NOT_IMPLEMENTED",
            0xC0000010 => "STATUS_INVALID_DEVICE_REQUEST",
            0xC0000355 => "STATUS_DS_VERSION_CHECK_FAILURE",
            _ => $"0x{s:X8}",
        };
    }

    public static bool IsElevated
    {
        get
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Active un privilège. Retourne le NTSTATUS.</summary>
    public static int EnablePrivilege(int privilege)
    {
        int status = RtlAdjustPrivilege(privilege, true, false, out _);
        return status;
    }

    public static (bool Ok, string Details) EnableRequiredPrivileges()
    {
        var parts = new List<string>();
        bool ok = true;
        foreach (var (id, name) in new[]
                 {
                     (SeProfileSingleProcessPrivilege, "SeProfileSingleProcessPrivilege"),
                     (SeDebugPrivilege, "SeDebugPrivilege"),
                     (SeIncreaseQuotaPrivilege, "SeIncreaseQuotaPrivilege"),
                 })
        {
            int st = EnablePrivilege(id);
            if (!IsSuccess(st))
            {
                ok = false;
                parts.Add($"{name}: {StatusName(st)}");
            }
        }

        return (ok, string.Join(", ", parts));
    }

    public static IntPtr Alloc(int bytes)
    {
        if (bytes <= 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        IntPtr p = VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)bytes, MemCommit | MemReserve, PageReadWrite);
        if (p == IntPtr.Zero)
            throw new OutOfMemoryException($"VirtualAlloc({bytes}) a échoué : {Marshal.GetLastWin32Error()}");
        return p;
    }

    public static void Free(IntPtr p)
    {
        if (p != IntPtr.Zero)
            VirtualFree(p, UIntPtr.Zero, MemRelease);
    }

    public static string ReadUnicodeString(IntPtr address, int maxChars = 4096)
    {
        if (address == IntPtr.Zero) return "";
        return Marshal.PtrToStringUni(address, maxChars)?.TrimEnd('\0') ?? "";
    }

    public static string ReadAnsi(IntPtr address, int maxBytes = 4096)
    {
        if (address == IntPtr.Zero) return "";
        var bytes = new byte[maxBytes];
        int n = 0;
        while (n < maxBytes)
        {
            byte b = Marshal.ReadByte(address, n);
            if (b == 0) break;
            bytes[n++] = b;
        }
        return System.Text.Encoding.Default.GetString(bytes, 0, n);
    }

    public static string FormatBytes(ulong bytes)
    {
        string[] units = L.En ? new[] { "B", "KB", "MB", "GB", "TB", "PB" } : new[] { "o", "Ko", "Mo", "Go", "To", "Po" };
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        string number = v.ToString(u == 0 ? "0" : "0.##", System.Globalization.CultureInfo.InvariantCulture);
        return $"{(L.En ? number : number.Replace('.', ','))} {units[u]}";
    }

    public static string FormatPages(long pages, int pageSize = 4096)
    {
        if (pages == 0) return "0";
        double bytes = pages * (double)pageSize;
        return $"{pages:N0} ({FormatBytes((ulong)bytes)})";
    }

    public const uint FileInfoIoctlEnumerate = 0x22000F;
    public const uint FileInfoDesiredAccess = 1179785; // 0x120089

    public static int OpenFileInfoDevice(out IntPtr handle)
    {
        handle = IntPtr.Zero;
        const string device = @"\Device\FileInfo";
        IntPtr nameBuffer = Marshal.StringToHGlobalUni(device);
        IntPtr usBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
        try
        {
            var us = new UnicodeString
            {
                Length = (ushort)(device.Length * 2),
                MaximumLength = (ushort)((device.Length + 1) * 2),
                Buffer = nameBuffer,
            };
            Marshal.StructureToPtr(us, usBuffer, false);
            var oa = new ObjectAttributes
            {
                Length = Marshal.SizeOf<ObjectAttributes>(),
                RootDirectory = IntPtr.Zero,
                ObjectName = usBuffer,
                Attributes = 0x40, // OBJ_CASE_INSENSITIVE
                SecurityDescriptor = IntPtr.Zero,
                SecurityQualityOfService = IntPtr.Zero,
            };
            uint access = FileInfoDesiredAccess;
            return NtOpenFile(out handle, access, ref oa, out _, 7, 0x20);
        }
        finally
        {
            Marshal.FreeHGlobal(usBuffer);
            Marshal.FreeHGlobal(nameBuffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ObjectAttributes
    {
        public int Length;
        public IntPtr RootDirectory;
        public IntPtr ObjectName;
        public uint Attributes;
        public IntPtr SecurityDescriptor;
        public IntPtr SecurityQualityOfService;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IoStatusBlock
    {
        public IntPtr Status;
        public IntPtr Information;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PerformanceInformation
    {
        public uint cb;
        public UIntPtr CommitTotal;
        public UIntPtr CommitLimit;
        public UIntPtr CommitPeak;
        public UIntPtr PhysicalTotal;
        public UIntPtr PhysicalAvailable;
        public UIntPtr SystemCache;
        public UIntPtr KernelTotal;
        public UIntPtr KernelPaged;
        public UIntPtr KernelNonpaged;
        public UIntPtr PageSize;
        public UIntPtr HandleCount;
        public UIntPtr ProcessCount;
        public UIntPtr ThreadCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }
}
