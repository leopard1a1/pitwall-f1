using System.Runtime.InteropServices;

namespace PitWall.Desktop;

/// <summary>
/// Detects whether this process is running at Low integrity (for example from a sandboxed
/// workspace). Windows may then refuse tray registration; the console shows a warning only
/// in that situation, never for normal launches.
/// </summary>
internal static class ProcessIntegrity
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x8;
    private const int TokenIntegrityLevel = 25;

    public static bool IsRestricted
    {
        get
        {
            var process = OpenProcess(ProcessQueryLimitedInformation, false, (uint)Environment.ProcessId);
            if (process == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                if (!OpenProcessToken(process, TokenQuery, out var token))
                {
                    return false;
                }

                try
                {
                    var size = 64;
                    var buffer = Marshal.AllocHGlobal(size);
                    try
                    {
                        if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, size, out _))
                        {
                            return false;
                        }

                        var sid = Marshal.ReadIntPtr(buffer);
                        var count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                        var integrityRid = Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(count - 1)));
                        return integrityRid < 0x2000;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
                finally
                {
                    CloseHandle(token);
                }
            }
            finally
            {
                CloseHandle(process);
            }
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length, out int returned);

    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);

    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
