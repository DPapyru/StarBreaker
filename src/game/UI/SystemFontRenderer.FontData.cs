#nullable enable

using System;
using System.Buffers.Binary;
using System.IO;
using FontStashSharp;

namespace StarBreaker.UI;

public sealed partial class SystemFontRenderer
{
        public static LoadedFontEntry? TryLoadFontEntry(
                string path,
                Func<string, byte[]>? readAllBytes = null
        )
        {
                byte[]? fontBytes = TryReadLoadableFontBytes(path, readAllBytes);
                if (fontBytes is null)
                        return null;

                try
                {
                        using var fontSystem = new FontSystem();
                        fontSystem.AddFont(fontBytes);
                        DynamicSpriteFont font = fontSystem.GetFont(DefaultFontSize);
                        return new LoadedFontEntry(
                                path,
                                fontBytes,
                                HasAllGlyphs(font, AsciiCoverageProbeText),
                                HasAllGlyphs(font, CjkCoverageProbeText)
                        );
                }
                catch
                {
                        return null;
                }
        }

        public static bool HasAllGlyphs(DynamicSpriteFont font, string sampleText)
        {
                foreach (char ch in sampleText)
                {
                        Bounds bounds = font.TextBounds(ch.ToString(), System.Numerics.Vector2.Zero);
                        if (bounds.X2 <= bounds.X || bounds.Y2 <= bounds.Y)
                                return false;
                }

                return true;
        }

        public static byte[]? TryReadLoadableFontBytes(
                string path,
                Func<string, byte[]>? readAllBytes = null
        )
        {
                if (string.IsNullOrWhiteSpace(path))
                        return null;

                byte[] rawBytes;
                try
                {
                        rawBytes = (readAllBytes ?? File.ReadAllBytes)(path);
                }
                catch
                {
                        return null;
                }

                if (rawBytes.Length == 0)
                        return null;

                return IsTrueTypeCollection(rawBytes)
                        ? ExtractTtcFont(rawBytes)
                        : rawBytes;
        }

        public static bool IsTrueTypeCollection(ReadOnlySpan<byte> data)
        {
                return data.Length >= 16
                        && data[0] == (byte)'t'
                        && data[1] == (byte)'t'
                        && data[2] == (byte)'c'
                        && data[3] == (byte)'f';
        }

        public static byte[]? ExtractTtcFont(byte[]? ttcBytes, int fontIndex = 0)
        {
                if (ttcBytes is null || !IsTrueTypeCollection(ttcBytes))
                        return null;

                uint numFonts = BinaryPrimitives.ReadUInt32BigEndian(ttcBytes.AsSpan(8, 4));
                if ((uint)fontIndex >= numFonts || 16 + fontIndex * 4 > ttcBytes.Length)
                        return null;

                uint rawHeaderOffset = BinaryPrimitives.ReadUInt32BigEndian(
                        ttcBytes.AsSpan(12 + fontIndex * 4, 4)
                );
                if (rawHeaderOffset > (uint)(ttcBytes.Length - 12))
                        return null;

                int headerOffset = (int)rawHeaderOffset;
                int numTables = BinaryPrimitives.ReadUInt16BigEndian(ttcBytes.AsSpan(headerOffset + 4, 2));
                int totalSize = CalculateExtractedSfntSize(ttcBytes, headerOffset, numTables);
                if (totalSize <= 0)
                        return null;

                return CopyTtcTables(ttcBytes, headerOffset, numTables, totalSize);
        }

        public static int CalculateExtractedSfntSize(
                byte[] ttcBytes,
                int headerOffset,
                int numTables
        )
        {
                int directoryBytes = 12 + numTables * 16;
                if (headerOffset + directoryBytes > ttcBytes.Length)
                        return -1;

                long totalSize = directoryBytes;
                for (int i = 0; i < numTables; ++i)
                {
                        int entryPos = headerOffset + 12 + i * 16;
                        uint srcOffset = BinaryPrimitives.ReadUInt32BigEndian(ttcBytes.AsSpan(entryPos + 8, 4));
                        uint length = BinaryPrimitives.ReadUInt32BigEndian(ttcBytes.AsSpan(entryPos + 12, 4));
                        if (srcOffset > (uint)ttcBytes.Length || length > (uint)ttcBytes.Length - srcOffset)
                                return -1;

                        totalSize += (length + 3L) & ~3L;
                        if (totalSize > int.MaxValue)
                                return -1;
                }

                return (int)totalSize;
        }

        public static byte[] CopyTtcTables(
                byte[] ttcBytes,
                int headerOffset,
                int numTables,
                int totalSize
        )
        {
                int directoryBytes = 12 + numTables * 16;
                var sfnt = new byte[totalSize];
                Buffer.BlockCopy(ttcBytes, headerOffset, sfnt, 0, directoryBytes);
                int writeCursor = directoryBytes;

                for (int i = 0; i < numTables; ++i)
                {
                        int entryPos = 12 + i * 16;
                        int srcOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(entryPos + 8, 4));
                        int length = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(entryPos + 12, 4));
                        BinaryPrimitives.WriteUInt32BigEndian(sfnt.AsSpan(entryPos + 8, 4), (uint)writeCursor);
                        Buffer.BlockCopy(ttcBytes, srcOffset, sfnt, writeCursor, length);
                        writeCursor += (length + 3) & ~3;
                }

                return sfnt;
        }
}
