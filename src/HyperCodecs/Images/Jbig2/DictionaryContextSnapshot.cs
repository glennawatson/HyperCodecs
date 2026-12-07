// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Owns a dictionary's final bitmap contexts for T.88 sections 7.4.2.2 and E.3.8.</summary>
/// <param name="Layout">The template signature required to reuse the contexts.</param>
/// <param name="Buffer">The page-owned probability-state rental.</param>
internal readonly record struct DictionaryContextSnapshot(DictionaryContextLayout Layout, byte[] Buffer)
{
    /// <summary>Gets the saved statistics without the excess rental capacity.</summary>
    internal ReadOnlySpan<byte> Contexts => Buffer.AsSpan(0, Layout.ContextCount);

    /// <summary>Returns the saved statistics after all dictionary references have been resolved.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Release() => ArrayPool<byte>.Shared.Return(Buffer);
}
