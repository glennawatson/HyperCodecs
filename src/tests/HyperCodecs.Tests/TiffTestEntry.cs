// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One entry of a TIFF image file directory, described by its values rather than its bytes.</summary>
/// <param name="Tag">The tag number.</param>
/// <param name="Type">The TIFF field type.</param>
/// <param name="Values">The values; a rational contributes two values, a numerator then a denominator.</param>
internal readonly record struct TiffTestEntry(ushort Tag, ushort Type, IReadOnlyList<ulong> Values)
{
    /// <summary>The TIFF type of an unsigned byte.</summary>
    internal const ushort ByteType = 1;

    /// <summary>The TIFF type of an unsigned short.</summary>
    internal const ushort ShortType = 3;

    /// <summary>The TIFF type of an unsigned long.</summary>
    internal const ushort LongType = 4;

    /// <summary>The TIFF type of a rational.</summary>
    internal const ushort RationalType = 5;

    /// <summary>The BigTIFF type of an unsigned 64-bit integer.</summary>
    internal const ushort Long8Type = 16;

    /// <summary>Makes an entry holding one byte.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="value">The value.</param>
    /// <returns>The entry.</returns>
    internal static TiffTestEntry Byte(ushort tag, byte value) => new(tag, ByteType, [value]);

    /// <summary>Makes an entry holding shorts.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    internal static TiffTestEntry Short(ushort tag, params ulong[] values) => new(tag, ShortType, values);

    /// <summary>Makes an entry holding longs.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    internal static TiffTestEntry Long(ushort tag, params ulong[] values) => new(tag, LongType, values);

    /// <summary>Makes an entry holding BigTIFF 64-bit integers.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    internal static TiffTestEntry Long8(ushort tag, params ulong[] values) => new(tag, Long8Type, values);

    /// <summary>Makes an entry holding one rational.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator.</param>
    /// <returns>The entry.</returns>
    internal static TiffTestEntry Rational(ushort tag, uint numerator, uint denominator) => new(tag, RationalType, [numerator, denominator]);
}
