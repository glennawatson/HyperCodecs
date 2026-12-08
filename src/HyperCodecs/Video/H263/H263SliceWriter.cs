// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Writes the Annex K slice layer of an H.263 picture.</summary>
internal static class H263SliceWriter
{
    /// <summary>Writes and reconstructs the macroblocks of each slice.</summary>
    /// <param name="writer">The bit writer immediately after the picture header.</param>
    /// <param name="picture">The fixed picture parameters and sample buffers.</param>
    /// <param name="above">The reusable prior-row motion vectors.</param>
    /// <param name="factors">The forward transform weights.</param>
    /// <param name="quantizers">The requested luma quantizers and optional deblocking map.</param>
    /// <param name="destination">Receives completed bytes.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    internal static void Write(
        scoped ref MostSignificantBitWriter writer,
        in H263PictureToEncode picture,
        scoped Span<H263MotionVector> above,
        scoped ReadOnlySpan<float> factors,
        scoped H263WriteQuantizers quantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var format = picture.Format.Geometry;
        var layout = H263SliceLayout.Create(format, picture.Coding.Slices);
        var history = picture.IntraHistory;
        history?.StartPicture(above.Length);
        var sliceCount = layout.Count;
        for (var index = 0; index < sliceCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tile = layout.At(index, picture.Quantizer);
            H263SliceHeaders.Write(ref writer, format, tile.Region, index == 0, picture.Coding.SliceFrameIdentifier);
            var scan = H263SliceScan.Create(tile.Region, above.Length);
            var position = scan.Start;
            var quantizer = tile.Region.Quantizer;
            history?.StartSlice(scan.LeftColumn, scan.ColumnLimit - scan.LeftColumn);
            history?.StartRow();
            H263MotionVector left = default;
            for (var block = 0; block < tile.MacroblockCount; block++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var address = (position.Row * above.Length) + position.Column;
                var current = quantizers.At(address, quantizer);
                var quantization = new H263MacroblockQuantization(quantizer, current, picture.Coding.UsesModifiedQuantization);
                quantizer = current;
                var predictor = picture.Reference is null ? default : scan.Predict(above, left, position);
                left = H263PictureWriter.WriteMacroblock(ref writer, picture, position, predictor, quantization, factors, out var isCoded);
                quantizers.Deblocking.Set(position, current, isCoded);
                above[position.Column] = left;
                position = scan.Next(position);
                if (position.Column == scan.LeftColumn)
                {
                    history?.StartRow();
                    left = default;
                }

                H263PictureWriter.FlushChunk(ref writer, destination);
            }
        }
    }

    /// <summary>Writes the slice headers and skip flags of a picture identical to its reference.</summary>
    /// <param name="format">The picture source format.</param>
    /// <param name="time">The picture clock and its counter.</param>
    /// <param name="quantizer">The initial quantizer.</param>
    /// <param name="coding">The advanced picture coding modes.</param>
    /// <param name="destination">Receives the picture bytes in bounded chunks.</param>
    /// <param name="cancellationToken">Cancels between slices.</param>
    [SkipLocalsInit]
    internal static void WriteSkipped(
        in H263SourceFormat format,
        H263EncodeTime time,
        int quantizer,
        in H263PictureCoding coding,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        Span<byte> scratch = stackalloc byte[H263PictureWriter.ChunkBytes];
        var writer = new MostSignificantBitWriter(scratch);
        H263PictureHeader.WriteWithCoding(ref writer, format, time, quantizer, predictive: true, coding);
        var layout = H263SliceLayout.Create(format.Geometry, coding.Slices);
        var sliceCount = layout.Count;
        for (var index = 0; index < sliceCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tile = layout.At(index, quantizer);
            H263SliceHeaders.Write(ref writer, format.Geometry, tile.Region, index == 0, coding.SliceFrameIdentifier);
            H263PictureWriter.WriteSkipFlags(ref writer, tile.MacroblockCount);
            H263PictureWriter.FlushChunk(ref writer, destination);
        }

        _ = writer.Complete();
        destination.Write(writer.WrittenSpan);
    }
}
