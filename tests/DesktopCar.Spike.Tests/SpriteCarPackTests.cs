using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class SpriteCarPackTests
{
    [Fact]
    public void BuildRegionMatchesGetPixelAlphaThresholdExactly()
    {
        using var bmp = new Bitmap(24, 24, PixelFormat.Format32bppArgb);
        for (var y = 0; y < 24; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                var alpha = (x >= 4 && x < 20 && y >= 6 && y < 18) ? 200 : ((x + y) % 2 == 0 ? 16 : 0);
                bmp.SetPixel(x, y, Color.FromArgb(alpha, 50, 180, 70));
            }
        }

        using var region = SpriteCarPack.BuildRegion(bmp);
        for (var y = 0; y < 24; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                var expectedOpaque = bmp.GetPixel(x, y).A > 16;
                Assert.Equal(expectedOpaque, region.IsVisible(x, y));
            }
        }
    }

    [Fact]
    public void LoadsAll48SportSpritesAndHandlesHeadingWrapAround()
    {
        var spikeOut = Path.GetDirectoryName(typeof(SpriteCarPack).Assembly.Location)!;
        var spriteDir = Path.Combine(spikeOut, "assets", "cars", "sport");
        using var pack = SpriteCarPack.Load(spriteDir);

        Assert.Equal(100, pack.Width);
        Assert.Equal(100, pack.Height);
        Assert.NotNull(pack.GetBitmapForHeading(-725f));
        Assert.NotNull(pack.GetBitmapForHeading(1085f));
        using var region = pack.GetRegionForHeading(45f);
        Assert.NotNull(region);
    }

    [Fact]
    public void MissingDirectoryOrIncompletePackThrowsCleanlyWithoutLeaking()
    {
        Assert.Throws<DirectoryNotFoundException>(() => SpriteCarPack.Load(Path.Combine(Path.GetTempPath(), "NonExistentSprites_" + Guid.NewGuid().ToString("N"))));

        var partialDir = Path.Combine(Path.GetTempPath(), "PartialSprites_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(partialDir);
            using (var bmp = new Bitmap(16, 16))
            {
                bmp.Save(Path.Combine(partialDir, "00.png"), ImageFormat.Png);
            }

            Assert.Throws<FileNotFoundException>(() => SpriteCarPack.Load(partialDir));
        }
        finally
        {
            if (Directory.Exists(partialDir))
            {
                Directory.Delete(partialDir, true);
            }
        }
    }
}
