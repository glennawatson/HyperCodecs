// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Psd;

/// <summary>Supplies composite planes from raw or compressed Photoshop data.</summary>
internal static class PsdRaster
{
    /// <summary>The index of the third colour plane.</summary>
    private const int Third = 2;

    /// <summary>The index of the fourth colour plane.</summary>
    private const int Fourth = 3;

    /// <summary>Decodes the merged raster into the caller's output span.</summary>
    /// <param name="composite">The checked file layout and composite data.</param>
    /// <param name="destination">The packed output buffer.</param>
    /// <param name="cancellationToken">Cancels decompression and pixel conversion.</param>
    internal static void Decode(in PsdComposite composite, Span<byte> destination, CancellationToken cancellationToken)
    {
        var planeBytes = composite.Header.RowBytes * composite.Header.Size.Height;
        if (composite.Compression == PsdCompression.Raw)
        {
            DecodeRaw(composite, destination, planeBytes, cancellationToken);
            return;
        }

        DecodeCompressed(composite, destination, planeBytes, cancellationToken);
    }

    /// <summary>Views the required raw planes directly in the encoded bytes.</summary>
    /// <param name="composite">The RAW composite.</param>
    /// <param name="destination">The packed output buffer.</param>
    /// <param name="planeBytes">The exact length of a plane.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    /// <exception cref="InvalidDataException">The raw bytes do not match the declared layout.</exception>
    private static void DecodeRaw(in PsdComposite composite, Span<byte> destination, int planeBytes, CancellationToken cancellationToken)
    {
        var source = composite.Data.Span;
        if (source.Length != (long)planeBytes * composite.Header.Channels)
        {
            throw new InvalidDataException("The raw Photoshop composite length does not match its dimensions.");
        }

        var colors = composite.Header.ColorChannels;
        var planes = new PsdPixelPlanes(
            source[..planeBytes],
            SlicePlane(source, 1, colors, planeBytes),
            SlicePlane(source, Third, colors, planeBytes),
            SlicePlane(source, Fourth, colors, planeBytes),
            SlicePlane(source, colors, composite.UsedChannels, planeBytes));
        PsdPixels.Decode(planes, destination, composite, cancellationToken);
    }

    /// <summary>Expands the compressed planes, pooling only the channels needed for output.</summary>
    /// <param name="composite">The compressed composite.</param>
    /// <param name="destination">The packed output buffer.</param>
    /// <param name="planeBytes">The exact length of a plane.</param>
    /// <param name="cancellationToken">Cancels expansion and pixel conversion.</param>
    private static void DecodeCompressed(in PsdComposite composite, Span<byte> destination, int planeBytes, CancellationToken cancellationToken)
    {
        var colors = composite.Header.ColorChannels;
        var count = composite.UsedChannels;
        Span<byte[]?> buffers = [null, null, null, null, null];
        byte[]? discard = null;
        try
        {
            for (var index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                buffers[index] = ArrayPool<byte>.Shared.Rent(planeBytes);
            }

            if (count < composite.Header.Channels)
            {
                discard = ArrayPool<byte>.Shared.Rent(composite.Header.RowBytes);
            }

            var discardRow = discard is null ? Span<byte>.Empty : discard.AsSpan(0, composite.Header.RowBytes);
            ReadCompressed(composite, buffers, discardRow, cancellationToken);
            var planes = new PsdPixelPlanes(
                GetPlane(buffers, 0, colors, planeBytes),
                GetPlane(buffers, 1, colors, planeBytes),
                GetPlane(buffers, Third, colors, planeBytes),
                GetPlane(buffers, Fourth, colors, planeBytes),
                GetPlane(buffers, colors, count, planeBytes));
            PsdPixels.Decode(planes, destination, composite, cancellationToken);
        }
        finally
        {
            ReturnBuffers(buffers, discard);
        }
    }

    /// <summary>Expands each input scanline to a kept plane or a discard buffer.</summary>
    /// <param name="composite">The compressed composite.</param>
    /// <param name="buffers">The pooled output planes.</param>
    /// <param name="discard">One scanline of space for ignored channels.</param>
    /// <param name="cancellationToken">Cancels expansion.</param>
    private static void ReadCompressed(in PsdComposite composite, Span<byte[]?> buffers, Span<byte> discard, CancellationToken cancellationToken)
    {
        if (composite.Compression == PsdCompression.PackBits)
        {
            ReadPackBits(composite, buffers, discard, cancellationToken);
            return;
        }

        ReadZip(composite, buffers, discard, cancellationToken);
    }

