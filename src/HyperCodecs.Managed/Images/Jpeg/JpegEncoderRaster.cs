// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Holds the source raster for a single JPEG scan.</summary>
/// <param name="pixels">The packed input samples.</param>
/// <param name="size">The image dimensions.</param>
/// <param name="codedSize">The dimensions to write, including any container padding.</param>
/// <param name="stride">The source bytes between successive visible rows.</param>
/// <param name="sampling">The component count and sampling factors.</param>
/// <param name="layout">The packing and alpha treatment of the input.</param>
internal readonly ref struct JpegEncoderRaster(
    ReadOnlySpan<byte> pixels,
    ImageSize size,
    ImageSize codedSize,
    int stride,
    JpegEncoderSampling sampling,
    JpegEncoderLayout layout)
{
    /// <summary>Initializes a new instance of the <see cref="JpegEncoderRaster"/> struct over a packed image.</summary>
    /// <param name="pixels">The packed input samples.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="sampling">The component count and sampling factors.</param>
    /// <param name="layout">The packing and alpha treatment of the input.</param>
    internal JpegEncoderRaster(ReadOnlySpan<byte> pixels, ImageSize size, JpegEncoderSampling sampling, JpegEncoderLayout layout)
        : this(pixels, size, size, size.Width * layout.BytesPerPixel, sampling, layout)
    {
    }

    /// <summary>Gets the packed input samples.</summary>
    internal ReadOnlySpan<byte> Pixels { get; } = pixels;

    /// <summary>Gets the image dimensions.</summary>
    internal ImageSize Size { get; } = size;

    /// <summary>Gets the encoded dimensions, including replicated container edges.</summary>
    internal ImageSize CodedSize { get; } = codedSize;

    /// <summary>Gets the source row stride in bytes.</summary>
    internal int Stride { get; } = stride;

    /// <summary>Gets the component count and sampling factors.</summary>
    internal JpegEncoderSampling Sampling { get; } = sampling;

    /// <summary>Gets the packing and alpha treatment of the input.</summary>
    internal JpegEncoderLayout Layout { get; } = layout;
}
