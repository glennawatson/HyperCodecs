// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.OpenExr;

/// <summary>Reads bounded OpenEXR header and channel fields.</summary>
/// <param name="source">The bytes available to the current structure.</param>
internal ref struct OpenExrReader(ReadOnlySpan<byte> source)
{
    /// <summary>Gets the bytes not yet parsed.</summary>
    internal ReadOnlySpan<byte> Remaining { get; private set; } = source;

    /// <summary>Consumes one signed little-endian word.</summary>
    /// <returns>The decoded integer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(ReadBytes(sizeof(int)));

    /// <summary>Consumes a validated field.</summary>
    /// <param name="length">The number of bytes in the field.</param>
    /// <returns>The field bytes.</returns>
    /// <exception cref="InvalidDataException">The field exceeds the available input.</exception>
    internal ReadOnlySpan<byte> ReadBytes(int length)
    {
        if ((uint)length > (uint)Remaining.Length)
        {
            throw new InvalidDataException("Truncated OpenEXR field or invalid field length.");
        }

        var bytes = Remaining[..length];
        Remaining = Remaining[length..];
        return bytes;
    }

    /// <summary>Consumes a terminated name or an end-of-list marker.</summary>
    /// <param name="maximumLength">The name limit from the version flags, without its terminator.</param>
    /// <returns>The name bytes, without the terminator.</returns>
    /// <exception cref="InvalidDataException">The name is too long or unterminated.</exception>
    internal ReadOnlySpan<byte> ReadName(int maximumLength)
    {
        var terminator = Remaining[..Math.Min(Remaining.Length, maximumLength + 1)].IndexOf((byte)0);
        if (terminator < 0)
        {
            throw new InvalidDataException("Invalid OpenEXR name.");
        }

        return ReadBytes(terminator + 1)[..terminator];
    }
}
