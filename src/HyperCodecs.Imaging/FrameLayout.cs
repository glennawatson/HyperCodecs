// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Checks caller buffers against their layout before an operation touches them.</summary>
internal static class FrameLayout
{
    /// <summary>Throws unless the layout has positive dimensions, rows wide enough for their pixels, and a buffer long enough for every row.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="length">The buffer length.</param>
    /// <param name="parameterName">The name reported in the exception.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout or buffer does not fit.</exception>
    internal static void Validate(ImageBufferLayout layout, int length, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(layout.Size.Width, parameterName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(layout.Size.Height, parameterName);
        ArgumentOutOfRangeException.ThrowIfLessThan((long)layout.Stride, (long)layout.Size.Width * FramePixel.Bytes, parameterName);
        var required = ((long)(layout.Size.Height - 1) * layout.Stride) + ((long)layout.Size.Width * FramePixel.Bytes);
        ArgumentOutOfRangeException.ThrowIfLessThan(length, required, parameterName);
    }

    /// <summary>Gets the bytes of one row's pixels.</summary>
    /// <param name="pixels">The buffer.</param>
    /// <param name="layout">The checked layout.</param>
    /// <param name="row">The row index.</param>
    /// <returns>The row's pixels, without any padding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Span<byte> Row(Span<byte> pixels, ImageBufferLayout layout, int row) =>
        pixels.Slice(row * layout.Stride, layout.Size.Width * FramePixel.Bytes);

    /// <summary>Gets the bytes of one row's pixels.</summary>
    /// <param name="pixels">The buffer.</param>
    /// <param name="layout">The checked layout.</param>
    /// <param name="row">The row index.</param>
    /// <returns>The row's pixels, without any padding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> Row(ReadOnlySpan<byte> pixels, ImageBufferLayout layout, int row) =>
        pixels.Slice(row * layout.Stride, layout.Size.Width * FramePixel.Bytes);
}
