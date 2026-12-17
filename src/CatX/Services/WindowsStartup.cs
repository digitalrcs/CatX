using Microsoft.Win32;
using System.IO;
using System.Security;

namespace CatX.Services;

internal sealed class WindowsStartup(string executable, string keyPath)
{
    private const string ValueName = "CatX";
    private readonly string _command = $"\"{executable}\" --startup";

    internal static WindowsStartup? Current { get; } =
        Environment.ProcessPath is string path &&
        Path.GetFileName(path).Equals("CatX.exe", StringComparison.OrdinalIgnoreCase)
            ? new(path, @"Software\Microsoft\Windows\CurrentVersion\Run") : null;

    internal bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);
            return Matches(key);
        }
        set
        {
            if (value)
            {
                if (_command.Length > 260) throw new IOException("The CatX startup command exceeds 260 characters.");
                using var key = Registry.CurrentUser.CreateSubKey(keyPath);
                key.SetValue(ValueName, _command, RegistryValueKind.String);
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
                if (key != null && Matches(key)) key.DeleteValue(ValueName, false);
            }
        }
    }

    private bool Matches(RegistryKey? key) =>
        string.Equals(key?.GetValue(ValueName) as string, _command, StringComparison.OrdinalIgnoreCase);

    internal static bool IsAccessError(Exception ex) =>
        ex is IOException or SecurityException or UnauthorizedAccessException;
}
