using System.Text.Json;

namespace ImoutoRebirth.Backup.Core.Configuration;

public static class BackupSettingsWriter
{
    public static void Save(
        string settingsPath,
        string passwordPath,
        BackupSettings settings,
        string? protectedPassword,
        Action register)
    {
        var previous = File.ReadAllBytes(settingsPath);
        var next = JsonSerializer.SerializeToUtf8Bytes(settings, Storage.Json);
        var oldPassword = protectedPassword != null && File.Exists(passwordPath)
            ? Storage.Read<string>(passwordPath)
            : null;

        try
        {
            File.WriteAllBytes(settingsPath, next);
            if (protectedPassword != null)
                Storage.Save(passwordPath, protectedPassword);

            register();
        }
        catch
        {
            try
            {
                if (oldPassword != null)
                {
                    Storage.Save(passwordPath, oldPassword);
                }
                else if (protectedPassword != null)
                {
                    File.Delete(passwordPath);
                }
            }
            finally
            {
                File.WriteAllBytes(settingsPath, previous);
            }

            throw;
        }
    }
}
