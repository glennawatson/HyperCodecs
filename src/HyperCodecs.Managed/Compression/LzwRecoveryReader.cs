// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Compression;

/// <summary>Decodes all readable PDF LZW codes into a growable buffer.</summary>
internal static class LzwRecoveryReader
{
    /// <summary>Decodes data without requiring the initial clear, the ending code, or padding.</summary>
    /// <typeparam name="TBuffer">The output buffer type.</typeparam>
    /// <param name="source">The encoded data.</param>
    /// <param name="destination">The growable output.</param>
    /// <param name="earlyChange">The number of entries by which to advance a width increase.</param>
    /// <param name="cancellationToken">Cancels between codes.</param>
    /// <returns>False when an undefined code cut the output short.</returns>
    [SkipLocalsInit]
    internal static bool Decode<TBuffer>(scoped ReadOnlySpan<byte> source, scoped ref TBuffer destination, int earlyChange, CancellationToken cancellationToken)
        where TBuffer : ILzwDecodeBuffer, allows ref struct
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<LzwDecodedString> entries = stackalloc LzwDecodedString[LzwCode.TableSize];
        var dictionary = new LzwReadDictionary(entries, earlyChange);
        var bits = new MostSignificantBitReader(source);
        var written = destination.WrittenSpan.Length;
        while (bits.BitsLeft >= dictionary.Width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var code = (int)bits.Read(dictionary.Width);
            if (code == LzwCode.End)
            {
                break;
            }

            if (code == LzwCode.Clear)
            {
                dictionary.Clear();
                continue;
            }

            var length = Append(code, dictionary, ref destination);
            if (length == 0)
            {
                return false;
            }

            dictionary.Insert(written, length);
            written += length;
        }

        return true;
    }

    /// <summary>Appends a literal or a string copied from earlier output.</summary>
    /// <typeparam name="TBuffer">The output buffer type.</typeparam>
    /// <param name="code">The code to expand.</param>
    /// <param name="dictionary">The active string table.</param>
    /// <param name="destination">The growable output.</param>
    /// <returns>The string length, or zero for an undefined code.</returns>
    private static int Append<TBuffer>(int code, scoped LzwReadDictionary dictionary, scoped ref TBuffer destination)
        where TBuffer : ILzwDecodeBuffer, allows ref struct
    {
        if (code < LzwCode.Clear)
        {
            destination.GetSpan(1)[0] = (byte)code;
            destination.Advance(1);
            return 1;
        }

        if (!dictionary.TryResolve(code, out var entry, out var repeatsFirstByte))
        {
            return 0;
        }

        var (offset, length) = entry;
        var count = repeatsFirstByte ? length + 1 : length;
        var target = destination.GetSpan(count);
        LzwReadDictionary.CopyString(destination.WrittenSpan.Slice(offset, length), target, repeatsFirstByte);
        destination.Advance(count);
        return count;
    }
}
