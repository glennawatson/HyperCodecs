// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Vp8;

/// <summary>A tightly packed input plane and its padded current reconstruction strip.</summary>
/// <param name="input">The original visible samples.</param>
/// <param name="reconstructed">One reconstructed macroblock row and its top reference line.</param>
/// <param name="width">The unpadded width.</param>
/// <param name="height">The unpadded height.</param>
/// <param name="stride">The padded reconstruction stride.</param>
internal readonly ref struct Vp8EncoderPlane(ReadOnlySpan<byte> input, Span<byte> reconstructed, int width, int height, int stride)
{
    /// <summary>Gets the original samples.</summary>
    internal ReadOnlySpan<byte> Input { get; } = input;

    /// <summary>Gets the reconstruction storage.</summary>
    internal Span<byte> Reconstructed { get; } = reconstructed;

    /// <summary>Gets the visible width.</summary>
    internal int Width { get; } = width;

    /// <summary>Gets the visible height.</summary>
    internal int Height { get; } = height;

    /// <summary>Gets the padded width of the reconstruction strip.</summary>
    internal int Stride { get; } = stride;

    /// <summary>Preserves the bottom line as the reference for the next macroblock row.</summary>
    /// <param name="lastRow">The strip index of the bottom line.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void KeepBottom(int lastRow) => Reconstructed.Slice(lastRow * Stride, Stride).CopyTo(Reconstructed);
}