    /// <summary>Expands PackBits rows using the document's table width.</summary>
    /// <param name="composite">The PackBits composite.</param>
    /// <param name="buffers">The pooled output planes.</param>
    /// <param name="discard">One scanline of space for ignored channels.</param>
    /// <param name="cancellationToken">Cancels expansion.</param>
    /// <exception cref="InvalidDataException">The packed composite has excess bytes.</exception>
    private static void ReadPackBits(in PsdComposite composite, Span<byte[]?> buffers, Span<byte> discard, CancellationToken cancellationToken)
    {
        var header = composite.Header;
        var data = composite.Data.Span;
        var lengthBytes = header.Large ? sizeof(uint) : sizeof(ushort);
        var lengths = PsdSections.Take(ref data, (ulong)header.Size.Height * (uint)header.Channels * (uint)lengthBytes);
        var rowBytes = header.RowBytes;
        for (var channel = 0; channel < header.Channels; channel++)
        {
            var plane = channel < composite.UsedChannels ? buffers[channel] : null;
            for (var row = 0; row < header.Size.Height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var length = PsdPackBits.ReadLength(ref lengths, header.Large);
                var packed = PsdSections.Take(ref data, length);
                PsdPackBits.Decode(packed, GetRow(plane, discard, row, rowBytes), cancellationToken);
            }
        }

        if (!data.IsEmpty)
        {
            throw new InvalidDataException("The Photoshop PackBits composite has excess data.");
        }
    }

    /// <summary>Inflates consecutive rows in the single composite zlib stream.</summary>
    /// <param name="composite">The ZIP composite.</param>
    /// <param name="buffers">The pooled output planes.</param>
    /// <param name="discard">One scanline of space for ignored channels.</param>
    /// <param name="cancellationToken">Cancels inflation.</param>
    private static void ReadZip(in PsdComposite composite, Span<byte[]?> buffers, Span<byte> discard, CancellationToken cancellationToken)
    {
        var reader = new PsdZlibReader(composite.Data);
        try
        {
            var header = composite.Header;
            var rowBytes = header.RowBytes;
            var predicted = composite.Compression == PsdCompression.ZipPrediction;
            for (var channel = 0; channel < header.Channels; channel++)
            {
                var plane = channel < composite.UsedChannels ? buffers[channel] : null;
                for (var row = 0; row < header.Size.Height; row++)
                {
                    var output = GetRow(plane, discard, row, rowBytes);
                    reader.Read(output, cancellationToken);
                    if (predicted && plane is not null)
                    {
                        PsdPrediction.Decode(output, header.Depth);
                    }
                }
            }

            reader.Finish(cancellationToken);
        }
        finally
        {
            reader.Dispose();
        }
    }

    /// <summary>Returns the output for a scanline, including one that will be discarded.</summary>
    /// <param name="plane">The destination plane, or null for an ignored channel.</param>
    /// <param name="discard">The buffer for ignored scanlines.</param>
    /// <param name="row">The zero-based scanline number.</param>
    /// <param name="rowBytes">The exact scanline length.</param>
    /// <returns>The scanline's output space.</returns>
    private static Span<byte> GetRow(byte[]? plane, Span<byte> discard, int row, int rowBytes) =>
        plane is null ? discard : plane.AsSpan(row * rowBytes, rowBytes);

    /// <summary>Views an optional plane in the raw raster bytes.</summary>
    /// <param name="source">The raw planar raster.</param>
    /// <param name="index">The plane index.</param>
    /// <param name="present">The number of available planes for this lookup.</param>
    /// <param name="planeBytes">The length of a plane.</param>
    /// <returns>The plane if present; otherwise an empty span.</returns>
    private static ReadOnlySpan<byte> SlicePlane(ReadOnlySpan<byte> source, int index, int present, int planeBytes) =>
        index < present ? source.Slice(index * planeBytes, planeBytes) : [];

    /// <summary>Views an optional pooled plane in the compressed raster.</summary>
    /// <param name="buffers">The planes that were retained.</param>
    /// <param name="index">The plane index.</param>
    /// <param name="present">The number of available planes for this lookup.</param>
    /// <param name="planeBytes">The length of a plane.</param>
    /// <returns>The plane if present; otherwise an empty span.</returns>
    private static ReadOnlySpan<byte> GetPlane(Span<byte[]?> buffers, int index, int present, int planeBytes) =>
        index < present ? buffers[index].AsSpan(0, planeBytes) : [];

    /// <summary>Returns all buffers acquired by a decode, including a partially completed rent.</summary>
    /// <param name="buffers">The pooled planes.</param>
    /// <param name="discard">The buffer for ignored scanlines, if rented.</param>
    private static void ReturnBuffers(Span<byte[]?> buffers, byte[]? discard)
    {
        foreach (var buffer in buffers)
        {
            if (buffer is not null)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        if (discard is not null)
        {
            ArrayPool<byte>.Shared.Return(discard);
        }
    }
}
