// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Encodes progressive MPEG-1 or MPEG-2 elementary video with independent intra pictures.</summary>
public static class MpegVideoIntraEncoder
{
    /// <summary>Appends a complete elementary video sequence in presentation order.</summary>
    /// <param name="frames">Packed eight-bit 4:2:0 frames, or 4:2:2 frames for MPEG-2. All must use the same dimensions and sampling.</param>
    /// <param name="options">The codec, frame rate and starting quantizer.</param>
    /// <param name="destination">Receives the sequence and picture headers, slices and sequence end marker.</param>
    /// <param name="cancellationToken">Cancels between macroblocks. The destination may already contain part of the sequence.</param>
    /// <exception cref="ArgumentNullException">The destination or a frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The input layout, frame rate or codec is unsupported.</exception>
    /// <exception cref="InvalidDataException">A picture cannot fit in the selected video buffer even with the coarsest quantizer.</exception>
    public static void Encode(ReadOnlySpan<VideoFrame> frames, MpegVideoIntraOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfLessThan(frames.Length, 1, nameof(frames));
        ArgumentNullException.ThrowIfNull(frames[0]);
        cancellationToken.ThrowIfCancellationRequested();
        var layout = MpegVideoEncodeLayout.Create(frames[0], options);
        ValidateFrames(frames, layout.Sequence, cancellationToken);
        var runCodes = ArrayPool<uint>.Shared.Rent(MpegVideoIntraCoefficients.RunCodeCount);
        try
        {
            Span<uint> luminanceDifferences = stackalloc uint[MpegVideoIntraCoefficients.DifferenceSizes];
            Span<uint> chrominanceDifferences = stackalloc uint[MpegVideoIntraCoefficients.DifferenceSizes];
            var runMap = runCodes.AsSpan(0, MpegVideoIntraCoefficients.RunCodeCount);
            MpegVideoVariableLengthCode.BuildWriteMap(luminanceDifferences, MpegVideoVariableLengthCodeTables.LuminanceDifferenceSizes);
            MpegVideoVariableLengthCode.BuildWriteMap(chrominanceDifferences, MpegVideoVariableLengthCodeTables.ChrominanceDifferenceSizes);
            MpegVideoVariableLengthCode.BuildWriteMap(runMap, MpegVideoVariableLengthCodeTables.CoefficientsZero);
            WriteSequence(frames, options.Quantizer, layout, new(luminanceDifferences, chrominanceDifferences, runMap), destination, cancellationToken);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(runCodes);
        }
    }

    /// <summary>Verifies every frame uses the first frame's packed native plane geometry.</summary>
    /// <param name="frames">The source frames.</param>
    /// <param name="sequence">The validated layout of the first frame.</param>
    /// <param name="cancellationToken">Cancels input validation.</param>
    /// <exception cref="ArgumentOutOfRangeException">A frame does not have the declared layout or sample precision.</exception>
    private static void ValidateFrames(ReadOnlySpan<VideoFrame> frames, MpegVideoSequence sequence, CancellationToken cancellationToken)
    {
        foreach (var frame in frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(frame);
            ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Width, sequence.Width, nameof(frames));
            ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Height, sequence.Height, nameof(frames));
            ArgumentOutOfRangeException.ThrowIfNotEqual(frame.HorizontalChromaShift, sequence.HorizontalShift, nameof(frames));
            ArgumentOutOfRangeException.ThrowIfNotEqual(frame.VerticalChromaShift, sequence.VerticalShift, nameof(frames));
            ArgumentOutOfRangeException.ThrowIfNotEqual(frame.BitsPerSample, VideoFrame.ByteSampleBits, nameof(frames));
        }
    }

    /// <summary>Writes the headers and encodes each validated frame with a reusable picture buffer.</summary>
    /// <param name="frames">The validated source frames in presentation order.</param>
    /// <param name="quantizer">The starting quantizer code for each frame.</param>
    /// <param name="layout">The coded sequence and rate limits.</param>
    /// <param name="maps">The coefficient codebooks.</param>
    /// <param name="destination">Receives complete headers and frames.</param>
    /// <param name="cancellationToken">Cancels picture encoding.</param>
    private static void WriteSequence(
        ReadOnlySpan<VideoFrame> frames,
        int quantizer,
        in MpegVideoEncodeLayout layout,
        scoped MpegVideoIntraWriteMaps maps,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        MpegVideoEncodeHeaders.WriteSequence(destination, layout);
        var budget = layout.FrameBudget;
        const int Reserve = MpegVideoIntraFrameWriter.OverflowReserve;
        var macroblocks = layout.Sequence.Columns * layout.Sequence.Rows;
        var capacity = Math.Min(budget + Reserve, (macroblocks + 1) * Reserve);
        var picture = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            var buffer = picture.AsSpan(0, capacity);
            for (var index = 0; index < frames.Length; index++)
            {
                var temporalReference = index & (MpegVideoEncodeHeaders.TemporalCount - 1);
                if (index != 0 && temporalReference == 0)
                {
                    MpegVideoEncodeHeaders.WriteGroup(destination, index, layout.Rate);
                }

                var length = WritePicture(frames[index], new(layout, temporalReference, quantizer), maps, buffer, budget, cancellationToken);
                destination.Write(buffer[..length]);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(picture);
        }

        MpegVideoEncodeHeaders.WriteEnd(destination);
    }

    /// <summary>Writes one picture, increasing the quantizer if its first encoding exceeds the buffer budget.</summary>
    /// <param name="frame">The source picture.</param>
    /// <param name="plan">The header fields and starting quantizer code.</param>
    /// <param name="maps">The shared run and difference codebooks.</param>
    /// <param name="picture">Receives the coded picture on success.</param>
    /// <param name="budget">The maximum permitted picture size.</param>
    /// <param name="cancellationToken">Cancels reconstructions and retries.</param>
    /// <returns>The complete coded picture size.</returns>
    /// <exception cref="InvalidDataException">No legal quantizer code produces a picture within the buffer limit.</exception>
    private static int WritePicture(
        VideoFrame frame,
        MpegVideoIntraFramePlan plan,
        scoped MpegVideoIntraWriteMaps maps,
        scoped Span<byte> picture,
        int budget,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = MpegVideoIntraFrameWriter.Write(frame, plan, maps, picture, budget, cancellationToken);
            if (length > 0)
            {
                return length;
            }

            if (plan.Quantizer == MpegVideoEncodeLayout.MaximumQuantizer)
            {
                throw new InvalidDataException("The encoded MPEG intra picture exceeds the available video buffer.");
            }

            plan = plan with { Quantizer = plan.Quantizer + 1 };
        }
    }
}
