// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Writes an H.263 picture with bounded bit output and motion state.</summary>
internal static class H263PictureWriter
{
    /// <summary>The scratch size used when emitting a series of macroblocks.</summary>
    internal const int ChunkBytes = 8_192;

    /// <summary>Space for one maximum-length macroblock and the slice header that can precede it.</summary>
    private const int MaximumMacroblockBytes = 1_600;

    /// <summary>Checks the dimensions and eight-bit 4:2:0 layout of the input frame.</summary>
    /// <param name="frame">The source picture.</param>
    /// <param name="width">The sequence's luma width.</param>
    /// <param name="height">The sequence's luma height.</param>
    /// <param name="parameterName">The caller's frame or sequence parameter.</param>
    internal static void ValidateFrame(VideoFrame frame, int width, int height, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Width, width, parameterName);
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Height, height, parameterName);
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.BitsPerSample, VideoFrame.ByteSampleBits, parameterName);
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.HorizontalChromaShift, 1, parameterName);
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.VerticalChromaShift, 1, parameterName);
    }

    /// <summary>Checks the baseline quantizer field.</summary>
    /// <param name="quantizer">The picture quantizer.</param>
    internal static void ValidateQuantizer(int quantizer)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantizer);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantizer, H263GroupHeader.MaximumQuantizer);
    }

    /// <summary>Writes and optionally reconstructs a picture.</summary>
    /// <param name="picture">The planes, format, quantizer and clock for the picture.</param>
    /// <param name="destination">Receives the picture bytes in bounded chunks.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Write(in H263PictureToEncode picture, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Write(picture, default, destination, cancellationToken);

    /// <summary>Writes a reconstructed picture with optional macroblock quantizer changes.</summary>
    /// <param name="picture">The fixed picture parameters.</param>
    /// <param name="macroblockQuantizers">The luma quantizers in raster order, or empty for the picture quantizer.</param>
    /// <param name="destination">Receives the picture data.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    [SkipLocalsInit]
    internal static void Write(
        in H263PictureToEncode picture,
        scoped ReadOnlySpan<byte> macroblockQuantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var format = picture.Format.Geometry;
        var predictive = picture.Reference is not null;
        Span<float> factors = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        factors.Fill(1F);
        if (!predictive && picture.IntraHistory is null)
        {
            factors[0] = 1F / JpegDiscreteCosineTransformOrder.Side;
        }

        // The writer exposes only written bytes. The first row predicts from its left neighbour, not the uninitialized row above.
        Span<byte> scratch = stackalloc byte[ChunkBytes];
        Span<H263MotionVector> above = stackalloc H263MotionVector[H263Format.MaximumColumns];
        var deblocks = picture.Coding.Motion.UsesDeblockingFilter;
        Span<byte> filterQuantizers = deblocks ? stackalloc byte[H263Format.MaximumMacroblocks] : [];
        var map = new H263DeblockingMap(filterQuantizers[..(deblocks ? format.Columns * format.Rows : 0)], format.Columns);
        var quantizers = new H263WriteQuantizers(macroblockQuantizers, map);
        var writer = new MostSignificantBitWriter(scratch);
        H263PictureHeader.WriteWithCoding(ref writer, picture.Format, picture.Time, picture.Quantizer, predictive, picture.Coding);
        if (predictive && picture.Coding.Motion.AllowsFourVectors)
        {
            H263AdvancedPictureWriter.Write(ref writer, picture, factors, quantizers, destination, cancellationToken);
        }
        else if (picture.Coding.SliceMode == H263SliceMode.None)
        {
            WriteMacroblocks(ref writer, picture, above[..format.Columns], factors, quantizers, destination, cancellationToken);
        }
        else
        {
            H263SliceWriter.Write(ref writer, picture, above[..format.Columns], factors, quantizers, destination, cancellationToken);
        }

        if (deblocks)
        {
            H263DeblockingFilter.Apply(picture.RequiredReconstruction, map, picture.Coding.UsesModifiedQuantization, cancellationToken);
        }

        _ = writer.Complete();
        destination.Write(writer.WrittenSpan);
    }

    /// <summary>Writes a picture identical to its reference as one run of skipped macroblocks.</summary>
    /// <param name="format">The signalled source format.</param>
    /// <param name="time">The clock and its counter for this picture.</param>
    /// <param name="quantizer">The picture quantizer field.</param>
    /// <param name="coding">The motion, resampling and quantization flags.</param>
    /// <param name="destination">Receives the complete picture in one reservation.</param>
    /// <param name="cancellationToken">Cancels before the picture bytes are written.</param>
    internal static void WriteSkipped(
        in H263SourceFormat format,
        H263EncodeTime time,
        int quantizer,
        in H263PictureCoding coding,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        const int ByteBits = 8;
        cancellationToken.ThrowIfCancellationRequested();
        if (coding.SliceMode != H263SliceMode.None)
        {
            H263SliceWriter.WriteSkipped(format, time, quantizer, coding, destination, cancellationToken);
            return;
        }

        var remaining = format.Geometry.Rows * format.Geometry.Columns;
        var headerBytes = coding.Motion.UsesExtendedHeader ? H263ExtendedHeader.HeaderBytes : H263PictureHeader.FixedHeaderBytes;
        if (coding.Warp.IsExplicit)
        {
            headerBytes = H263ExtendedHeader.MaximumHeaderBytes;
        }

        var capacity = headerBytes + ((remaining + ByteBits - 1) / ByteBits);
        var writer = new MostSignificantBitWriter(destination.GetSpan(capacity));
        H263PictureHeader.WriteWithCoding(ref writer, format, time, quantizer, predictive: true, coding);
        WriteSkipFlags(ref writer, remaining);
        destination.Advance(writer.Complete());
    }

    /// <summary>Writes a run of one-bit skip flags without reconstructing any macroblocks.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="remaining">The number of skipped macroblocks.</param>
    internal static void WriteSkipFlags(scoped ref MostSignificantBitWriter writer, int remaining)
    {
        const int WordBits = sizeof(uint) * 8;
        while (remaining >= WordBits)
        {
            writer.Write(uint.MaxValue, WordBits);
            remaining -= WordBits;
        }

        writer.Write((1U << remaining) - 1, remaining);
    }

    /// <summary>Writes an intra or predicted macroblock and returns its reconstructed vector.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="picture">The source, reference and coding options.</param>
    /// <param name="position">The encoder's current macroblock position.</param>
    /// <param name="predictor">The motion vector predictor for an inter macroblock.</param>
    /// <param name="quantization">The component quantizers and update.</param>
    /// <param name="factors">The forward transform weights.</param>
    /// <param name="isCoded">Whether the emitted macroblock is coded rather than skipped.</param>
    /// <returns>The coded motion vector, or zero for an intra macroblock.</returns>
    internal static H263MotionVector WriteMacroblock(
        scoped ref MostSignificantBitWriter writer,
        in H263PictureToEncode picture,
        H263MacroblockPosition position,
        H263MotionVector predictor,
        H263MacroblockQuantization quantization,
        scoped ReadOnlySpan<float> factors,
        out bool isCoded)
    {
        if (picture.Reference is not null)
        {
            return WritePredictedMacroblock(ref writer, picture, position, predictor, quantization, factors, out isCoded);
        }

        if (picture.IntraHistory is { } intraHistory)
        {
            H263AdvancedIntraBlocks.Write(ref writer, picture, position, quantization, factors, intraHistory);
        }
        else
        {
            H263IntraMacroblock.Write(ref writer, picture.Source, picture.Reconstruction, position, quantization, factors);
        }

        isCoded = true;
        return default;
    }

    /// <summary>Drains written bytes when more room is needed and preserves pending partial bytes.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="destination">The caller's picture output buffer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void FlushChunk(scoped ref MostSignificantBitWriter writer, IBufferWriter<byte> destination)
    {
        if (writer.WrittenCount < ChunkBytes - MaximumMacroblockBytes)
        {
            return;
        }

        destination.Write(writer.WrittenSpan);
        writer.ResetOutput();
    }

    /// <summary>Writes macroblocks in raster order, tracking the quantizer and previous motion vectors.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="picture">The picture being encoded.</param>
    /// <param name="above">The preceding row's vectors, overwritten from left to right.</param>
    /// <param name="factors">The forward transform weights.</param>
    /// <param name="quantizers">The requested luma quantizers and optional deblocking map.</param>
    /// <param name="destination">Receives completed bytes as the bit writer fills.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    private static void WriteMacroblocks(
        scoped ref MostSignificantBitWriter writer,
        in H263PictureToEncode picture,
        scoped Span<H263MotionVector> above,
        scoped ReadOnlySpan<float> factors,
        scoped H263WriteQuantizers quantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var runningQuantizer = picture.Quantizer;
        var macroblockIndex = 0;
        var intraHistory = picture.IntraHistory;
        intraHistory?.StartPicture(above.Length);
        for (var row = 0; row < picture.Format.Geometry.Rows; row++)
        {
            H263MotionVector left = default;
            intraHistory?.StartRow();
            for (var column = 0; column < above.Length; column++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var position = new H263MacroblockPosition(column, row);
                var quantizer = quantizers.At(macroblockIndex, runningQuantizer);
                var quantization = new H263MacroblockQuantization(runningQuantizer, quantizer, picture.Coding.UsesModifiedQuantization);
                runningQuantizer = quantizer;
                macroblockIndex++;
                var predictor = picture.Reference is null ? default : H263Motion.MedianPredictor(above, left, resetAbove: row == 0, column);
                left = WriteMacroblock(ref writer, picture, position, predictor, quantization, factors, out var isCoded);
                quantizers.Deblocking.Set(position, quantizer, isCoded);
                above[column] = left;
                FlushChunk(ref writer, destination);
            }
        }
    }

    /// <summary>Finds an inter prediction and encodes the residual against it.</summary>
    /// <param name="writer">The picture writer.</param>
    /// <param name="picture">The input picture and its fixed coding parameters.</param>
    /// <param name="position">The position of this macroblock.</param>
    /// <param name="predictor">The motion vector predicted from adjacent blocks.</param>
    /// <param name="quantization">The component quantizers and optional update.</param>
    /// <param name="factors">The forward transform weights.</param>
    /// <param name="isCoded">Whether the emitted macroblock is coded rather than skipped.</param>
    /// <returns>The motion vector used by this macroblock.</returns>
    private static H263MotionVector WritePredictedMacroblock(
        scoped ref MostSignificantBitWriter writer,
        in H263PictureToEncode picture,
        H263MacroblockPosition position,
        H263MotionVector predictor,
        H263MacroblockQuantization quantization,
        scoped ReadOnlySpan<float> factors,
        out bool isCoded)
    {
        var motion = picture.Coding.Motion;
        var reference = picture.RequiredReference;
        var reconstruction = picture.RequiredReconstruction;
        var vector = H263MotionSearch.Find(picture.Source, reference, position, predictor, motion);
        H263Motion.Predict(reference, reconstruction, position, vector, motion);
        var prediction = new H263MacroblockPrediction(picture.Source, reconstruction, position, vector, predictor, quantization, motion.UsesExtendedVectors)
        {
            UsesAlternativeInterCodes = picture.Coding.UsesAlternativeInterCodes,
        };
        isCoded = H263InterMacroblock.Write(ref writer, prediction, factors);
        return vector;
    }
}
