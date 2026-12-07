// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression;

/// <summary>Defines the byte-oriented, high-bit-first LZW codes shared by TIFF and PDF.</summary>
internal static class LzwCode
{
    /// <summary>The number of bits in a literal.</summary>
    internal const int ByteBits = 8;

    /// <summary>The first width used after a clear code.</summary>
    internal const int InitialWidth = 9;

    /// <summary>The largest code width.</summary>
    internal const int MaximumWidth = 12;

    /// <summary>The number of addressable dictionary entries.</summary>
    internal const int TableSize = 1 << MaximumWidth;

    /// <summary>The marker that clears the dictionary.</summary>
    internal const int Clear = byte.MaxValue + 1;

    /// <summary>The end-of-data marker.</summary>
    internal const int End = Clear + 1;

    /// <summary>The first dictionary string beyond the literal and control codes.</summary>
    internal const int FirstString = End + 1;

    /// <summary>The one-code-early transition used by TIFF and by default in PDF.</summary>
    internal const int EarlyChange = 1;
}
