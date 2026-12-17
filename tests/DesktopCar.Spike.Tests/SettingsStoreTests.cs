using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using DesktopCar.Core;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class SettingsStoreTests
{
    private static SimulationSnapshot CreateSnapshot(bool muted, BehaviorMode mode, PersonalityProfile profile)
    {
        return new SimulationSnapshot(
            new PointF(100, 100), PointF.Empty, new PointF(200, 200), 0f, 0f,
            100.0, PetState.Roaming, ReactionKind.None, InteractionState.Passive,
            mode, profile, PetMood.Curious, 1f, 0f, PointF.Empty, PointF.Empty,
            null, TimeSpan.Zero, null, 0, muted, BehaviorOwner.Autonomous, true);
    }

    [Fact]
    public void ResolveDefaultSettingsPathUsesLocalAppDataDesktopCarSettingsJson()
    {
        var defaultPath = SettingsStore.ResolveDefaultSettingsPath();
        var expectedLocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(expectedLocalAppData))
        {
            Assert.Equal(Path.Combine(expectedLocalAppData, "DesktopCar", "settings.json"), defaultPath);
        }
        else
        {
            Assert.EndsWith(Path.Combine("DesktopCar", "settings.json"), defaultPath, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void FirstRunWithoutFilesReturnsDefaultsWithoutErrors()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "CarAppFirstRun_" + Guid.NewGuid().ToString("N"));
        var newPath = Path.Combine(tempDir, "localappdata", "DesktopCar", "settings.json");
        var legacyPath = Path.Combine(tempDir, "appdir", "car-settings.json");
        try
        {
            var errors = new List<string>();
            var store = new SettingsStore(newPath, errors.Add, legacyPath);

            var loaded = store.Load();
            Assert.Empty(errors);
            Assert.False(loaded.IsMuted);
            Assert.Null(loaded.BehaviorMode);
            Assert.Null(loaded.PersonalityProfile);
            Assert.False(File.Exists(newPath));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void MigratesLegacyCarSettingsToNewLocationWithoutDeletingLegacyFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "CarAppMigrate_" + Guid.NewGuid().ToString("N"));
        var newPath = Path.Combine(tempDir, "localappdata", "DesktopCar", "settings.json");
        var legacyPath = Path.Combine(tempDir, "appdir", "car-settings.json");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
            File.WriteAllText(legacyPath, "{\"IsMuted\":true,\"BehaviorMode\":\"Calm\",\"PersonalityProfile\":\"Clingy\"}");

            var errors = new List<string>();
            var store = new SettingsStore(newPath, errors.Add, legacyPath);
            var loaded = store.Load();

            Assert.Empty(errors);
            Assert.True(loaded.IsMuted);
            Assert.Equal("Calm", loaded.BehaviorMode);
            Assert.Equal("Clingy", loaded.PersonalityProfile);
            Assert.True(File.Exists(newPath), "Migrated settings.json should be created at new location");
            Assert.True(File.Exists(legacyPath), "Legacy car-settings.json must NOT be deleted");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void NewSettingsTakePrecedenceAndAreNotOverwrittenByLegacyFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "CarAppPrecedence_" + Guid.NewGuid().ToString("N"));
        var newPath = Path.Combine(tempDir, "localappdata", "DesktopCar", "settings.json");
        var legacyPath = Path.Combine(tempDir, "appdir", "car-settings.json");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
            Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
            File.WriteAllText(newPath, "{\"IsMuted\":false,\"BehaviorMode\":\"Shy\",\"PersonalityProfile\":\"Aloof\"}");
            File.WriteAllText(legacyPath, "{\"IsMuted\":true,\"BehaviorMode\":\"Calm\",\"PersonalityProfile\":\"Curious\"}");

            var errors = new List<string>();
            var store = new SettingsStore(newPath, errors.Add, legacyPath);
            var loaded = store.Load();

            Assert.Empty(errors);
            Assert.False(loaded.IsMuted);
            Assert.Equal("Shy", loaded.BehaviorMode);
            Assert.Equal("Aloof", loaded.PersonalityProfile);
            Assert.Contains("\"Shy\"", File.ReadAllText(newPath));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void SavesAndLoadsPreservingExactJsonSchemaWithoutLeavingTempFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "CarAppSettings_" + Guid.NewGuid().ToString("N"), "Türkçe_Ayarlar");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        try
        {
            var errors = new List<string>();
            var store = new SettingsStore(settingsPath, errors.Add);

            store.Save(CreateSnapshot(true, BehaviorMode.Shy, PersonalityProfile.Curious));

            // Simulate app restart with a fresh SettingsStore instance
            var restartedStore = new SettingsStore(settingsPath, errors.Add);
            var loaded = restartedStore.Load();

            Assert.Empty(errors);
            Assert.True(loaded.IsMuted);
            Assert.Equal("Shy", loaded.BehaviorMode);
            Assert.Equal("Curious", loaded.PersonalityProfile);
            Assert.Single(Directory.GetFiles(tempDir)); // No leftover .tmp files

            using var doc = JsonDocument.Parse(File.ReadAllText(settingsPath));
            Assert.True(doc.RootElement.TryGetProperty("IsMuted", out _));
            Assert.True(doc.RootElement.TryGetProperty("BehaviorMode", out _));
            Assert.True(doc.RootElement.TryGetProperty("PersonalityProfile", out _));
        }
        finally
        {
            var top = Path.GetDirectoryName(tempDir)!;
            if (Directory.Exists(top))
            {
                Directory.Delete(top, true);
            }
        }
    }

    [Fact]
    public void CorruptJsonReportsErrorAndReturnsDefaultsWithoutCrashing()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "CarAppCorruptSettings_" + Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(tempDir, "settings.json");
        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(settingsPath, "{ invalid json !!!");
            var errors = new List<string>();
            var store = new SettingsStore(settingsPath, errors.Add);

            var loaded = store.Load();
            Assert.False(loaded.IsMuted);
            Assert.Null(loaded.BehaviorMode);
            Assert.Null(loaded.PersonalityProfile);
            Assert.Single(errors);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Fact]
    public void EmptyFileReportsErrorAndReturnsDefaultsWithoutCrashing()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "CarAppEmptySettings_" + Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(tempDir, "settings.json");
        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(settingsPath, "   ");
            var errors = new List<string>();
            var store = new SettingsStore(settingsPath, errors.Add);

            var loaded = store.Load();
            Assert.False(loaded.IsMuted);
            Assert.Single(errors);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void UnwritableDirectoryOrLockedFileLogsErrorAndDoesNotCrashOrLeaveTempFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "CarAppLockedSettings_" + Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(tempDir, "settings.json");
        try
        {
            Directory.CreateDirectory(tempDir);
            // 1) Locked destination file prevents atomic File.Move
            File.WriteAllText(settingsPath, "{\"IsMuted\":false}");
            var lockErrors = new List<string>();
            using (new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var store = new SettingsStore(settingsPath, lockErrors.Add);
                store.Save(CreateSnapshot(true, BehaviorMode.Calm, PersonalityProfile.Playful));

                // Also test loading a locked file
                var loaded = store.Load();
                Assert.False(loaded.IsMuted);
            }

            Assert.NotEmpty(lockErrors);
            // Failed atomic save must clean up its .tmp file
            Assert.Single(Directory.GetFiles(tempDir));

            // 2) Unwritable/invalid target path (directory collides with an existing regular file)
            var blockerFile = Path.Combine(tempDir, "blocker");
            File.WriteAllText(blockerFile, "not a dir");
            var impossiblePath = Path.Combine(blockerFile, "settings.json");
            var dirErrors = new List<string>();
            var unwritableStore = new SettingsStore(impossiblePath, dirErrors.Add);
            unwritableStore.Save(CreateSnapshot(true, BehaviorMode.Shy, PersonalityProfile.Aloof));
            Assert.Single(dirErrors);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
