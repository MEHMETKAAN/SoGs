using System.Security.Principal;
using Microsoft.Win32;

namespace SoGs.Core;

public enum AutostartStatus
{
    Disabled,
    Enabled,
    DisabledByWindows,
    StalePath,
}

internal interface IAutostartStore
{
    string? ReadRunValue(string valueName);
    void WriteRunValue(string valueName, string value);
    void DeleteRunValue(string valueName);
    byte[]? ReadApprovedBytes(string valueName);
    void WriteApprovedBytes(string valueName, byte[] value);
    void DeleteApprovedValue(string valueName);
}

internal sealed class RegistryAutostartStore : IAutostartStore
{
    public static readonly RegistryAutostartStore Instance = new();

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public string? ReadRunValue(string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(valueName) as string;
    }

    public void WriteRunValue(string valueName, string value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
        key?.SetValue(valueName, value, RegistryValueKind.String);
    }

    public void DeleteRunValue(string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    public byte[]? ReadApprovedBytes(string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath, writable: false);
        return key?.GetValue(valueName) as byte[];
    }

    public void WriteApprovedBytes(string valueName, byte[] value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath, writable: true);
        key?.SetValue(valueName, value, RegistryValueKind.Binary);
    }

    public void DeleteApprovedValue(string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }
}

public static class Autostart
{
    internal const string DefaultValueName = "SoGs";

    // Official Windows 10/11 StartupApproved enabled marker (even first byte = enabled, odd = disabled).
    private static readonly byte[] ApprovedEnabledBytes =
        { 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };

    public static bool IsEnabled() =>
        GetStatus() == AutostartStatus.Enabled;

    public static AutostartStatus GetStatus() =>
        GetStatusCore(RegistryAutostartStore.Instance, DefaultValueName, File.Exists);

    internal static AutostartStatus GetStatusCore(
        IAutostartStore store,
        string valueName = DefaultValueName,
        Func<string, bool>? fileExists = null)
    {
        try
        {
            string? regPath = ExtractExecutablePath(store.ReadRunValue(valueName));
            if (string.IsNullOrWhiteSpace(regPath))
                return AutostartStatus.Disabled;

            if (!IsStartupApprovedBytes(store.ReadApprovedBytes(valueName)))
                return AutostartStatus.DisabledByWindows;

            bool exists = (fileExists ?? File.Exists)(regPath);
            return exists ? AutostartStatus.Enabled : AutostartStatus.StalePath;
        }
        catch (Exception ex)
        {
            Log.Error("Autostart.GetStatus", ex);
            return AutostartStatus.Disabled;
        }
    }

    public static string? GetRegisteredExePath() =>
        GetRegisteredExePathCore(RegistryAutostartStore.Instance, DefaultValueName);

    internal static string? GetRegisteredExePathCore(IAutostartStore store, string valueName = DefaultValueName)
    {
        try
        {
            return ExtractExecutablePath(store.ReadRunValue(valueName));
        }
        catch (Exception ex)
        {
            Log.Error("Autostart.GetRegisteredExePath", ex);
            return null;
        }
    }

    public static void SetEnabled(bool enabled, string? exePath = null) =>
        SetEnabledCore(enabled, exePath, RegistryAutostartStore.Instance, DefaultValueName);

