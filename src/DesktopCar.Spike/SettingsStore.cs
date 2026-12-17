using System;
using System.IO;
using System.Text.Json;
using DesktopCar.Core;

namespace DesktopCar.Spike
{
    internal sealed class SettingsStore
    {
        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private readonly string path;
        private readonly string legacyPath;
        private readonly Action<string> onError;

        internal string SettingsPath => path;
        internal string LegacySettingsPath => legacyPath;

        internal SettingsStore(
            string settingsPath = null,
            Action<string> onError = null,
            string legacySettingsPath = null)
        {
            path = string.IsNullOrWhiteSpace(settingsPath)
                ? ResolveDefaultSettingsPath()
                : settingsPath;
            legacyPath = legacySettingsPath ?? (string.IsNullOrWhiteSpace(settingsPath)
                ? Path.Combine(AppContext.BaseDirectory, "car-settings.json")
                : null);
            this.onError = onError;
        }

        internal static string ResolveDefaultSettingsPath()
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = AppContext.BaseDirectory;
            }

            return Path.Combine(localAppData, "DesktopCar", "settings.json");
        }

        internal AppSettings Load()
        {
            if (File.Exists(path))
            {
                return TryReadSettingsFile(path) ?? new AppSettings();
            }

            if (!string.IsNullOrWhiteSpace(legacyPath) &&
                !string.Equals(Path.GetFullPath(legacyPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) &&
                File.Exists(legacyPath))
            {
                var migrated = TryReadSettingsFile(legacyPath);
                if (migrated != null)
                {
                    TryWriteSettingsFile(migrated);
                    return migrated;
                }
            }

            return new AppSettings();
        }

        internal void Save(SimulationSnapshot snapshot, string carModel = "Misket")
        {
            if (snapshot == null)
            {
                return;
            }

            var mode = Enum.IsDefined(snapshot.BehaviorMode)
                ? snapshot.BehaviorMode
                : SettingsValidator.DefaultBehaviorMode;
            var profile = Enum.IsDefined(snapshot.PersonalityProfile)
                ? snapshot.PersonalityProfile
                : SettingsValidator.DefaultPersonalityProfile;

            TryWriteSettingsFile(new AppSettings
            {
                CarModel = carModel,
                IsMuted = snapshot.IsMuted,
                BehaviorMode = mode.ToString(),
                PersonalityProfile = profile.ToString()
            });
        }

        private AppSettings TryReadSettingsFile(string filePath)
        {
            try
            {
                var content = File.ReadAllText(filePath);
                if (string.IsNullOrWhiteSpace(content))
                {
                    onError?.Invoke($"Settings file '{filePath}' is empty; using defaults.");
                    return null;
                }

                var saved = JsonSerializer.Deserialize<AppSettings>(content);
                if (saved == null)
                {
                    onError?.Invoke($"Settings file '{filePath}' deserialized to null; using defaults.");
                    return null;
                }

                return saved;
            }
            catch (Exception ex)
            {
                onError?.Invoke($"Failed to load settings from '{filePath}': {ex.Message}");
                return null;
            }
        }

        private bool TryWriteSettingsFile(AppSettings settings)
        {
            var directory = Path.GetDirectoryName(path);
            var tempPath = path + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = JsonSerializer.Serialize(settings, SerializerOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, path, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                onError?.Invoke($"Failed to save settings to '{path}': {ex.Message}");
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                }

                return false;
            }
        }
    }
}
