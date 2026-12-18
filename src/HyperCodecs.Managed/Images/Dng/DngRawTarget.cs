// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dng;

/// <summary>Places a raw strip or tile in the caller's interleaved image buffer.</summary>
internal readonly ref struct DngRawTarget
{
    /// <summary>The complete destination image.</summary>
    private readonly Span<uint> _destination;

    /// <summary>The number of channels in this part of the image.</summary>
    private readonly int _segmentChannels;

    /// <summary>Initializes a new instance of the <see cref="DngRawTarget"/> struct.</summary>
    /// <param name="destination">The full interleaved output image.</param>
    /// <param name="layout">The output image geometry and number of samples per pixel.</param>
    /// <param name="segment">The strip or tile to place in the image.</param>
    /// <param name="segmentChannels">The number of samples per segment pixel, or one for separate planes.</param>
    /// <exception cref="InvalidDataException">The segment sample count does not fit in a managed span.</exception>
    internal DngRawTarget(Span<uint> destination, scoped in DngRawLayout layout, DngSegment segment, int segmentChannels)
    {
        if (segment.StoredWidth > int.MaxValue / segment.StoredHeight / segmentChannels)
        {
            throw new InvalidDataException("The Digital Negative segment is too large.");
        }

        _destination = destination;
        _segmentChannels = segmentChannels;
        Layout = layout;
        Segment = segment;
    }

    /// <summary>Gets the full image layout.</summary>
    internal DngRawLayout Layout { get; }

    /// <summary>Gets the segment geometry.</summary>
    internal DngSegment Segment { get; }

    /// <summary>Gets the sample count in one encoded row.</summary>
    internal int StoredRowSamples => Segment.StoredWidth * _segmentChannels;

    /// <summary>Gets the sample count in the visible part of one row.</summary>
    internal int VisibleRowSamples => Segment.Width * _segmentChannels;

    /// <summary>Gets whether each segment row can be copied into a contiguous destination row.</summary>
    internal bool IsContiguous => _segmentChannels == Layout.SamplesPerPixel;

    /// <summary>Gets one visible destination row for an interleaved segment.</summary>
    /// <param name="row">The zero-based row relative to the segment.</param>
    /// <returns>The contiguous slice holding that part of the full destination row.</returns>
    internal Span<uint> ContiguousRow(int row)
    {
        var pixel = ((Segment.Y + row) * Layout.Size.Width) + Segment.X;
        return _destination.Slice(pixel * Layout.SamplesPerPixel, VisibleRowSamples);
    }

    /// <summary>Writes one visible sample in interleaved image order.</summary>
    /// <param name="row">The zero-based row relative to the segment.</param>
    /// <param name="sample">The zero-based sample index within that segment row.</param>
    /// <param name="value">The reconstructed unsigned sample.</param>
    internal void Write(int row, int sample, uint value)
    {
        var pixel = ((Segment.Y + row) * Layout.Size.Width) + Segment.X;
        var first = (pixel * Layout.SamplesPerPixel) + Segment.Plane;
        var index = IsContiguous ? first + sample : first + (sample * Layout.SamplesPerPixel);
        _destination[index] = value;
    }
}
