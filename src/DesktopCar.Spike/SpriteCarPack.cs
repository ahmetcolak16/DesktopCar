using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace DesktopCar.Spike
{
    internal sealed class SpriteCarPack : IDisposable
    {
        private const int SpriteCount = 48;
        private const float DegreesPerSprite = 360f / SpriteCount;

        private readonly Bitmap[] _carSprites;
        private readonly Region[] _regions;

        private SpriteCarPack(int width, int height, Bitmap[] carSprites, Region[] regions)
        {
            Width = width;
            Height = height;
            _carSprites = carSprites;
            _regions = regions;
        }

        public int Width { get; private set; }

        public int Height { get; private set; }

        public static SpriteCarPack Load(string spriteDirectory)
        {
            if (string.IsNullOrWhiteSpace(spriteDirectory) || !Directory.Exists(spriteDirectory))
            {
                throw new DirectoryNotFoundException($"Sprite directory was not found: '{spriteDirectory}'.");
            }

            var carSprites = new Bitmap[SpriteCount];
            var regions = new Region[SpriteCount];
            var width = 0;
            var height = 0;

            try
            {
                for (var index = 0; index < SpriteCount; index++)
                {
                    var filePath = Path.Combine(spriteDirectory, index.ToString(CultureInfo.InvariantCulture) + ".png");
                    if (!File.Exists(filePath))
                    {
                        filePath = Path.Combine(spriteDirectory, index.ToString("00", CultureInfo.InvariantCulture) + ".png");
                    }

                    if (!File.Exists(filePath))
                    {
                        throw new FileNotFoundException($"Missing sprite frame {index} in '{spriteDirectory}'.", filePath);
                    }

                    Bitmap bitmap;
                    using (var stream = File.OpenRead(filePath))
                    using (var raw = new Bitmap(stream))
                    {
                        bitmap = new Bitmap(raw);
                    }

                    if (index == 0)
                    {
                        width = bitmap.Width;
                        height = bitmap.Height;
                    }

                    carSprites[index] = bitmap;
                    PrepareColorKeyPixels(bitmap);
                    regions[index] = BuildRegion(bitmap);
                }

                return new SpriteCarPack(width, height, carSprites, regions);
            }
            catch
            {
                for (var index = 0; index < SpriteCount; index++)
                {
                    regions[index]?.Dispose();
                    carSprites[index]?.Dispose();
                }

                throw;
            }
        }

        // WinForms color keys cannot represent partial alpha. Keep the source PNG intact.
        private static void PrepareColorKeyPixels(Bitmap bitmap)
        {
            var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var row = new int[bitmap.Width];
                for (int y = 0; y < bitmap.Height; y++)
                {
                    var ptr = IntPtr.Add(data.Scan0, y * data.Stride);
                    Marshal.Copy(ptr, row, 0, row.Length);
                    for (int x = 0; x < row.Length; x++)
                        row[x] = (row[x] >>> 24) < 128 ? 0 : row[x] | unchecked((int)0xFF000000);
                    Marshal.Copy(row, 0, ptr, row.Length);
                }
            }
            finally { bitmap.UnlockBits(data); }
        }

        public Bitmap GetBitmapForHeading(float heading)
        {
            return _carSprites[GetSpriteIndex(heading)];
        }

        public Region GetRegionForHeading(float heading)
        {
            return _regions[GetSpriteIndex(heading)].Clone();
        }

        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (var index = 0; index < SpriteCount; index++)
            {
                _regions[index]?.Dispose();
                _carSprites[index]?.Dispose();
            }
        }

        private static int GetSpriteIndex(float heading)
        {
            var angle = NormalizeAngle(heading);
            var index = (int)(angle / DegreesPerSprite);

            if (index < 0)
            {
                return 0;
            }

            if (index >= SpriteCount)
            {
                return SpriteCount - 1;
            }

            return index;
        }

        private static float NormalizeAngle(float angle)
        {
            var normalized = angle % 360f;
            if (normalized < 0)
            {
                normalized += 360f;
            }

            return normalized;
        }

        internal static Region BuildRegion(Bitmap bitmap)
        {
            using var path = new GraphicsPath();
            var width = bitmap.Width;
            var height = bitmap.Height;
            var rect = new Rectangle(0, 0, width, height);
            var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var stride = Math.Abs(data.Stride);
                var buffer = new byte[stride * height];
                if (data.Stride >= 0)
                {
                    Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                }
                else
                {
                    for (var y = 0; y < height; y++)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buffer, y * stride, stride);
                    }
                }

                for (var y = 0; y < height; y++)
                {
                    var rowOffset = y * stride;
                    var startX = -1;

                    for (var x = 0; x < width; x++)
                    {
                        var alpha = buffer[rowOffset + (x * 4) + 3];
                        var isOpaque = alpha > 16;

                        if (isOpaque && startX < 0)
                        {
                            startX = x;
                        }
                        else if (!isOpaque && startX >= 0)
                        {
                            path.AddRectangle(new Rectangle(startX, y, x - startX, 1));
                            startX = -1;
                        }
                    }

                    if (startX >= 0)
                    {
                        path.AddRectangle(new Rectangle(startX, y, width - startX, 1));
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            return new Region(path);
        }
    }
}
