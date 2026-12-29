using System.Runtime.InteropServices;

namespace ClaudeWidget.Core.Sessions;

/// <summary>Migawka procesu potrzebna do rozpoznania, czy PID z pliku stanu to wciąż ta sama sesja.</summary>
public sealed record ProcessSnapshot(string Name, long? StartTimeMs);

/// <summary>Rodzic procesu; <see cref="Name"/> null — proces, który go uruchomił, już nie działa.</summary>
public sealed record ParentSnapshot(string? Name);

/// <summary>
/// Dostęp do listy procesów — osobny interfejs, żeby dało się podstawić fałszywe procesy w testach
/// (PID żywy/martwy/ponownie użyty) bez uruchamiania prawdziwych procesów.
/// </summary>
public interface IProcessProbe
{
    /// <summary>Migawka procesu o danym PID, albo null, gdy proces nie istnieje.</summary>
    ProcessSnapshot? Get(int pid);

    /// <summary>Rodzic procesu albo null, gdy nie da się go ustalić.</summary>
    ParentSnapshot? GetParent(int pid) => null;
}

/// <summary>Prawdziwe procesy systemowe przez System.Diagnostics.Process.</summary>
public sealed class SystemProcessProbe : IProcessProbe
{
    private const uint ProcessQueryLimitedInformation = 0x1000;

    public ParentSnapshot? GetParent(int pid)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var handle = OpenProcess(ProcessQueryLimitedInformation, 0, pid);
        if (handle == 0) return null;
        int parentPid;
        try
        {
            var info = default(BasicInformation);
            if (NtQueryInformationProcess(handle, 0, ref info, Marshal.SizeOf<BasicInformation>(), 0) != 0) return null;
            parentPid = (int)info.ParentPid;
        }
        finally
        {
            _ = CloseHandle(handle);
        }
        // Windows nie zmienia PID rodzica po jego śmierci, więc ten numer mógł dostać ktoś inny —
        // prawdziwy rodzic wystartował przed dzieckiem.
        var parent = Get(parentPid);
        if (parent is null) return new ParentSnapshot(null);
        return Get(pid)?.StartTimeMs is long child && parent.StartTimeMs is long started && started > child
            ? new ParentSnapshot(null)
            : new ParentSnapshot(parent.Name);
    }

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(uint desiredAccess, int inheritHandle, int processId);

    [DllImport("kernel32.dll")]
    private static extern int CloseHandle(nint handle);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(nint process, int informationClass, ref BasicInformation information, int length, nint returnLength);

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInformation
    {
        public nint ExitStatus;
        public nint PebBaseAddress;
        public nint AffinityMask;
        public nint BasePriority;
        public nint UniqueProcessId;
        public nint ParentPid;
    }

    public ProcessSnapshot? Get(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            long? startMs;
            try
            {
                startMs = new DateTimeOffset(process.StartTime.ToUniversalTime()).ToUnixTimeMilliseconds();
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                // Dostęp do StartTime bywa odmówiony (np. proces innego użytkownika); traktuje się
                // to jak brak informacji, nie jak zamkniętą sesję.
                startMs = null;
            }
            return new ProcessSnapshot(process.ProcessName, startMs);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }
}
