// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A window positioned at a tile in either an RGBA raster or native component planes.</summary>
internal readonly ref struct Jpeg2000TileOutput
{
    /// <summary>Initializes a new instance of the <see cref="Jpeg2000TileOutput"/> struct for a packed raster.</summary>
    /// <param name="pixels">The packed image.</param>
    /// <param name="stride">The number of pixels between output rows.</param>
    internal Jpeg2000TileOutput(Span<byte> pixels, int stride)
    {
        Pixels = pixels;
        Stride = stride;
    }

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000TileOutput"/> struct for separate component planes.</summary>
    /// <param name="samples">The output component planes.</param>
    /// <param name="size">The common plane dimensions.</param>
    /// <param name="precisions">The output range of every component.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    internal Jpeg2000TileOutput(Span<int> samples, ImageSize size, ReadOnlySpan<Jpeg2000SamplePrecision> precisions, int reduction)
    {
        Samples = samples;
        Precisions = precisions;
        Stride = size.Width;
        PlaneLength = size.Width * size.Height;
        Reduction = reduction;
    }

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000TileOutput"/> struct for independently sampled planes.</summary>
    /// <param name="samples">The complete native sample buffer.</param>
    /// <param name="planes">The size, offsets and precision of each plane.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    internal Jpeg2000TileOutput(Span<int> samples, ReadOnlySpan<Jpeg2000ComponentPlane> planes, int reduction)
    {
        Samples = samples;
        Planes = planes;
        Reduction = reduction;
    }

    /// <summary>Gets the writable image starting at this tile.</summary>
    internal Span<byte> Pixels { get; init; }

    /// <summary>Gets the component buffer offset to the tile in the first plane.</summary>
    internal Span<int> Samples { get; init; }

    /// <summary>Gets the native component samples' bit depths and signedness.</summary>
    internal ReadOnlySpan<Jpeg2000SamplePrecision> Precisions { get; }

    /// <summary>Gets the independently sampled destination layouts, or an empty span for equal sampling.</summary>
    internal ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; }

    /// <summary>Gets the stride in samples between component planes.</summary>
    internal int PlaneLength { get; }

    /// <summary>Gets the distance between output rows in pixels.</summary>
    internal int Stride { get; }

    /// <summary>Gets the number of finest wavelet resolutions to omit.</summary>
    internal int Reduction { get; }

    /// <summary>Gets whether to write native component samples rather than RGBA.</summary>
    internal bool IsPlanar => !Precisions.IsEmpty || !Planes.IsEmpty;

    /// <summary>Starts the window at a tile offset on the reference grid.</summary>
    /// <param name="offset">The distance from the start of the image in pixels.</param>
    /// <returns>The tile output window.</returns>
    internal Jpeg2000TileOutput At(int offset) => IsPlanar
        ? this with { Samples = Samples[offset..] }
        : this with { Pixels = Pixels[(offset * ImageSize.PixelBytes)..] };
}
