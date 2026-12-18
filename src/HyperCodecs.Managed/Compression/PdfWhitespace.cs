// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression;

/// <summary>The PDF white-space characters (ISO 32000-2 table 1), which the ASCII filters skip.</summary>
public static class PdfWhitespace
{
    /// <summary>Null, tab, line feed, form feed, carriage return and space.</summary>
    public static readonly SearchValues<byte> Characters = SearchValues.Create("\0\t\n\f\r "u8);

    /// <summary>Determines whether a byte is PDF white space.</summary>
    /// <param name="value">The byte.</param>
    /// <returns>Whether the filters skip the byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Contains(byte value) => Characters.Contains(value);
}
