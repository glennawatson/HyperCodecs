// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Tga;

namespace HyperCodecs.Images.Dds;

/// <summary>Writes DDS mipmap levels in the layout defined by the DDS texture layout guide.</summary>
internal static class DdsEncoder
{
    /// <summary>The largest payload span requested at once from the destination.</summary>
    internal const int WriteChunkBytes = 16_384;

    /// <summary>Validates and writes all requested texture levels.</summary>
    /// <param name="redGreenBlueAlpha">The concatenated packed RGBA8 levels.</param>
    /// <param name="size">The largest level's dimensions.</param>
    /// <param name="levels">The number of supplied levels.</param>
    /// <param name="encoding">The selected wire format.</param>
    /// <param name="destination">The DDS writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal static void Encode(ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size, int levels, DdsEncoding encoding, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)size.Width * size.Height, int.MaxValue / ImageSize.PixelBytes, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(levels);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(levels, DdsHeader.MaximumLevels(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)redGreenBlueAlpha.Length, GetInputLength(size, levels, cancellationToken), nameof(redGreenBlueAlpha));
        var format = DdsWriteFormat.FromEncoding(encoding);
        DdsHeaderWriter.Write(destination, size, levels, format);
        for (var level = 0; level < levels; level++)
        {
            var current = DdsHeader.SizeAt(size, level);
            var length = current.RedGreenBlueAlphaByteCount;
            WriteLevel(redGreenBlueAlpha[..length], current, format.Storage, destination, cancellationToken);
            redGreenBlueAlpha = redGreenBlueAlpha[length..];
        }
    }

    /// <summary>Computes the required source length across all levels.</summary>
    /// <param name="size">The largest level's dimensions.</param>
    /// <param name="levels">The number of supplied levels.</param>
    /// <param name="cancellationToken">Cancels between levels.</param>
    /// <returns>The total source byte count.</returns>
    private static long GetInputLength(ImageSize size, int levels, CancellationToken cancellationToken)
    {
        var total = 0L;
        for (var level = 0; level < levels; level++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            total += DdsHeader.SizeAt(size, level).RedGreenBlueAlphaByteCount;
        }

        return total;
    }

    /// <summary>Writes a packed or block-compressed mipmap level.</summary>
    /// <param name="pixels">The packed RGBA8 level.</param>
    /// <param name="size">The mipmap dimensions.</param>
    /// <param name="storage">The selected wire layout.</param>
    /// <param name="destination">The DDS writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void WriteLevel(ReadOnlySpan<byte> pixels, ImageSize size, in DdsStorage storage, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        if (storage.IsCompressed)
        {
            DdsBlockWriter.Write(pixels, size, storage.Block, destination, cancellationToken);
            return;
        }

        var blueGreenRedAlpha = storage.Masks == DdsMasks.BlueGreenRedAlpha8;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(WriteChunkBytes, pixels.Length);
            var output = destination.GetSpan(length)[..length];
            if (blueGreenRedAlpha)
            {
                TgaBlueGreenRed.SwapRedBlue(pixels[..length], output);
            }
            else
            {
                pixels[..length].CopyTo(output);
            }

            destination.Advance(length);
            pixels = pixels[length..];
        }
    }
}
