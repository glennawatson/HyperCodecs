// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Copies fixture bytes without modifying the retained test input.</summary>
internal static class FixtureByteCopies
{
    /// <summary>The bits in one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Generates the byte replacements and retained prefix for each fixture case.</summary>
    /// <param name="file">The unchanged fixture bytes.</param>
    /// <param name="maximumChanges">The most bytes that can be replaced.</param>
    /// <returns>The repeatable test generator.</returns>
    internal static Gen<FuzzDamagedFile> Changes(byte[] file, int maximumChanges)
    {
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new FuzzByteChange(position, value)).Array[1, maximumChanges];
        return Gen.Select(changes, Gen.Int[1, file.Length], (edits, length) => new FuzzDamagedFile(file, edits, length));
    }

    /// <summary>Copies a fixture and replaces one byte at a known offset.</summary>
    /// <param name="source">The unchanged fixture bytes.</param>
    /// <param name="offset">The byte offset.</param>
    /// <param name="value">The replacement byte.</param>
    /// <returns>The edited copy.</returns>
    internal static byte[] ReplaceByte(ReadOnlySpan<byte> source, int offset, byte value)
    {
        var copy = source.ToArray();
        copy[offset] = value;
        return copy;
    }

    /// <summary>Copies a fixture and maps a byte offset through that fixture's length.</summary>
    /// <param name="source">The nonempty fixture bytes.</param>
    /// <param name="offset">The offset, which may be beyond the end of the fixture.</param>
    /// <param name="value">The replacement byte.</param>
    /// <returns>The edited copy.</returns>
    internal static byte[] ReplaceByteWrapped(ReadOnlySpan<byte> source, int offset, byte value) =>
        ReplaceByte(source, offset % source.Length, value);

    /// <summary>Copies a possibly empty prefix of a fixture and flips one bit of the copy.</summary>
    /// <param name="source">The unchanged fixture bytes.</param>
    /// <param name="length">The prefix length, wrapped to the possible lengths.</param>
    /// <param name="bitIndex">The bit to flip, wrapped to the retained bits.</param>
    /// <returns>The edited copy.</returns>
    internal static byte[] TruncateAndFlip(ReadOnlySpan<byte> source, int length, int bitIndex)
    {
        var copy = source[..(length % (source.Length + 1))].ToArray();
        if (copy.Length > 0)
        {
            var bit = bitIndex % (copy.Length * ByteBits);
            copy[bit / ByteBits] ^= (byte)(1 << (bit % ByteBits));
        }

        return copy;
    }
}
