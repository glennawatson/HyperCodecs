// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Writes lossless RGBA8 animations with the frame controls defined by PNG Third Edition.</summary>
public static class PngAnimationEncoder
{
    /// <summary>Appends an APNG whose first frame also serves as the default image for still decoders.</summary>
    /// <param name="frames">One or more complete frames with exactly four bytes per canvas pixel and delays from zero to 65,535 seconds. Delays may be rounded to fit.</param>
    /// <param name="size">The shared canvas dimensions.</param>
    /// <param name="loopCount">The total number of plays, or zero to play indefinitely.</param>
    /// <param name="destination">Receives the encoded animation.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output after cancellation or a write failure.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The canvas, frame count, pixel count, delay or play count is out of range.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<ImageAnimationFrame> frames, ImageSize size, int loopCount, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(frames, size, loopCount, interlaced: false, destination, cancellationToken);

    /// <summary>Appends an APNG whose frames optionally use Adam7 interlacing.</summary>
    /// <param name="frames">One or more complete straight-alpha RGBA8 frames. Delays may be rounded to fit.</param>
    /// <param name="size">The shared canvas dimensions.</param>
    /// <param name="loopCount">The total number of plays, or zero to play indefinitely.</param>
    /// <param name="interlaced">True to use Adam7 for every frame; false to write the rows in order.</param>
    /// <param name="destination">Receives the encoded animation.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output after cancellation or a write failure.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The canvas, frame count, pixel count, delay or play count is out of range.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<ImageAnimationFrame> frames, ImageSize size, int loopCount, bool interlaced, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeCore(new(frames, [], [], false), size, loopCount, interlaced, destination, cancellationToken);

    /// <summary>Writes positioned frames using a full-canvas first frame as the still image.</summary>
    /// <param name="frames">The animation rectangles, starting with a full-canvas frame at the origin.</param>
    /// <param name="size">The canvas dimensions.</param>
    /// <param name="loopCount">The total number of plays, or zero to play indefinitely.</param>
    /// <param name="interlaced">Whether to encode each rectangle with Adam7.</param>
    /// <param name="destination">Receives the encoded animation.</param>
    /// <param name="cancellationToken">Cancels encoding; the destination may hold partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A canvas, frame, or playback value is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRectangles(
        ReadOnlySpan<PngAnimationRectangle> frames,
        ImageSize size,
        int loopCount,
        bool interlaced,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) => EncodeCore(new([], frames, [], false), size, loopCount, interlaced, destination, cancellationToken);

    /// <summary>Writes a separate still image, followed by an animation that starts with a transparent canvas.</summary>
    /// <param name="defaultImage">The still-only canvas as packed straight-alpha RGBA8.</param>
    /// <param name="frames">The animation rectangles. The first rectangle may be smaller than the canvas.</param>
    /// <param name="size">The dimensions shared by the still image and animation canvas.</param>
    /// <param name="loopCount">The total number of plays, or zero to play indefinitely.</param>
    /// <param name="interlaced">Whether to encode the still image and each rectangle with Adam7.</param>
    /// <param name="destination">Receives the encoded animation.</param>
    /// <param name="cancellationToken">Cancels encoding; the destination may hold partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A canvas, frame, or playback value is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeWithDefaultImage(
        ReadOnlySpan<byte> defaultImage,
        ReadOnlySpan<PngAnimationRectangle> frames,
        ImageSize size,
        int loopCount,
        bool interlaced,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) => EncodeCore(new([], frames, defaultImage, true), size, loopCount, interlaced, destination, cancellationToken);

    /// <summary>Writes the common header, image streams, and trailer.</summary>
    /// <param name="frames">The animated rectangles and optional still-only image.</param>
    /// <param name="size">The shared canvas dimensions.</param>
    /// <param name="loopCount">The total number of plays.</param>
    /// <param name="interlaced">Whether to encode Adam7 passes.</param>
    /// <param name="destination">Receives the complete datastream.</param>
    /// <param name="cancellationToken">Cancels validation or encoding.</param>
    private static void EncodeCore(
        scoped PngAnimationSource frames,
        ImageSize size,
        int loopCount,
        bool interlaced,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegative(loopCount);
        frames.Validate(size, cancellationToken);

        PngEncoder.WriteHeader(size, interlaced, destination, cancellationToken);
        WriteControl(frames.Count, loopCount, destination, cancellationToken);
        var length = PngEncoder.GetScratchLength(size, interlaced);
        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            WriteFrames(frames, size, interlaced, rented.AsSpan(0, length), destination, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }

        PngEncodedChunk.Write(destination, PngChunk.End, [], cancellationToken);
    }

    /// <summary>Writes the animation declaration defined by PNG Third Edition §11.3.6.1.</summary>
    /// <param name="frameCount">The number of frame controls to follow.</param>
    /// <param name="loopCount">The total plays, with zero for unbounded playback.</param>
    /// <param name="destination">The animation writer.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    private static void WriteControl(int frameCount, int loopCount, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        Span<byte> data = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteInt32BigEndian(data, frameCount);
        BinaryPrimitives.WriteInt32BigEndian(data[sizeof(uint)..], loopCount);
        PngEncodedChunk.Write(destination, PngAnimationReader.AnimationControl, data, cancellationToken);
    }

    /// <summary>Writes controls and independent zlib streams in APNG sequence order (§§4.9.2 and 11.3.6.2–3).</summary>
    /// <param name="frames">The validated frame sequence.</param>
    /// <param name="size">The common canvas dimensions.</param>
    /// <param name="interlaced">Whether the frame streams use Adam7.</param>
    /// <param name="scratch">The reused PNG filter workspace.</param>
    /// <param name="destination">The animation writer.</param>
    /// <param name="cancellationToken">Cancels encoding between frames or blocks.</param>
    private static void WriteFrames(
        scoped PngAnimationSource frames,
        ImageSize size,
        bool interlaced,
        scoped Span<byte> scratch,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        using var compression = PngDeflateSession<IBufferWriter<byte>>.Open(destination, PngEncoder.GetChunkPayloadCapacity(size), cancellationToken);
        if (frames.SeparateDefault)
        {
            _ = PngEncoder.WriteImageData(in compression, frames.DefaultImage, size, interlaced, scratch, destination, PngIdatBuffer.DefaultImage);
        }

        var sequence = 0U;
        for (var index = 0; index < frames.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var frame = frames.GetFrame(index, size);
            var (numerator, denominator) = PngFrameDelay.FromTicks(frame.Delay.Ticks);
            var disposal = index == 0 && frame.Disposal == PngFrameDisposal.Previous ? PngFrameDisposal.Background : frame.Disposal;
            var control = new PngFrameControl(frame.Size, frame.X, frame.Y, (byte)disposal, (byte)frame.Blend, numerator, denominator);
            PngFrameControl.Write(destination, in control, sequence, cancellationToken);
            sequence++;

            // IDAT has no sequence number; fdAT consumes one number per emitted chunk.
            var usesDefault = index == 0 && !frames.SeparateDefault;
            var start = usesDefault ? PngIdatBuffer.DefaultImage : sequence;
            var next = PngEncoder.WriteImageData(in compression, frame.Pixels.Span, frame.Size, interlaced, scratch, destination, start);
            sequence = usesDefault ? sequence : next;
        }
    }
}
