// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Writes lossless eight-bit JPEG-LS interchange images from opaque packed pixels.</summary>
internal static class JpegLsEncoder
{
    /// <summary>Writes gray as one component and RGB as a single line-interleaved scan.</summary>
    /// <param name="pixels">The exact packed, top-down, opaque RGBA8 pixels.</param>
    /// <param name="size">The image dimensions, up to 65,535 per axis.</param>
    /// <param name="destination">The writer to receive the image.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, JpegLsInterleave.Line, cancellationToken);

    /// <summary>Writes lossless pixels using the selected RGB scan layout and a single scan for gray.</summary>
    /// <param name="pixels">The exact packed, top-down, opaque RGBA8 pixels.</param>
    /// <param name="size">The image dimensions, up to 65,535 per axis.</param>
    /// <param name="destination">The writer to receive the image.</param>
    /// <param name="interleave">The desired RGB scan order.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    internal static void Encode(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        JpegLsInterleave interleave,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, (int)ushort.MaxValue, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, (int)ushort.MaxValue, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        ArgumentOutOfRangeException.ThrowIfNegative((int)interleave, nameof(interleave));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)interleave, (int)JpegLsInterleave.Sample, nameof(interleave));
        cancellationToken.ThrowIfCancellationRequested();

        var components = JpegLsInput.GetComponentCount(pixels, size, cancellationToken);
        JpegLsEncoderMarkers.WriteFrame(destination, size, components);
        if (components == 1 || interleave == JpegLsInterleave.None)
        {
            for (var component = 0; component < components; component++)
            {
                var layout = new JpegLsScanLayout(size, component, 1, JpegLsInterleave.None);
                JpegLsScanEncoder.Write(pixels, destination, layout, cancellationToken);
            }
        }
        else
        {
            var layout = new JpegLsScanLayout(size, 0, components, interleave);
            JpegLsScanEncoder.Write(pixels, destination, layout, cancellationToken);
        }

        JpegLsEncoderMarkers.WriteMarker(destination, JpegLsMarkers.EndOfImage);
    }
}
