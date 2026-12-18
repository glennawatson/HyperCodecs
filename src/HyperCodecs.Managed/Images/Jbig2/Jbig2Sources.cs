// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>References a page and its separate shared segments without joining the streams.</summary>
/// <param name="page">The embedded page segments or standalone file.</param>
/// <param name="globals">The separately embedded global segments, when present.</param>
/// <param name="mode">The permitted recovery for malformed embedded data.</param>
internal readonly ref struct Jbig2Sources(ReadOnlySpan<byte> page, ReadOnlySpan<byte> globals, Jbig2PdfReadMode mode)
{
    /// <summary>Initializes a new instance of the <see cref="Jbig2Sources"/> struct with strict validation.</summary>
    /// <param name="page">The encoded page or file.</param>
    /// <param name="globals">The optional global segments.</param>
    internal Jbig2Sources(ReadOnlySpan<byte> page, ReadOnlySpan<byte> globals)
        : this(page, globals, Jbig2PdfReadMode.Strict)
    {
    }

    /// <summary>Gets the page's encoded bytes.</summary>
    internal ReadOnlySpan<byte> Page { get; } = page;

    /// <summary>Gets the shared encoded bytes.</summary>
    internal ReadOnlySpan<byte> Globals { get; } = globals;

    /// <summary>Gets the recovery allowed for malformed embedded data.</summary>
    internal Jbig2PdfReadMode Mode { get; } = mode;

    /// <summary>Gets the stream containing a stored segment and its reference numbers.</summary>
    /// <param name="globalStream">Whether it comes from the separate global stream.</param>
    /// <returns>The encoded source bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> Select(bool globalStream) => globalStream ? Globals : Page;
}
