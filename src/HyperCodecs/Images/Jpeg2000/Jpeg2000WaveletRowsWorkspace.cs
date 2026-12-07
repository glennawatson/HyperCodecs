// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds one component's rolling wavelet state and caller-provided storage.</summary>
/// <typeparam name="T">The coefficient type.</typeparam>
internal readonly ref struct Jpeg2000WaveletRowsWorkspace<T>
    where T : unmanaged
{
    /// <summary>Initializes a new instance of the <see cref="Jpeg2000WaveletRowsWorkspace{T}"/> struct.</summary>
    /// <param name="layout">The resolution layouts prepared for this component.</param>
    /// <param name="samples">Storage for the cached coefficient and lifting rows.</param>
    /// <param name="tags">Ownership tags for the cached rows.</param>
    /// <param name="line">Scratch for one horizontal transform.</param>
    internal Jpeg2000WaveletRowsWorkspace(ReadOnlySpan<Jpeg2000WaveletRowsResolution> layout, Span<T> samples, Span<uint> tags, Span<T> line)
        : this(layout, samples, tags, line, true)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000WaveletRowsWorkspace{T}"/> struct.</summary>
    /// <param name="layout">The resolved component spans.</param>
    /// <param name="samples">The existing sample cache.</param>
    /// <param name="tags">The tag storage for this component.</param>
    /// <param name="line">The row shared between horizontal transforms.</param>
    /// <param name="initialize">Whether to clear previous row ownership.</param>
    internal Jpeg2000WaveletRowsWorkspace(ReadOnlySpan<Jpeg2000WaveletRowsResolution> layout, Span<T> samples, Span<uint> tags, Span<T> line, bool initialize)
    {
        Layout = layout;
        Samples = samples;
        Tags = tags;
        Line = line;
        if (initialize)
        {
            tags.Fill(uint.MaxValue);
        }
    }

    /// <summary>Gets the component resolution layouts.</summary>
    internal ReadOnlySpan<Jpeg2000WaveletRowsResolution> Layout { get; }

    /// <summary>Gets the reusable row cache.</summary>
    internal Span<T> Samples { get; }

    /// <summary>Gets the row ownership tags.</summary>
    internal Span<uint> Tags { get; }

    /// <summary>Gets the horizontal synthesis scratch.</summary>
    internal Span<T> Line { get; }
}
