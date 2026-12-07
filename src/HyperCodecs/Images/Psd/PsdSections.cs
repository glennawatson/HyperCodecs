// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>Reads the bounded sections ahead of the composite pixel data.</summary>
internal static class PsdSections
{
    /// <summary>The signature for image resource blocks and narrow layer tags.</summary>
    internal const uint ImageResourceSignature = 0x3842494D;

    /// <summary>Reads a section with a PSD or PSB length.</summary>
    /// <param name="source">Bytes starting with the section length, advanced past its body.</param>
    /// <param name="large">Whether the length occupies eight bytes.</param>
    /// <returns>The section body.</returns>
    internal static ReadOnlySpan<byte> Read(scoped ref ReadOnlySpan<byte> source, bool large)
    {
        var length = large
            ? BinaryPrimitives.ReadUInt64BigEndian(Take(ref source, sizeof(ulong)))
            : BinaryPrimitives.ReadUInt32BigEndian(Take(ref source, sizeof(uint)));
        return Take(ref source, length);
    }

    /// <summary>Takes a bounded prefix and advances the cursor.</summary>
    /// <param name="source">The remaining bytes in the containing section.</param>
    /// <param name="length">The requested prefix length.</param>
    /// <returns>The requested prefix.</returns>
    /// <exception cref="InvalidDataException">The declared length exceeds the available bytes.</exception>
    internal static ReadOnlySpan<byte> Take(scoped ref ReadOnlySpan<byte> source, ulong length)
    {
        if (length > (ulong)source.Length)
        {
            throw new InvalidDataException("A Photoshop section or scanline exceeds its containing data.");
        }

        var count = (int)length;
        var bytes = source[..count];
        source = source[count..];
        return bytes;
    }
}
