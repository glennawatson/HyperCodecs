// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Mjpeg;

/// <summary>Decodes independent JPEG 2000 pictures and field pairs from MJ2 tracks.</summary>
internal sealed class MotionJpeg2000Decoder : VideoDecoder
{
    /// <summary>The picture's field layout and codestream prefix.</summary>
    private readonly MotionJpeg2000Format _format;

    /// <summary>The most recently recycled picture.</summary>
    private VideoFrame? _spare;

    /// <summary>Whether the decoder is closed.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="MotionJpeg2000Decoder"/> class.</summary>
    /// <param name="track">The validated MJ2 track geometry.</param>
    /// <param name="format">The MJ2 visual sample format.</param>
    private MotionJpeg2000Decoder(MediaTrack track, in MotionJpeg2000Format format)
        : base(track.Width, track.Height)
    {
        _format = format;
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        DecodeSample(packet.Data, packet.Time, output, CancellationToken.None);
    }

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Reset()
    {
        // Every sample has its own complete reconstruction state.
    }

    /// <inheritdoc/>
    public override void Recycle(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!_disposed && frame.Width == Width && frame.Height == Height)
        {
            _spare = frame;
        }
    }

    /// <summary>Creates a managed decoder for an MJ2 track.</summary>
    /// <param name="track">The track described by the file.</param>
    /// <returns>The decoder, or null when the track geometry or configuration is unsupported.</returns>
    internal static MotionJpeg2000Decoder? Create(MediaTrack track)
    {
        if (!Supports(track))
        {
            return null;
        }

        try
        {
            return new(track, MotionJpeg2000Format.Read(track.Configuration));
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Reports the absence of reordered pictures in a supported JPEG 2000 track.</summary>
    /// <param name="track">The described video track.</param>
    /// <returns>Zero for Motion JPEG 2000, or -1 if unsupported.</returns>
    internal static int ReorderDepth(MediaTrack track) => Supports(track) ? 0 : -1;

    /// <summary>Returns the frame or field bytes with the track's shared prefix prepended when necessary.</summary>
    /// <param name="data">The sample's codestream payload.</param>
    /// <param name="prefix">The initial codestream bytes from the track description.</param>
    /// <param name="rental">Receives the optional scratch buffer used for concatenation.</param>
    /// <returns>The contiguous frame or field codestream.</returns>
    /// <exception cref="InvalidDataException">The prefix and payload exceed the maximum span size.</exception>
    internal static ReadOnlySpan<byte> JoinPrefix(ReadOnlySpan<byte> data, ReadOnlySpan<byte> prefix, out byte[]? rental)
    {
        rental = null;
        if (prefix.IsEmpty || data.IsEmpty)
        {
            return data;
        }

        if (data.Length > Array.MaxLength - prefix.Length)
        {
            throw new InvalidDataException("The Motion JPEG 2000 prefix and field cannot fit in one codestream.");
        }

        rental = ArrayPool<byte>.Shared.Rent(prefix.Length + data.Length);
        var joined = rental.AsSpan(0, prefix.Length + data.Length);
        prefix.CopyTo(joined);
        data.CopyTo(joined[prefix.Length..]);
        return joined;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // Only Dispose() calls this, and no finalizer does, so the managed state is always released here.
        _disposed = true;
        _spare = null;
    }

    /// <summary>Checks that the track is Motion JPEG 2000 and can fit a video plane.</summary>
    /// <param name="track">The described track.</param>
    /// <returns>Whether it has supported coded dimensions.</returns>
    private static bool Supports(MediaTrack track) => track is
        { Kind: MediaTrackKind.Video, Codec: MediaCodec.MotionJpeg2000, Width: > 0 and <= ushort.MaxValue, Height: > 0 and <= ushort.MaxValue }
        && (long)track.Width * track.Height <= Array.MaxLength;

    /// <summary>Returns a temporary codestream buffer when a shared prefix required one.</summary>
    /// <param name="rental">The rented buffer or null.</param>
    private static void ReturnPrefix(byte[]? rental)
    {
        if (rental is not null)
        {
            ArrayPool<byte>.Shared.Return(rental);
        }
    }

    /// <summary>Reconstructs one progressive picture or field directly into its assigned output rows.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="planes">The validated component descriptors.</param>
    /// <param name="sampleCount">The total number of native samples.</param>
    /// <param name="output">The destination video frame and field rows.</param>
    /// <param name="redGreenBlue">Whether to convert the source from RGB.</param>
    /// <param name="token">Cancels decoding and composition.</param>
    private static void WriteField(ReadOnlySpan<byte> source, ReadOnlySpan<Jpeg2000ComponentPlane> planes, int sampleCount, in MotionJpeg2000Output output, bool redGreenBlue, CancellationToken token)
    {
        if (!redGreenBlue)
        {
            MotionJpeg2000Planes.WriteNative(source, output, planes, token);
            return;
        }

        var rental = ArrayPool<int>.Shared.Rent(sampleCount);
        try
        {
            var samples = rental.AsSpan(0, sampleCount);
            _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
            MotionJpeg2000Planes.WriteRedGreenBlue(output, planes, samples, token);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rental);
        }
    }

    /// <summary>Gets the shared layout for two fields, preserving horizontal sampling where both use it.</summary>
    /// <param name="top">The top field's native format.</param>
    /// <param name="bottom">The bottom field's native format.</param>
    /// <returns>The woven picture's format, with field-local vertical sampling expanded.</returns>
    /// <exception cref="InvalidDataException">The fields disagree on their colour interpretation.</exception>
    private static MotionJpeg2000Layout Merge(MotionJpeg2000Layout top, MotionJpeg2000Layout bottom)
    {
        if (top.RedGreenBlue != bottom.RedGreenBlue)
        {
            throw new InvalidDataException("Motion JPEG 2000 fields must use the same colour interpretation.");
        }

        return new(Math.Max(top.Precision, bottom.Precision), top.HorizontalShift == bottom.HorizontalShift ? top.HorizontalShift : 0, 0, top.RedGreenBlue);
    }

    /// <summary>Parses the field locations and prepares a complete frame for publication.</summary>
    /// <param name="payload">The complete MJ2 sample.</param>
    /// <param name="time">The presentation time.</param>
    /// <param name="output">Receives the fully decoded picture.</param>
    /// <param name="token">Cancels the operation.</param>
    private void DecodeSample(ReadOnlySpan<byte> payload, double time, List<VideoFrame> output, CancellationToken token)
    {
        var sample = MotionJpeg2000Sample.Read(payload, _format.FieldCount, token);
        var color = _format.ColorSpace == 0 ? MotionJpeg2000Format.ReadColor(sample.Header) : _format.ColorSpace;
        var top = _format.BottomFirst && !sample.Second.IsEmpty ? sample.Second : sample.First;
        var bottom = _format.BottomFirst && !sample.Second.IsEmpty ? sample.First : sample.Second;
        var first = JoinPrefix(top, _format.Prefix.Span, out var firstRental);
        byte[]? secondRental = null;
        try
        {
            var second = JoinPrefix(bottom, _format.Prefix.Span, out secondRental);
            output.Add(DecodeFields(first, second, time, color, token));
        }
        finally
        {
            ReturnPrefix(firstRental);
            ReturnPrefix(secondRental);
        }
    }

    /// <summary>Reads both field layouts before reconstructing and interleaving them.</summary>
    /// <param name="top">The complete top field or progressive codestream.</param>
    /// <param name="bottom">The complete bottom field codestream or an empty span.</param>
    /// <param name="time">The frame's presentation time.</param>
    /// <param name="color">The track or picture's JPEG 2000 colour enumeration.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The completed video frame.</returns>
    private VideoFrame DecodeFields(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, double time, uint color, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> topPlanes = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var step = bottom.IsEmpty ? 1 : MotionJpegFieldCoding.MaximumFields;
        var topInformation = ReadField(top, topPlanes, (Height + step - 1) / step, token);
        topPlanes = topPlanes[..topInformation.Components];
        var topLayout = MotionJpeg2000Planes.GetLayout(topPlanes, color);
        Span<Jpeg2000ComponentPlane> bottomPlanes = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var bottomInformation = bottom.IsEmpty ? default : ReadField(bottom, bottomPlanes, Height / step, token);
        bottomPlanes = bottomPlanes[..bottomInformation.Components];
        var layout = bottom.IsEmpty ? topLayout : Merge(topLayout, MotionJpeg2000Planes.GetLayout(bottomPlanes, color));
        var frame = Rent(time, layout);
        try
        {
            WriteField(top, topPlanes, topInformation.SampleCount, new(frame, 0, step), layout.RedGreenBlue, token);
            if (!bottom.IsEmpty)
            {
                WriteField(bottom, bottomPlanes, bottomInformation.SampleCount, new(frame, 1, step), layout.RedGreenBlue, token);
            }

            return frame;
        }
        catch
        {
            Recycle(frame);
            throw;
        }
    }

    /// <summary>Validates the field geometry against its enclosing track.</summary>
    /// <param name="source">The complete JPEG 2000 field.</param>
    /// <param name="planes">Receives component descriptors in codestream order.</param>
    /// <param name="height">The height available to this field.</param>
    /// <param name="token">Cancels codestream parsing.</param>
    /// <returns>The native source dimensions and sample count.</returns>
    /// <exception cref="InvalidDataException">The field dimensions do not match the track.</exception>
    private Jpeg2000PlanarInformation ReadField(ReadOnlySpan<byte> source, Span<Jpeg2000ComponentPlane> planes, int height, CancellationToken token)
    {
        var information = Jpeg2000Decoder.GetPlanarInformation(source, planes, token);
        if (information.Size != new ImageSize(Width, height))
        {
            throw new InvalidDataException("The JPEG 2000 field dimensions differ from its track.");
        }

        return information;
    }

    /// <summary>Returns a recycled frame when it matches the required sample layout.</summary>
    /// <param name="time">The presentation time.</param>
    /// <param name="layout">The required bit depth and sampling.</param>
    /// <returns>The picture to reconstruct.</returns>
    private VideoFrame Rent(double time, MotionJpeg2000Layout layout)
    {
        if (_spare is not { } frame || frame.BitsPerSample != layout.Precision || frame.HorizontalChromaShift != layout.HorizontalShift || frame.VerticalChromaShift != layout.VerticalShift)
        {
            return new(Width, Height, time, layout.HorizontalShift, layout.VerticalShift, layout.Precision);
        }

        _spare = null;
        frame.Time = time;
        return frame;
    }
}
