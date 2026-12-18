// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Compression;

/// <summary>Decodes the byte-oriented, high-bit-first LZW stream shared by TIFF and PDF.</summary>
internal static class LzwReader
{
    /// <summary>Restores a stream without allocating a managed dictionary or output buffer.</summary>
    /// <param name="source">The complete encoded data.</param>
    /// <param name="destination">The maximum number of bytes permitted in the output.</param>
    /// <param name="earlyChange">The number of entries by which to advance code widening.</param>
    /// <param name="checkPadding">Whether to enforce PDF end-of-data padding.</param>
    /// <param name="cancellationToken">Cancels dictionary decoding.</param>
    /// <returns>The actual byte count.</returns>
    /// <exception cref="InvalidDataException">The codes are truncated, out of order, or expand past the destination.</exception>
    [SkipLocalsInit]
    internal static int Decode(ReadOnlySpan<byte> source, Span<byte> destination, int earlyChange, bool checkPadding, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<LzwDecodedString> entries = stackalloc LzwDecodedString[LzwCode.TableSize];
        var bits = new MostSignificantBitReader(source);
        if (ReadCode(ref bits, LzwCode.InitialWidth) != LzwCode.Clear)
        {
            throw new InvalidDataException("LZW data must begin with a clear code.");
        }

        var dictionary = new LzwReadDictionary(entries, earlyChange);
        var written = 0;
        var code = ReadCode(ref bits, dictionary.Width);
        while (code != LzwCode.End)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (code == LzwCode.Clear)
            {
                dictionary.Clear();
            }
            else
            {
                written += dictionary.Expand(code, destination, written);
            }

            code = ReadCode(ref bits, dictionary.Width);
        }

        if (checkPadding)
        {
            ValidatePadding(ref bits);
        }

        return written;
    }

    /// <summary>Reads a code without accepting bits beyond the input boundary.</summary>
    /// <param name="bits">The current input reader.</param>
    /// <param name="width">The active code width.</param>
    /// <returns>The next dictionary or control code.</returns>
    /// <exception cref="InvalidDataException">The input ends before the next code is complete.</exception>
    private static int ReadCode(ref MostSignificantBitReader bits, int width)
    {
        if (bits.BitsLeft < width)
        {
            throw new InvalidDataException("Truncated LZW code.");
        }

        return (int)bits.Read(width);
    }

    /// <summary>Checks the zero padding after the final code in a standalone PDF filter stream.</summary>
    /// <param name="bits">The input reader positioned after the end marker.</param>
    /// <exception cref="InvalidDataException">The end marker is followed by more than zero padding to the next byte boundary.</exception>
    private static void ValidatePadding(ref MostSignificantBitReader bits)
    {
        var remaining = bits.BitsLeft;
        if (remaining >= LzwCode.ByteBits || bits.Read((int)remaining) != 0)
        {
            throw new InvalidDataException("Invalid LZW padding after the end code.");
        }
    }
}
