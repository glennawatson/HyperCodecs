// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Pict;

/// <summary>Encodes PackBits runs within a single QuickDraw colour plane.</summary>
internal static class PictPackBitsWriter
{
    /// <summary>The maximum number of samples represented by one PackBits command.</summary>
    private const int RunLimit = 128;

    /// <summary>A repeat run must save at least one byte to offset a possible extra literal command.</summary>
    private const int RepeatMinimum = 3;

    /// <summary>The third sample of a potential repeat run.</summary>
    private const int ThirdSample = RepeatMinimum - 1;

    /// <summary>Returns the highest byte count needed to encode one colour plane.</summary>
    /// <param name="sampleCount">The number of input bytes.</param>
    /// <returns>The uncompressed bytes plus at most one control byte for each full or partial literal run.</returns>
    internal static int MaximumLength(int sampleCount) => sampleCount + ((sampleCount + RunLimit - 1) / RunLimit);

    /// <summary>Encodes a colour plane without crossing its sample boundary.</summary>
    /// <param name="source">One decoded plane.</param>
    /// <param name="destination">Space for the worst-case packed bytes.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int Pack(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var written = 0;
        while (!source.IsEmpty)
        {
            if (StartsRepeat(source))
            {
                var repeat = RepeatLength(source);
                destination[written] = unchecked((byte)(1 - repeat));
                destination[written + 1] = source[0];
                written += sizeof(ushort);
                source = source[repeat..];
                continue;
            }

            var literal = LiteralLength(source);
            destination[written] = (byte)(literal - 1);
            source[..literal].CopyTo(destination[(written + 1)..]);
            written += literal + 1;
            source = source[literal..];
        }

        return written;
    }

    /// <summary>Checks for a repeat long enough to save space.</summary>
    /// <param name="source">The remaining samples.</param>
    /// <returns>Whether the first three bytes agree.</returns>
    private static bool StartsRepeat(ReadOnlySpan<byte> source) =>
        source.Length >= RepeatMinimum && source[0] == source[1] && source[0] == source[ThirdSample];

    /// <summary>Finds the first sample that differs from the first byte, bounded by the run limit.</summary>
    /// <param name="source">The remaining samples, beginning with a known repeat.</param>
    /// <returns>The number of consecutive equal bytes to encode.</returns>
    private static int RepeatLength(ReadOnlySpan<byte> source)
    {
        var limit = Math.Min(source.Length, RunLimit);
        var next = source[RepeatMinimum..limit].IndexOfAnyExcept(source[0]);
        return next < 0 ? limit : RepeatMinimum + next;
    }

    /// <summary>Finds the first repeat or the maximum length of a literal run.</summary>
    /// <param name="source">The remaining samples, starting with a literal.</param>
    /// <returns>The number of consecutive bytes to copy unchanged.</returns>
    private static int LiteralLength(ReadOnlySpan<byte> source)
    {
        var limit = Math.Min(source.Length, RunLimit);
        for (var i = 1; i < limit && i <= source.Length - RepeatMinimum; i++)
        {
            if (source[i] == source[i + 1] && source[i] == source[i + ThirdSample])
            {
                return i;
            }
        }

        return limit;
    }
}
