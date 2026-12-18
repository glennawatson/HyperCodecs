// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Dng;

/// <summary>Reads JPEG lossless sample sequences as Digital Negative strips or tiles.</summary>
internal static class DngLosslessJpeg
{
    /// <summary>Decodes one lossless JPEG segment and writes its samples in TIFF raster order.</summary>
    /// <param name="source">The complete JPEG strip or tile payload.</param>
    /// <param name="target">The raw image destination and the segment's visible bounds.</param>
    /// <param name="cancellationToken">Cancels frame parsing, JPEG decoding and placement.</param>
    internal static void Decode(ReadOnlySpan<byte> source, DngRawTarget target, CancellationToken cancellationToken)
    {
        var count = target.StoredRowSamples * target.Segment.StoredHeight;
        ValidateFrame(source, count, target.Layout.BitsPerSample, cancellationToken);
        var rented = ArrayPool<ushort>.Shared.Rent(count);
        try
        {
            var samples = rented.AsSpan(0, count);
            _ = JpegLossless.DecodeRaw(source, samples, cancellationToken);
            WriteVisibleSamples(samples, target, cancellationToken);
        }
        finally
        {
            ArrayPool<ushort>.Shared.Return(rented);
        }
    }

    /// <summary>Places the lossless samples in the visible image, skipping tile padding.</summary>
    /// <param name="samples">The interleaved JPEG samples, including any tile padding.</param>
    /// <param name="target">The raw image destination and segment geometry.</param>
    /// <param name="cancellationToken">Cancels raw row placement.</param>
    private static void WriteVisibleSamples(ReadOnlySpan<ushort> samples, DngRawTarget target, CancellationToken cancellationToken)
    {
        for (var row = 0; row < target.Segment.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = samples.Slice(row * target.StoredRowSamples, target.VisibleRowSamples);
            if (target.IsContiguous)
            {
                DngSampleWidening.WriteWords(current, target.ContiguousRow(row));
                continue;
            }

            for (var sample = 0; sample < current.Length; sample++)
            {
                target.Write(row, sample, current[sample]);
            }
        }
    }

    /// <summary>Checks the JPEG sample count against the TIFF segment geometry before renting a buffer.</summary>
    /// <param name="source">The encoded lossless JPEG.</param>
    /// <param name="count">The number of samples declared for the strip or tile.</param>
    /// <param name="bits">The precision declared by the DNG raw directory.</param>
    /// <param name="cancellationToken">Cancels JPEG header parsing.</param>
    /// <exception cref="InvalidDataException">The JPEG process, precision or sample count does not match the strip or tile.</exception>
    private static void ValidateFrame(ReadOnlySpan<byte> source, int count, int bits, CancellationToken cancellationToken)
    {
        var frame = JpegHeader.Read(source, sizeOnly: true, cancellationToken);
        if (frame.Process != JpegMarker.StartOfFrame3 || frame.Precision != bits || (long)frame.Size.Width * frame.Size.Height * frame.Components != count)
        {
            throw new InvalidDataException("The lossless JPEG process, precision or sample count does not match the Digital Negative segment.");
        }
    }
}
