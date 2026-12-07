// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Dds;

/// <summary>Holds the channel bounds used to choose BC1 through BC3 colour endpoints.</summary>
/// <param name="Minimum">The lowest sample of each channel, packed as RGBA.</param>
/// <param name="Maximum">The highest sample of each channel, packed as RGBA.</param>
internal readonly record struct DdsColorEndpoints(uint Minimum, uint Maximum)
{
    /// <summary>The alpha value below which BC1 pixels become transparent.</summary>
    internal const byte AlphaThreshold = 0x80;

    /// <summary>Exchanges the upper and lower halves of four pixel lanes.</summary>
    private static readonly Vector128<uint> ExchangeHalves = Vector128.Create(0x2U, 0x3U, 0x0U, 0x1U);

    /// <summary>Exchanges adjacent pixel lanes.</summary>
    private static readonly Vector128<uint> ExchangePairs = Vector128.Create(0x1U, 0x0U, 0x3U, 0x2U);

    /// <summary>Finds per-channel minimum and maximum values in a full RGBA8 block.</summary>
    /// <param name="pixels">The 16 source pixels.</param>
    /// <param name="bc1">Whether to ignore colour in transparent BC1 pixels.</param>
    /// <returns>The packed minimum and maximum.</returns>
    internal static DdsColorEndpoints Find(ReadOnlySpan<byte> pixels, bool bc1)
    {
        if (BitConverter.IsLittleEndian && Vector128.IsHardwareAccelerated)
        {
            var bounds = FindVector(pixels);
            if (!bc1 || (byte)(bounds.Minimum >> DdsBlockColor.AlphaShift) >= AlphaThreshold)
            {
                return bounds;
            }
        }

        return FindScalar(pixels, bc1);
    }

    /// <summary>Reduces the four rows and four pixel lanes to the channel bounds.</summary>
    /// <param name="pixels">The packed RGBA8 block.</param>
    /// <returns>The channel bounds.</returns>
    private static DdsColorEndpoints FindVector(ReadOnlySpan<byte> pixels)
    {
        var rows = MemoryMarshal.Cast<byte, Vector128<byte>>(pixels);
        var low = rows[0];
        var high = low;
        foreach (var row in rows[1..])
        {
            low = Vector128.Min(low, row);
            high = Vector128.Max(high, row);
        }

        low = Vector128.Min(low, Vector128.Shuffle(low.AsUInt32(), ExchangeHalves).AsByte());
        high = Vector128.Max(high, Vector128.Shuffle(high.AsUInt32(), ExchangeHalves).AsByte());
        low = Vector128.Min(low, Vector128.Shuffle(low.AsUInt32(), ExchangePairs).AsByte());
        high = Vector128.Max(high, Vector128.Shuffle(high.AsUInt32(), ExchangePairs).AsByte());
        return new(low.AsUInt32().ToScalar(), high.AsUInt32().ToScalar());
    }

    /// <summary>Finds channel bounds portably, replacing transparent BC1 RGB with unused values.</summary>
    /// <param name="pixels">The packed RGBA8 block.</param>
    /// <param name="bc1">Whether to ignore the colour of transparent pixels.</param>
    /// <returns>The channel bounds.</returns>
    private static DdsColorEndpoints FindScalar(ReadOnlySpan<byte> pixels, bool bc1)
    {
        Span<byte> low = stackalloc byte[ImageSize.PixelBytes];
        Span<byte> high = stackalloc byte[ImageSize.PixelBytes];
        low.Fill(byte.MaxValue);
        high.Clear();
        const int alphaIndex = ImageSize.PixelBytes - 1;
        var hasColor = false;
        while (!pixels.IsEmpty)
        {
            var alpha = pixels[alphaIndex];
            low[alphaIndex] = Math.Min(low[alphaIndex], alpha);
            high[alphaIndex] = Math.Max(high[alphaIndex], alpha);
            if (!bc1 || alpha >= AlphaThreshold)
            {
                hasColor = true;
                for (var channel = 0; channel < alphaIndex; channel++)
                {
                    low[channel] = Math.Min(low[channel], pixels[channel]);
                    high[channel] = Math.Max(high[channel], pixels[channel]);
                }
            }

            pixels = pixels[ImageSize.PixelBytes..];
        }

        return hasColor ? new(BinaryPrimitives.ReadUInt32LittleEndian(low), BinaryPrimitives.ReadUInt32LittleEndian(high)) : default;
    }
}
