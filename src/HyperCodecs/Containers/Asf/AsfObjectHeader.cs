// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Asf;

/// <summary>The identifier and size that start every ASF object.</summary>
/// <param name="Identifier">The object's identifier.</param>
/// <param name="Offset">The file offset of the object's first byte.</param>
/// <param name="Size">The size in bytes the object claims, headers included.</param>
internal readonly record struct AsfObjectHeader(Guid Identifier, long Offset, long Size)
{
    /// <summary>The bytes of an object's identifier and size.</summary>
    internal const int Length = 24;

    /// <summary>The bytes of an identifier.</summary>
    internal const int GuidLength = 16;

    /// <summary>The first four bytes of a header object as a big-endian number, which names an ASF file.</summary>
    internal const uint HeaderSignature = 0x3026B275;

    /// <summary>Gets the offset of the object's data, past its identifier and size.</summary>
    internal long Data => Offset + Length;

    /// <summary>Gets the offset of the object that follows this one; only meaningful when the object fits.</summary>
    internal long Next => Offset + Size;

    /// <summary>Reads an object header.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the header.</param>
    /// <param name="end">The offset the header must end by.</param>
    /// <returns>The header, or <see langword="null"/> when no whole header lies before <paramref name="end"/> or its size is smaller than a header.</returns>
    internal static AsfObjectHeader? Read(FileWindow window, long offset, long end)
    {
        if (offset < 0 || offset > end - Length)
        {
            return null;
        }

        var bytes = window.Get(offset, Length);
        if (bytes.Length < Length)
        {
            return null;
        }

        var size = BinaryPrimitives.ReadInt64LittleEndian(bytes[GuidLength..]);
        return size < Length ? null : new(new(bytes[..GuidLength], false), offset, size);
    }

    /// <summary>Checks whether the whole object lies before an offset.</summary>
    /// <param name="end">The offset the object must end by.</param>
    /// <returns>Whether the claimed size fits.</returns>
    internal bool FitsWithin(long end) => Size <= end - Offset;
}
