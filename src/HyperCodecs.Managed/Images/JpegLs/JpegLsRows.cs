// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Two component-planar prediction row buffers with virtual edge samples.</summary>
internal readonly ref struct JpegLsRows
{
    /// <summary>One virtual sample on either side of a reconstructed row.</summary>
    internal const int BorderSamples = 2;

    /// <summary>The length of one padded row.</summary>
    private readonly int _stride;

    /// <summary>The previous rows, including the edge samples.</summary>
    private readonly Span<ushort> _previous;

    /// <summary>The current rows, including the edge samples.</summary>
    private readonly Span<ushort> _current;

    /// <summary>Initializes a new instance of the <see cref="JpegLsRows"/> struct.</summary>
    /// <param name="samples">The two component-planar row buffers.</param>
    /// <param name="stride">The number of samples per padded row.</param>
    internal JpegLsRows(Span<ushort> samples, int stride)
    {
        _stride = stride;
        var secondRow = samples.Length >> 1;
        _current = samples[..secondRow];
        _previous = samples[secondRow..];
    }

    /// <summary>Initializes a new instance of the <see cref="JpegLsRows"/> struct.</summary>
    /// <param name="previous">The reconstructed preceding component rows.</param>
    /// <param name="current">The component row buffers for the next row.</param>
    /// <param name="stride">The number of samples per padded row.</param>
    private JpegLsRows(Span<ushort> previous, Span<ushort> current, int stride)
    {
        _stride = stride;
        _previous = previous;
        _current = current;
    }

    /// <summary>Gets the width in reconstructed samples, excluding edge samples.</summary>
    internal int Width => _stride - BorderSamples;

    /// <summary>Gets the number of component rows.</summary>
    internal int Count => _current.Length / _stride;

    /// <summary>Gets one previous row including its virtual edge samples.</summary>
    /// <param name="component">The component index in scan order.</param>
    /// <returns>The row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<ushort> Previous(int component) => _previous.Slice(component * _stride, _stride);

    /// <summary>Gets one current row including its virtual edge samples.</summary>
    /// <param name="component">The component index in scan order.</param>
    /// <returns>The row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<ushort> Current(int component) => _current.Slice(component * _stride, _stride);

    /// <summary>Clears both buffers at a restart boundary.</summary>
    internal void Reset()
    {
        _previous.Clear();
        _current.Clear();
    }

    /// <summary>Promotes the current rows to previous rows and sets the virtual samples.</summary>
    /// <returns>The row buffers for the next prediction step.</returns>
    internal JpegLsRows Advance()
    {
        for (var start = 0; start < _current.Length; start += _stride)
        {
            // Ra at the left edge is Rb; Rc keeps the previous row's virtual Ra.
            _previous[start] = _current[start + 1];
            _current[start + Width + 1] = _current[start + Width];
        }

        return new(_current, _previous, _stride);
    }
}
