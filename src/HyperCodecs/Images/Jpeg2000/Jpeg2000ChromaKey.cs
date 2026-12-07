// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads native JPX colour-key values (T.801 M.11.7.6).</summary>
internal static class Jpeg2000ChromaKey
{
    /// <summary>Validates or copies the opacity key in the mapped channels' native precisions.</summary>
    /// <param name="key">The key sample payload after the channel count.</param>
    /// <param name="metadata">The direct and palette-indexed channel precisions.</param>
    /// <param name="destination">The exact number of key samples, or empty to validate without copying.</param>
    /// <param name="token">Cancels reading between key samples.</param>
    /// <exception cref="InvalidDataException">The key contains extra sample data.</exception>
    internal static void Read(ReadOnlySpan<byte> key, scoped in Jpeg2000FileMetadata metadata, Span<long> destination, CancellationToken token)
    {
        for (var channel = 0; channel < metadata.ChromaKeyValues; channel++)
        {
            token.ThrowIfCancellationRequested();
            var value = ReadValue(ref key, metadata.GetChannelPrecision(channel));
            if (!destination.IsEmpty)
            {
                destination[channel] = value;
            }
        }

        if (!key.IsEmpty)
        {
            throw new InvalidDataException("A JPX chroma key contains extra bytes.");
        }
    }

    /// <summary>Reads a big-endian key value and verifies its sign extension.</summary>
    /// <param name="source">Advances past the value.</param>
    /// <param name="precision">The associated logical channel's precision.</param>
    /// <returns>One unsigned or two's-complement value.</returns>
    /// <exception cref="InvalidDataException">The sample bytes or sign padding are invalid.</exception>
    private static long ReadValue(ref ReadOnlySpan<byte> source, Jpeg2000SamplePrecision precision)
    {
        const int MaxBits = 38;
        var bits = precision.Bits;
        var bytes = ((bits - 1) / Jpeg2000SamplePrecision.ByteBits) + 1;
        if (bits > MaxBits || bytes > source.Length)
        {
            throw new InvalidDataException("A JPX chroma-key value is truncated or has an invalid precision.");
        }

        var value = 0L;
        foreach (var next in source[..bytes])
        {
            value = (value << Jpeg2000SamplePrecision.ByteBits) | next;
        }

        source = source[bytes..];
        var mask = (1L << bits) - 1;
        var sign = precision.Signed ? 1L << (bits - 1) : 0;
        var normalized = ((value & mask) ^ sign) - sign;
        var wireMask = (1L << (bytes * Jpeg2000SamplePrecision.ByteBits)) - 1;
        return (normalized & wireMask) == value
            ? normalized
            : throw new InvalidDataException("A JPX chroma-key value uses invalid sign padding.");
    }
}
