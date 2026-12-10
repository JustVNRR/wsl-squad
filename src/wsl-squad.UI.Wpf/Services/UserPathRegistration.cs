using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;

using Microsoft.Win32;

namespace WslSquad.UI.Wpf.Services;

internal static partial class UserPathRegistration
{
    private const string _environmentKey = "Environment";
    private const string _pathValueName = "Path";
    private const nint _hwndBroadcast = 0xFFFF;
    private const uint _wmSettingChange = 0x001A;
    private const uint _smtoAbortIfHung = 0x0002;

    internal static void EnsureOnUserPath(string directory)
    {
        UpdateUserPath(current => AddDirectory(current, directory));
    }

    internal static void RemoveFromUserPath(string directory)
    {
        UpdateUserPath(current => RemoveDirectory(current, directory));
    }

    internal static string AddDirectory(string currentPath, string directory)
    {
        string normalizedTarget = Normalize(directory);

        if (string.IsNullOrEmpty(normalizedTarget))
        {
            return currentPath;
        }

        List<string> segments = SplitSegments(currentPath);

        if (segments.Exists(segment => string.Equals(Normalize(segment), normalizedTarget, StringComparison.OrdinalIgnoreCase)))
        {
            return currentPath;
        }

        segments.Add(normalizedTarget);

        return string.Join(';', segments);
    }

    internal static string RemoveDirectory(string currentPath, string directory)
    {
        string normalizedTarget = Normalize(directory);

        if (string.IsNullOrEmpty(normalizedTarget) || string.IsNullOrWhiteSpace(currentPath))
        {
            return currentPath;
        }

        List<string> remaining =
        [
            .. SplitSegments(currentPath)
                .Where(segment => !string.Equals(Normalize(segment), normalizedTarget, StringComparison.OrdinalIgnoreCase)),
        ];

        return string.Join(';', remaining);
    }

    private static void UpdateUserPath(Func<string, string> transform)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_environmentKey, writable: true);

            if (key is null)
            {
                return;
            }

            string current = key.GetValue(
                _pathValueName,
                string.Empty,
                RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? string.Empty;
            string updated = transform(current);

            if (string.Equals(current, updated, StringComparison.Ordinal))
            {
                return;
            }

            key.SetValue(_pathValueName, updated, RegistryValueKind.ExpandString);
            _ = SendMessageTimeout(
                _hwndBroadcast,
                _wmSettingChange,
                0,
                _environmentKey,
                _smtoAbortIfHung,
                1000,
                out _);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            Trace.TraceWarning($"[UserPathRegistration] Failed to update user PATH: {ex.Message}");
        }
    }

    private static List<string> SplitSegments(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return [];
        }

        return
        [
            .. path.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        ];
    }

    private static string Normalize(string directory)
    {
        return directory.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SendMessageTimeout(
        nint hWnd,
        uint msg,
        nuint wParam,
        string lParam,
        uint flags,
        uint timeout,
        out nuint result);
}
