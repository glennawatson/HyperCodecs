// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>A T.88 pattern dictionary, kept as the original packed collective bitmap.</summary>
/// <param name="Size">The dimensions of one pattern.</param>
/// <param name="Count">The number of horizontal patterns.</param>
/// <param name="Stride">The byte stride of the collective bitmap.</param>
/// <param name="Buffer">The rented bitmap owned by the page resource registry.</param>
internal readonly record struct PatternDictionary(ImageSize Size, int Count, int Stride, byte[] Buffer)
{
    /// <summary>Gets the writable collective bitmap without the unused rental capacity.</summary>
    internal Span<byte> Pixels => Buffer.AsSpan(0, Stride * Size.Height);

    /// <summary>Returns the collective storage once the page no longer needs the dictionary.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Release() => ArrayPool<byte>.Shared.Return(Buffer);
}
