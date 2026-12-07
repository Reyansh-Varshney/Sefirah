using Sefirah.Utils;
using System.Text.Json.Nodes;

namespace Sefirah.Platforms.Windows.Helpers;

internal static class PreferencesBackup
{
    private static string PendingPath => Path.Combine(ApplicationData.Current.LocalFolder.Path, "preferences-import.json");

    public static JsonObject Capture(string? deviceId) => new()
    {
        ["version"] = 1,
        ["general"] = ReadSettings(LocalAppPaths.GetUserSettingsPath()),
        ["deviceId"] = deviceId,
        ["phone"] = deviceId is null ? null : ReadSettings(LocalAppPaths.GetDeviceSettingsPath(deviceId))
    };

    public static JsonObject Read(string text)
    {
        if (JsonNode.Parse(text) is not JsonObject backup ||
            backup["version"]?.GetValue<int>() != 1 ||
            backup["general"] is not JsonObject ||
            (backup["phone"] is not null && backup["phone"] is not JsonObject))
            throw new InvalidDataException("This file is not a supported Sefirah settings backup.");

        return backup;
    }

    public static bool IncludesPhone(JsonObject backup, string? activeDeviceId) =>
        activeDeviceId is not null && backup["phone"] is JsonObject &&
        string.Equals(backup["deviceId"]?.GetValue<string>(), activeDeviceId, StringComparison.Ordinal);

    public static void Schedule(JsonObject backup, string? activeDeviceId)
    {
        if (!IncludesPhone(backup, activeDeviceId))
        {
            backup["phone"] = null;
            backup["deviceId"] = null;
        }

        File.WriteAllText(PendingPath + ".tmp", backup.ToJsonString());
        File.Move(PendingPath + ".tmp", PendingPath, overwrite: true);
    }

    public static void ApplyScheduled()
    {
        if (!File.Exists(PendingPath)) return;

        var backup = Read(File.ReadAllText(PendingPath));
        var phoneId = backup["deviceId"]?.GetValue<string>();
        var current = Capture(phoneId);
        var generalPath = LocalAppPaths.GetUserSettingsPath();
        var phonePath = phoneId is null ? null : LocalAppPaths.GetDeviceSettingsPath(phoneId);
        var general = (JsonObject)backup["general"]!;

        // Keep this installation's Explorer mount away from other installations' sync roots.
        general["RemoteStoragePath"] = current["general"]?["RemoteStoragePath"]?.DeepClone()
            ?? Constants.UserEnvironmentPaths.DefaultRemoteDevicePath;
        File.WriteAllText(PendingPath + ".previous", current.ToJsonString());
        try
        {
            WriteSettings(generalPath, general);
            if (phonePath is not null && backup["phone"] is JsonObject phone)
                WriteSettings(phonePath, phone);
            File.Delete(PendingPath);
        }
        catch
        {
            WriteSettings(generalPath, (JsonObject)current["general"]!);
            if (phonePath is not null && current["phone"] is JsonObject priorPhone)
                WriteSettings(phonePath, priorPhone);
            throw;
        }
    }

    private static JsonObject ReadSettings(string path) =>
        File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject settings ? settings : new();

    private static void WriteSettings(string path, JsonObject settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".import", settings.ToJsonString());
        File.Move(path + ".import", path, overwrite: true);
    }
}
