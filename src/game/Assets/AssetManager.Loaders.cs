#nullable enable

using System;
using System.IO;
using System.Text;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Media;
using StarBreaker.UI;

namespace StarBreaker.Assets;

public static partial class AssetManager
{
        public static readonly string[] Texture2DExtensions =
        {
                ".png",
                ".jpg",
                ".jpeg",
                ".dds",
                ".qoi",
                ".bmp",
                ".gif",
                ".tga",
                ".tif",
                ".tiff",
        };

        public static readonly string[] EffectExtensions =
        {
                ".fxb",
        };

        public static readonly string[] SoundEffectExtensions =
        {
                ".wav",
        };

        public static readonly string[] SongExtensions =
        {
                ".ogg",
                ".oga",
                ".qoa",
        };

        static partial void RegisterBuiltInLoaders()
        {
                RegisterLoader<Texture2D>(LoadTexture2D);
                RegisterLoader<Effect>(LoadEffect);
                RegisterLoader<SoundEffect>(LoadSoundEffect);
                RegisterLoader<Song>(LoadSong);
                RegisterLoader<SystemFontRenderer>(SystemFontRenderer.LoadFromAssetContext);
                RegisterLoader<byte[]>(LoadBytes);
                RegisterLoader<string>(LoadText);
        }

        public static Texture2D LoadTexture2D(AssetLoadContext context)
        {
                ArgumentNullException.ThrowIfNull(context);
                GraphicsDevice graphicsDevice = context.RequireGraphicsDevice();
                string filePath = context.ResolveFilePath(Texture2DExtensions);
                using FileStream stream = File.OpenRead(filePath);
                bool isDds = string.Equals(
                        Path.GetExtension(filePath),
                        ".dds",
                        StringComparison.OrdinalIgnoreCase
                );
                Texture2D texture = isDds
                        ? Texture2D.DDSFromStreamEXT(graphicsDevice, stream)
                        : Texture2D.FromStream(graphicsDevice, stream);
                texture.Name = context.Key;
                return texture;
        }

        public static Effect LoadEffect(AssetLoadContext context)
        {
                ArgumentNullException.ThrowIfNull(context);
                GraphicsDevice graphicsDevice = context.RequireGraphicsDevice();
                string filePath = context.ResolveFilePath(EffectExtensions);
                byte[] bytecode = File.ReadAllBytes(filePath);
                if (bytecode.Length == 0)
                {
                        throw new InvalidDataException(
                                $"Effect bytecode file '{filePath}' for key '{context.Key}' is empty."
                        );
                }

                var effect = new Effect(graphicsDevice, bytecode)
                {
                        Name = context.Key,
                };
                return effect;
        }

        public static SoundEffect LoadSoundEffect(AssetLoadContext context)
        {
                ArgumentNullException.ThrowIfNull(context);
                string filePath = context.ResolveFilePath(SoundEffectExtensions);
                using FileStream stream = File.OpenRead(filePath);
                SoundEffect sound = SoundEffect.FromStream(stream);
                sound.Name = context.Key;
                return sound;
        }

        public static Song LoadSong(AssetLoadContext context)
        {
                ArgumentNullException.ThrowIfNull(context);
                string filePath = context.ResolveFilePath(SongExtensions);
                return Song.FromUri(context.Key, new Uri(Path.GetFullPath(filePath)));
        }

        public static byte[] LoadBytes(AssetLoadContext context)
        {
                ArgumentNullException.ThrowIfNull(context);
                string filePath = context.ResolveFilePath(ReadOnlySpan<string>.Empty);
                return File.ReadAllBytes(filePath);
        }

        public static string LoadText(AssetLoadContext context)
        {
                ArgumentNullException.ThrowIfNull(context);
                string filePath = context.ResolveFilePath(ReadOnlySpan<string>.Empty);
                return File.ReadAllText(filePath, Encoding.UTF8);
        }
}
