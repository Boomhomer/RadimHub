using Microsoft.Win32;

namespace RadimHub.Shell;

/// <summary>The Run value is local to this Windows user. It never enters the portable Shell settings.</summary>
internal sealed class LoginStartup(string executable, Func<object?> read, Action<string?> write)
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "RadimNexus";
    private readonly string _command = $"\"{executable}\"";

    internal static LoginStartup CurrentUser() => new(Application.ExecutablePath, () =>
    {
        using var key = Registry.CurrentUser.OpenSubKey(Run);
        return key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }, value =>
    {
        using var key = Registry.CurrentUser.CreateSubKey(Run);
        if (value is null) key.DeleteValue(Name, false);
        else key.SetValue(Name, value, RegistryValueKind.String);
    });

    internal bool Enabled
    {
        get
        {
            object? value = read();
            if (value is null) return false;
            if (value is string command && string.Equals(command, _command, StringComparison.OrdinalIgnoreCase)) return true;
            throw new IOException("Položku RadimNexus již používá jiný příkaz. Zůstala beze změny.");
        }
        set
        {
            if (Enabled == value) return;
            if (value && _command.Length > 260) throw new IOException("Cesta k aplikaci je příliš dlouhá.");
            write(value ? _command : null);
            if (Enabled != value) throw new IOException("Změnu se nepodařilo ověřit.");
        }
    }
}
