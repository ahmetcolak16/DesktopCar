using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using DesktopCar.Core;

namespace DesktopCar.Spike
{
    internal sealed class AssetCatalog : IDisposable
    {
        private const int ChargeIconSize = 16;
        private const int ChargeStageCount = 7;

        private readonly SpriteCarPack misket;
        private readonly SpriteCarPack kivilcim;
        internal bool HasSupercar => kivilcim != null;
        internal string CarModel { get; private set; } = "Misket";
        internal SpriteCarPack SpritePack => CarModel == "Kivilcim" ? kivilcim : misket;

        internal void SelectCar(string model)
        {
            CarModel = model == "Kivilcim" && HasSupercar ? "Kivilcim" : "Misket";
        }
        internal Dictionary<EmotionCategory, List<string>> EmotionIcons { get; }
        internal Dictionary<string, Bitmap> BubbleIcons { get; }
        internal List<Bitmap> ChargeIcons { get; }
        internal Dictionary<SoundCue, string> SoundPaths { get; }
        internal List<string> LoadWarnings { get; } = new List<string>();

        internal AssetCatalog(string baseDirectory = null)
        {
            var root = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
            misket = LoadSpritePack(root);
            try
            {
                var directory = Path.Combine(root, "assets", "cars", "supercar");
                if (Directory.Exists(directory))
                {
                    var pack = SpriteCarPack.Load(directory);
                    if (pack.Width == misket.Width && pack.Height == misket.Height)
                        kivilcim = pack;
                    else
                    {
                        pack.Dispose();
                        LoadWarnings.Add("Supercar dimensions do not match Misket.");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
            {
                LoadWarnings.Add("Supercar unavailable: " + ex.Message);
            }
            EmotionIcons = BuildEmotionIconMap();
            BubbleIcons = LoadBubbleIcons(root, EmotionIcons, LoadWarnings);
            ChargeIcons = LoadChargeOverlayIcons(root, LoadWarnings);
            SoundPaths = BuildSoundPaths(root);
        }

        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var image in BubbleIcons.Values) image.Dispose();
            foreach (var image in ChargeIcons) image.Dispose();
            misket.Dispose();
            kivilcim?.Dispose();
        }

        private static SpriteCarPack LoadSpritePack(string baseDirectory)
        {
            var spriteDirectory = Path.Combine(baseDirectory, "assets", "cars", "sport");
            return SpriteCarPack.Load(spriteDirectory);
        }

        private static Dictionary<EmotionCategory, List<string>> BuildEmotionIconMap()
        {
            return new Dictionary<EmotionCategory, List<string>>
            {
                { EmotionCategory.Neutral, new List<string> { "sleepy_dream.png", "sleepy_moon.png", "sleepy_yawn.png", "sleepy_zzz.png" } },
                { EmotionCategory.Attention, new List<string> { "angry_exclamation.png", "playful_music.png", "scared_panic.png", "scared_shiver.png", "scared_surprise.png", "scared_sweat.png" } },
                { EmotionCategory.Happy, new List<string> { "happy_laugh.png", "happy_smile.png", "happy_sparkle.png", "happy_star.png", "playful_confetti.png", "playful_race.png", "playful_trophy.png" } },
                { EmotionCategory.Love, new List<string> { "love_blush.png", "love_double_heart.png", "love_heart.png", "love_kiss.png" } },
                { EmotionCategory.Annoyed, new List<string> { "angry_face.png", "angry_fire.png", "angry_symbol.png", "sad_broken_heart.png", "sad_lonely.png", "sad_rain.png", "sad_tear.png" } },
                { EmotionCategory.ConfusedThinking, new List<string> { "curious_bulb.png", "curious_question.png", "curious_search.png", "curious_thinking.png" } }
            };
        }

        private static Dictionary<string, Bitmap> LoadBubbleIcons(
            string baseDirectory,
            Dictionary<EmotionCategory, List<string>> emotionIcons,
            List<string> warnings)
        {
            var icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            var bubbleDirectory = ResolveBubbleDirectory(baseDirectory);
            if (bubbleDirectory == null)
            {
                warnings.Add("Bubble icon directory was not found.");
                return icons;
            }

            foreach (var names in emotionIcons.Values)
            {
                foreach (var fileName in names)
                {
                    if (icons.ContainsKey(fileName))
                    {
                        continue;
                    }

                    var path = Path.Combine(bubbleDirectory, fileName);
                    if (!File.Exists(path))
                    {
                        warnings.Add($"Missing bubble icon: {fileName}");
                        continue;
                    }

                    if (TryLoadBitmapCopy(path, out var bitmap, out var error))
                    {
                        icons[fileName] = bitmap;
                    }
                    else
                    {
                        warnings.Add($"Corrupt bubble icon '{fileName}': {error}");
                    }
                }
            }

            return icons;
        }

        private static List<Bitmap> LoadChargeOverlayIcons(string baseDirectory, List<string> warnings)
        {
            var icons = new List<Bitmap>();
            var chargeDirectory = ResolveChargeDirectory(baseDirectory);

            if (chargeDirectory != null)
            {
                try
                {
                    var files = Directory.GetFiles(chargeDirectory, "*.png")
                        .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
                    foreach (var iconPath in files)
                    {
                        if (TryLoadBitmapCopy(iconPath, out var bitmap, out var error))
                        {
                            icons.Add(bitmap);
                        }
                        else
                        {
                            warnings.Add($"Corrupt charge icon '{Path.GetFileName(iconPath)}': {error}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    warnings.Add($"Failed to enumerate charge icons: {ex.Message}");
                }
            }
            else
            {
                warnings.Add("Charge icon directory was not found; using generated fallback icons.");
            }

            if (icons.Count == 0)
            {
                for (var stage = 0; stage < ChargeStageCount; stage++)
                {
                    icons.Add(CreateFallbackChargeBitmap(stage));
                }
            }

            return icons;
        }

        private static bool TryLoadBitmapCopy(string path, out Bitmap copy, out string error)
        {
            copy = null;
            error = null;
            try
            {
                using var stream = File.OpenRead(path);
                using var raw = new Bitmap(stream);
                copy = new Bitmap(raw);
                return true;
            }
            catch (Exception ex)
            {
                copy?.Dispose();
                copy = null;
                error = ex.Message;
                return false;
            }
        }

        private static Bitmap CreateFallbackChargeBitmap(int stage)
        {
            var bmp = new Bitmap(ChargeIconSize, ChargeIconSize);
            var fillColor = stage switch
            {
                0 => Color.FromArgb(217, 56, 58),
                1 => Color.FromArgb(232, 106, 44),
                2 => Color.FromArgb(242, 169, 34),
                3 => Color.FromArgb(184, 204, 40),
                4 => Color.FromArgb(126, 200, 50),
                5 => Color.FromArgb(69, 182, 73),
                _ => Color.FromArgb(45, 166, 74)
            };
            var outline = Color.FromArgb(7, 24, 33);
            var bg = Color.FromArgb(224, 248, 207);

            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.Transparent);
            using var bgBrush = new SolidBrush(bg);
            using var outlinePen = new Pen(outline);
            using var fillBrush = new SolidBrush(fillColor);
            g.FillRectangle(bgBrush, 1, 2, 13, 11);
            g.DrawRectangle(outlinePen, 1, 2, 12, 10);
            g.DrawLine(outlinePen, 14, 5, 14, 8);
            var barWidth = stage == 0 ? 1 : Math.Min(10, 1 + (stage * 9) / 6);
            g.FillRectangle(fillBrush, 3, 4, barWidth, 7);
            return bmp;
        }

        private static string ResolveBubbleDirectory(string baseDirectory)
        {
            var direct = Path.Combine(baseDirectory, "assets", "bubbles");
            if (Directory.Exists(direct))
            {
                return direct;
            }

            var current = new DirectoryInfo(baseDirectory);
            while (current != null)
            {
                var candidates = new[]
                {
                    Path.Combine(current.FullName, "assets", "bubbles"),
                    Path.Combine(current.FullName, "bubbles"),
                    Path.Combine(current.FullName, "src", "bubbles")
                };
                foreach (var candidate in candidates)
                {
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                current = current.Parent;
            }

            return null;
        }

        private static string ResolveChargeDirectory(string baseDirectory)
        {
            var direct = Path.Combine(baseDirectory, "assets", "charge");
            if (Directory.Exists(direct))
            {
                return direct;
            }

            var current = new DirectoryInfo(baseDirectory);
            while (current != null)
            {
                var candidate = Path.Combine(current.FullName, "src", "DesktopCar.Spike", "assets", "charge");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
                current = current.Parent;
            }

            return null;
        }

        private static Dictionary<SoundCue, string> BuildSoundPaths(string baseDirectory)
        {
            var soundDirectory = Path.Combine(baseDirectory, "assets", "sounds");
            return new Dictionary<SoundCue, string>
            {
                { SoundCue.Click, Path.Combine(soundDirectory, "click.wav") },
                { SoundCue.Curious, Path.Combine(soundDirectory, "curious.wav") },
                { SoundCue.Panic, Path.Combine(soundDirectory, "panic.wav") },
                { SoundCue.Idle, Path.Combine(soundDirectory, "idle.wav") }
            };
        }
    }
}
