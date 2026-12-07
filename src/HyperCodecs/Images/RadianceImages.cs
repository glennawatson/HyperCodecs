// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Images.Radiance;

namespace HyperCodecs.Images;

/// <summary>Reads and writes Radiance RGBE high dynamic range images.</summary>
public static class RadianceImages
{
    /// <summary>The number of samples per decoded RGB pixel.</summary>
    private const int SamplesPerPixel = 3;

    /// <summary>Reads the dimensions of a Radiance RGBE image without decoding pixels.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions in pixels.</returns>
    /// <exception cref="InvalidDataException">The header or resolution is malformed.</exception>
    /// <exception cref="NotSupportedException">The format is not RGBE.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        RadianceHeader.Read(ref source, cancellationToken).Size;

    /// <summary>Gets the number of floating-point samples required for packed RGB output.</summary>
    /// <param name="size">The dimensions in pixels.</param>
    /// <returns>The number of samples.</returns>
    /// <exception cref="InvalidDataException">The dimensions do not fit in one output span.</exception>
    public static int GetSampleCount(ImageSize size)
    {
        var (width, height) = size;
        if (width <= 0 || height <= 0 || width > int.MaxValue / SamplesPerPixel / height)
        {
            throw new InvalidDataException("The Radiance image dimensions do not fit in a packed RGB buffer.");
        }

        return width * height * SamplesPerPixel;
    }

    /// <summary>Writes packed, top-down linear RGB samples without clamping or tone mapping.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The output buffer, at least three samples per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the image.</exception>
    /// <exception cref="InvalidDataException">The encoded image is malformed.</exception>
    /// <exception cref="NotSupportedException">The format is not RGBE.</exception>
    /// <remarks>Samples retain the exposure, color correction and primaries recorded in the file.</remarks>
    public static ImageSize Decode(ReadOnlySpan<byte> source, Span<float> destination, CancellationToken cancellationToken)
    {
        var layout = RadianceHeader.Read(ref source, cancellationToken);
        var sampleCount = GetSampleCount(layout.Size);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, sampleCount, nameof(destination));

        DecodeScanlines(source, MemoryMarshal.Cast<float, Vector3>(destination[..sampleCount]), layout, cancellationToken);
        return layout.Size;
    }

    /// <summary>Appends a Radiance RGBE image from packed, top-down linear RGB samples.</summary>
    /// <param name="pixels">The exact three samples per pixel, using the standard Radiance RGB primaries.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the image. An interrupted encode may leave partial output.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The sample count is wrong or a sample is outside the supported range.</exception>
    /// <exception cref="InvalidDataException">The dimensions do not fit in a packed RGB span.</exception>
    /// <remarks>Samples must be finite and nonnegative, and less than 2 to the power of 127. Values too small for RGBE become black.</remarks>
    public static void Encode(ReadOnlySpan<float> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, GetSampleCount(size), nameof(pixels));
        RadianceEncoder.EncodeLinear(MemoryMarshal.Cast<float, Vector3>(pixels), size, destination, cancellationToken);
    }

    /// <summary>Decodes scanlines using one rented buffer if planar encoding occurs.</summary>
    /// <param name="source">The encoded scanlines.</param>
    /// <param name="destination">The packed RGB output.</param>
    /// <param name="layout">The scanline positions and dimensions.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeScanlines(ReadOnlySpan<byte> source, Span<Vector3> destination, RadianceLayout layout, CancellationToken cancellationToken)
    {
        byte[]? planes = null;
        try
        {
            for (var line = 0; line < layout.ScanlineCount; line++)
            {
                var output = layout.GetScanline(line);
                if (RadianceScanline.TryReadPlanarHeader(ref source, layout.ScanlineLength, cancellationToken))
                {
                    var planeBytes = layout.ScanlineLength * sizeof(uint);
                    planes ??= ArrayPool<byte>.Shared.Rent(planeBytes);
                    RadianceScanline.DecodePlanar(ref source, planes.AsSpan(0, planeBytes), destination, output, cancellationToken);
                }
                else
                {
                    RadianceScanline.DecodeLegacy(ref source, destination, output, cancellationToken);
                }
            }
        }
        finally
        {
            if (planes is not null)
            {
                ArrayPool<byte>.Shared.Return(planes);
            }
        }
    }
}
