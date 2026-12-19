// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Holds the custom table selections for one text region or dictionary.</summary>
internal ref struct HuffmanTableReferences
{
    /// <summary>The inline table references.</summary>
    private Entries _entries;

    /// <summary>Gets space for all table references without allocating a managed array.</summary>
    /// <param name="references">The inline table references.</param>
    /// <returns>The table reference slots.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Span<HuffmanTable> AsSpan(ref HuffmanTableReferences references) => references._entries;

    /// <summary>The inline custom table references.</summary>
    [InlineArray(Entries.Capacity)]
    private struct Entries
    {
        /// <summary>The maximum possible custom tables in T.88 section 7.4.3.1.2.</summary>
        internal const int Capacity = 8;

        /// <summary>The first table reference.</summary>
        private HuffmanTable _first;

        /// <summary>Gets the first table reference, which the inline array layout is built on.</summary>
        [UnscopedRef]
        internal ref HuffmanTable First => ref _first;
    }
}
