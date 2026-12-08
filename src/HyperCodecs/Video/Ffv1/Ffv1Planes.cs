// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Groups the caller's plane views for one frame without retaining the input.</summary>
/// <typeparam name="T">The storage type of one sample.</typeparam>
/// <param name="y">The plane of luma or grayscale samples.</param>
/// <param name="chromaBlue">The blue-difference samples, empty in grayscale.</param>
/// <param name="chromaRed">The red-difference samples, empty in grayscale.</param>
internal readonly ref struct Ffv1Planes<T>(ReadOnlySpan<T> y, ReadOnlySpan<T> chromaBlue, ReadOnlySpan<T> chromaRed)
{
    /// <summary>Gets the full-resolution luma samples.</summary>
    internal ReadOnlySpan<T> Y { get; } = y;

    /// <summary>Gets the full-resolution blue-difference samples.</summary>
    internal ReadOnlySpan<T> ChromaBlue { get; } = chromaBlue;

    /// <summary>Gets the full-resolution red-difference samples.</summary>
    internal ReadOnlySpan<T> ChromaRed { get; } = chromaRed;
}