    internal static void SetEnabledCore(
        bool enabled,
        string? exePath,
        IAutostartStore store,
        string valueName = DefaultValueName)
    {
        try
        {
            if (enabled)
            {
                string rawPath = exePath ?? Environment.ProcessPath ?? "";
                if (string.IsNullOrWhiteSpace(rawPath)) return;
                string fullPath = Path.GetFullPath(rawPath);

                // Refuse to point HKCU\Run at an ephemeral %TEMP% path (e.g. launched directly inside Portable.zip)
                // because Windows/WinRAR deletes %TEMP% extractions on exit/reboot, leaving a silently dead autostart.
                if (IsInsideTempDirectory(fullPath))
                {
                    Log.Write("Autostart skipped: SoG's is running from a temporary directory; extract SoGs.exe to a permanent folder first.");
                    return;
                }

                store.WriteRunValue(valueName, $"\"{fullPath}\"");

                // Clear any Windows Task Manager disable flag (0x03) in StartupApproved\Run so Windows actually runs it.
                var existingApproval = store.ReadApprovedBytes(valueName);
                if (existingApproval is not null && !IsStartupApprovedBytes(existingApproval))
                    store.WriteApprovedBytes(valueName, ApprovedEnabledBytes);

                Log.Write($"Autostart enabled -> \"{fullPath}\".");

                if (IsRunningElevated())
                    Log.Write("Autostart note: SoG's is currently running as Administrator; Windows UAC blocks elevated apps from launching via HKCU\\Run at logon.");
            }
            else
            {
                store.DeleteRunValue(valueName);
                store.DeleteApprovedValue(valueName);
                Log.Write("Autostart disabled.");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Autostart.SetEnabled", ex);
        }
    }

    /// <summary>
    /// Automatically repairs a stale or moved Run entry on startup (for example when a user moves SoGs.exe
    /// out of Downloads or downloads a newer versioned filename like SoGs-v1.3.0-Lightweight.exe).
    /// Respects an explicit Windows Task Manager disable (StartupApproved\Run) without overriding it.
    /// </summary>
    public static bool SyncOnStartup(string? currentExePath = null) =>
        SyncOnStartupCore(currentExePath, RegistryAutostartStore.Instance, DefaultValueName, File.Exists);

    internal static bool SyncOnStartupCore(
        string? currentExePath,
        IAutostartStore store,
        string valueName = DefaultValueName,
        Func<string, bool>? fileExists = null)
    {
        try
        {
            string? regPath = ExtractExecutablePath(store.ReadRunValue(valueName));
            if (string.IsNullOrWhiteSpace(regPath))
                return false;

            if (!IsStartupApprovedBytes(store.ReadApprovedBytes(valueName)))
            {
                Log.Write("Autostart entry exists but is disabled in Windows Task Manager (StartupApproved\\Run).");
                return false;
            }

            string rawCurrent = currentExePath ?? Environment.ProcessPath ?? "";
            if (string.IsNullOrWhiteSpace(rawCurrent))
                return false;

            string currentFull = Path.GetFullPath(rawCurrent);
            string regFull;
            try { regFull = Path.GetFullPath(regPath); }
            catch { regFull = regPath; }

            if (string.Equals(regFull, currentFull, StringComparison.OrdinalIgnoreCase))
                return false;

            // Never point HKCU\Run at an ephemeral %TEMP% path (e.g. opened directly inside a .zip preview).
            if (IsInsideTempDirectory(currentFull))
                return false;

            store.WriteRunValue(valueName, $"\"{currentFull}\"");
            Log.Write($"Autostart path auto-repaired: \"{regPath}\" -> \"{currentFull}\".");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Autostart.SyncOnStartup", ex);
            return false;
        }
    }

    internal static string? ExtractExecutablePath(string? rawCommand)
    {
        if (string.IsNullOrWhiteSpace(rawCommand)) return null;
        string s = rawCommand.Trim();
        if (s.StartsWith('"'))
        {
            int endQuote = s.IndexOf('"', 1);
            if (endQuote > 1)
                return s[1..endQuote].Trim();
            return s.Trim('"').Trim();
        }

        int exeIdx = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx >= 0)
            return s[..(exeIdx + 4)].Trim();

        return s;
    }

    internal static bool IsStartupApprovedBytes(byte[]? raw)
    {
        if (raw is null || raw.Length == 0) return true;
        // Windows Explorer StartupApproved convention: bit 0 == 0 (0x02/0x06) means enabled; bit 0 == 1 (0x03/0x07) means disabled.
        return (raw[0] & 0x01) == 0;
    }

    internal static bool IsInsideTempDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            string full = Path.GetFullPath(path);
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsRunningElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
