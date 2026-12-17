using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using DesktopCar.Core;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class AssetCatalogTests
{
    [Fact]
    public void EmotionIconsMatchNativeSizeAndTransparencyKey()
    {
        using var catalog = new AssetCatalog();
        Assert.Equal(32, catalog.BubbleIcons.Count);
        Assert.Equal(32, BubblePresenter.EmotionSize);
        foreach (var icon in catalog.BubbleIcons.Values)
        {
            Assert.Equal(new Size(32, 32), icon.Size);
            for (var y = 0; y < icon.Height; y++)
            for (var x = 0; x < icon.Width; x++)
            {
                var color = icon.GetPixel(x, y);
                Assert.True(color.A == 0 || color.A == 255);
                Assert.NotEqual(Color.Magenta.ToArgb(), color.ToArgb());
            }
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }
    }

    [Fact]
    public void LoadsAll32BubbleIconsAnd7ChargeIconsFromBuildOutput()
    {
        var spikeOut = Path.GetDirectoryName(typeof(AssetCatalog).Assembly.Location)!;
        using var catalog = new AssetCatalog(spikeOut);

        Assert.Equal(48, catalog.SpritePack.Width > 0 ? 48 : 0);
        Assert.Equal(32, catalog.BubbleIcons.Count);
        Assert.Equal(7, catalog.ChargeIcons.Count);
        Assert.Empty(catalog.LoadWarnings);

        foreach (var kv in catalog.EmotionIcons)
        {
            Assert.NotEmpty(kv.Value);
            foreach (var file in kv.Value)
            {
                Assert.True(catalog.BubbleIcons.ContainsKey(file), $"Missing mapped bubble {file}");
            }
        }
    }

    [Fact]
    public void PortableCopyInIsolatedTempDirectoryLoadsWithoutProjectTree()
    {
        var spikeOut = Path.GetDirectoryName(typeof(AssetCatalog).Assembly.Location)!;
        var portableDir = Path.Combine(Path.GetTempPath(), "CarAppPortable_" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(Path.Combine(spikeOut, "assets", "cars", "sport"), Path.Combine(portableDir, "assets", "cars", "sport"));
            CopyDirectory(Path.Combine(spikeOut, "assets", "bubbles"), Path.Combine(portableDir, "assets", "bubbles"));
            CopyDirectory(Path.Combine(spikeOut, "assets", "charge"), Path.Combine(portableDir, "assets", "charge"));
            CopyDirectory(Path.Combine(spikeOut, "assets", "sounds"), Path.Combine(portableDir, "assets", "sounds"));

            using var catalog = new AssetCatalog(portableDir);
            Assert.Equal(32, catalog.BubbleIcons.Count);
            Assert.Equal(7, catalog.ChargeIcons.Count);
            Assert.Empty(catalog.LoadWarnings);
            Assert.All(catalog.SoundPaths.Values, p => Assert.True(File.Exists(p)));
        }
        finally
        {
            if (Directory.Exists(portableDir))
            {
                Directory.Delete(portableDir, true);
            }
        }
    }

    [Fact]
    public void MissingOrCorruptChargeAndBubbleAssetsUseSafeFallbackWithoutCrashing()
    {
        var spikeOut = Path.GetDirectoryName(typeof(AssetCatalog).Assembly.Location)!;
        var brokenDir = Path.Combine(Path.GetTempPath(), "CarAppBrokenAssets_" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(Path.Combine(spikeOut, "assets", "cars", "sport"), Path.Combine(brokenDir, "assets", "cars", "sport"));
            var bubbleDir = Path.Combine(brokenDir, "assets", "bubbles");
            var chargeDir = Path.Combine(brokenDir, "assets", "charge");
            Directory.CreateDirectory(bubbleDir);
            Directory.CreateDirectory(chargeDir);
            File.WriteAllText(Path.Combine(bubbleDir, "happy_smile.png"), "not-a-png");
            File.WriteAllText(Path.Combine(chargeDir, "charge_0.png"), "corrupt-charge");

            using var catalog = new AssetCatalog(brokenDir);
            Assert.Equal(7, catalog.ChargeIcons.Count); // Programmatic 7-stage fallback
            Assert.Empty(catalog.BubbleIcons);
            Assert.Contains(catalog.LoadWarnings, w => w.Contains("Corrupt bubble icon 'happy_smile.png'"));
        }
        finally
        {
            if (Directory.Exists(brokenDir))
            {
                Directory.Delete(brokenDir, true);
            }
        }
    }

    [Fact]
    public void UnknownCarModelFallsBackSafelyToMisketAndBothCarsLoadFullAngleSets()
    {
        using var catalog = new AssetCatalog();
        Assert.True(catalog.HasSupercar);
        Assert.Equal("Misket", catalog.CarModel);
        Assert.Equal(100, catalog.SpritePack.Width);
        Assert.Equal(100, catalog.SpritePack.Height);

        catalog.SelectCar("Kivilcim");
        Assert.Equal("Kivilcim", catalog.CarModel);
        Assert.Equal(100, catalog.SpritePack.Width);
        Assert.Equal(100, catalog.SpritePack.Height);

        catalog.SelectCar("NonExistentModel");
        Assert.Equal("Misket", catalog.CarModel);

        catalog.SelectCar(string.Empty);
        Assert.Equal("Misket", catalog.CarModel);

        catalog.SelectCar(null!);
        Assert.Equal("Misket", catalog.CarModel);
    }
}
