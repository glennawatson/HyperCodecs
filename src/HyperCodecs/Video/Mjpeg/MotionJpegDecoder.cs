// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Mjpeg;

/// <summary>Decodes Motion JPEG frames and QuickTime Motion JPEG A and B fields to full-range YCbCr.</summary>
internal sealed class MotionJpegDecoder : VideoDecoder
{
    /// <summary>The number of supported subsampling shifts on either axis.</summary>
    private const int ShiftCount = 3;

    /// <summary>The number of components in a YCbCr image.</summary>
    private const int ColorComponents = 3;

    /// <summary>The neutral value for both chroma samples in grayscale video.</summary>
    private const byte NeutralChroma = 0x80;

    /// <summary>Recycled pictures, with a distinct slot for each subsampling layout.</summary>
    private readonly VideoFrame?[] _spares = new VideoFrame[ShiftCount * ShiftCount];

    /// <summary>The container's field packet and storage order information.</summary>
    private readonly MotionJpegFieldCoding _fields;

    /// <summary>The track's optional default quantisation and Huffman tables.</summary>
    private readonly ReadOnlyMemory<byte> _initialTables;

    /// <summary>Whether this decoder has released its output buffers.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="MotionJpegDecoder"/> class.</summary>
    /// <param name="width">The track's coded width.</param>
    /// <param name="height">The track's coded height.</param>
    /// <param name="fields">The field packet layout, when specified by the container.</param>
    /// <param name="initialTables">The track's default JPEG table definitions.</param>
    private MotionJpegDecoder(int width, int height, MotionJpegFieldCoding fields, ReadOnlyMemory<byte> initialTables)
        : base(width, height)
    {
        _fields = fields;
        _initialTables = initialTables;
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Reset()
    {
        // Frames are independent and no state has to be carried over after a seek.
    }

    /// <inheritdoc/>
    public override void Recycle(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_disposed || frame.Width != Width || frame.Height != Height || frame.BitsPerSample != VideoFrame.ByteSampleBits
            || (uint)frame.HorizontalChromaShift >= ShiftCount || (uint)frame.VerticalChromaShift >= ShiftCount)
        {
            return;
        }

        _spares[SpareIndex(frame.HorizontalChromaShift, frame.VerticalChromaShift)] = frame;
    }

    /// <summary>Creates the decoder for a supported JPEG picture or field track.</summary>
    /// <param name="track">The container's picture track.</param>
    /// <returns>The decoder, or null for an incompatible track.</returns>
    internal static MotionJpegDecoder? Create(MediaTrack track) =>
        Supports(track) && MotionJpegFieldCoding.TryRead(track.Configuration.Span, out var fields)
            ? new(track.Width, track.Height, fields, track.Configuration.IsEmpty ? default : track.Configuration[MotionJpegFieldCoding.FixedBytes..])
            : null;

    /// <summary>Reports the number of pictures this decoder holds back in display order.</summary>
    /// <param name="track">The container's picture track.</param>
    /// <returns>Zero for an independent JPEG track, or -1 if the track is unsupported.</returns>
    internal static int ReorderDepth(MediaTrack track) => Supports(track) && MotionJpegFieldCoding.TryRead(track.Configuration.Span, out _) ? 0 : -1;

    /// <summary>Decodes a complete JPEG picture or a QuickTime field packet.</summary>
    /// <param name="packet">The packet and presentation time.</param>
    /// <param name="output">Receives the picture after reconstruction.</param>
    /// <param name="token">Cancels JPEG parsing and reconstruction.</param>
    internal void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        if (_fields.UsesApplication1 || _fields.IsMarkerless)
        {
            DecodeFieldPacket(packet.Data, packet.Time, output, token);
        }
        else
        {
            DecodePicture(packet.Data, packet.Time, output, token);
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // Only Dispose() calls this, and no finalizer does, so the managed state is always released here.
        _disposed = true;
        Array.Clear(_spares);
    }

    /// <summary>Writes one field into alternate rows, adding neutral chroma for a grayscale field.</summary>
    /// <param name="input">The encoded field and any container-specific tables or scan.</param>
    /// <param name="frame">The output frame.</param>
    /// <param name="header">The validated JPEG field header.</param>
    /// <param name="firstRow">The first output row, zero or one.</param>
    /// <param name="token">Cancels reconstruction.</param>
    private static void WriteField(in JpegDiscreteCosineTransformInput input, VideoFrame frame, in JpegHeader header, int firstRow, CancellationToken token)
    {
        const int RowStep = MotionJpegFieldCoding.MaximumFields;
        JpegDiscreteCosineTransform.DecodeVideo(input, new(frame, firstRow, RowStep), header, token);
        if (header.Components != 1)
        {
            return;
        }

        for (var row = firstRow; row < frame.Height; row += RowStep)
        {
            token.ThrowIfCancellationRequested();
            frame.U.AsSpan(row * frame.ChromaWidth, frame.ChromaWidth).Fill(NeutralChroma);
            frame.V.AsSpan(row * frame.ChromaWidth, frame.ChromaWidth).Fill(NeutralChroma);
        }
    }

    /// <summary>Checks that the track dimensions are valid for JPEG video.</summary>
    /// <param name="track">The video track to check.</param>
    /// <returns>Whether the decoder can be created for its metadata.</returns>
    private static bool Supports(MediaTrack track) => track is
        { Kind: MediaTrackKind.Video, Codec: MediaCodec.MotionJpeg, Width: > 0 and <= ushort.MaxValue, Height: > 0 and <= ushort.MaxValue }
        && (long)track.Width * track.Height <= Array.MaxLength;

    /// <summary>Checks the JPEG process and colour interpretation before renting a picture.</summary>
    /// <param name="header">The parsed JPEG header.</param>
    /// <exception cref="NotSupportedException">The stream is not eight-bit grayscale or YCbCr DCT JPEG.</exception>
    private static void ValidateFormat(in JpegHeader header)
    {
        var color = header.AdobeTransform < 0 && header.HasJfif && header.Components == ColorComponents ? JpegColor.LumaChroma : header.Color;
        if (header.Precision != VideoFrame.ByteSampleBits || header.Process == JpegMarker.StartOfFrame3 || color is not (JpegColor.Gray or JpegColor.LumaChroma))
        {
            throw new NotSupportedException("Motion JPEG requires eight-bit grayscale or YCbCr DCT samples.");
        }
    }

    /// <summary>Preserves equal power-of-two sampled chroma planes and otherwise expands to 4:4:4.</summary>
    /// <param name="source">The encoded frame.</param>
    /// <param name="header">The validated frame header.</param>
    /// <returns>The horizontal and vertical chroma shifts.</returns>
    private static ChromaShifts GetShifts(ReadOnlySpan<byte> source, in JpegHeader header)
    {
        if (header.Components == 1)
        {
            return new(1, 1);
        }

        var factors = source[(header.ComponentsOffset + 1)..];
        var luma = JpegComponent.ReadSampling(factors[0]);
        var blue = JpegComponent.ReadSampling(factors[JpegHeader.ComponentBytes]);
        var red = JpegComponent.ReadSampling(factors[JpegHeader.ComponentBytes + JpegHeader.ComponentBytes]);
        var horizontal = Shift(luma.Width, blue.Width);
        var vertical = Shift(luma.Height, blue.Height);
        return blue == red && horizontal >= 0 && vertical >= 0 ? new(horizontal, vertical) : default;
    }

    /// <summary>Computes an exact power-of-two subsampling shift.</summary>
    /// <param name="luma">The sampling factor for luma.</param>
    /// <param name="chroma">The sampling factor for chroma.</param>
    /// <returns>The subsampling shift, or -1 for an irregular ratio.</returns>
    private static int Shift(int luma, int chroma) => luma switch
    {
        _ when luma == chroma => 0,
        _ when luma == chroma << 1 => 1,
        _ when luma == chroma << (ShiftCount - 1) => ShiftCount - 1,
        _ => -1,
    };

    /// <summary>Gets the recycling slot for a pair of chroma shifts.</summary>
    /// <param name="horizontal">The horizontal shift.</param>
    /// <param name="vertical">The vertical shift.</param>
    /// <returns>The slot index.</returns>
    private static int SpareIndex(int horizontal, int vertical) => (vertical * ShiftCount) + horizontal;

    /// <summary>Decodes one independent JPEG picture and publishes it only after reconstruction.</summary>
    /// <param name="source">The complete JPEG picture.</param>
    /// <param name="time">Its presentation time in seconds.</param>
    /// <param name="output">Receives the completed picture.</param>
    /// <param name="token">Cancels reconstruction.</param>
    /// <exception cref="InvalidDataException">The JPEG dimensions differ from the track.</exception>
    private void DecodePicture(ReadOnlySpan<byte> source, double time, List<VideoFrame> output, CancellationToken token)
    {
        var input = ReadInput(source, out var header, token);
        if (header.Size.Width != Width || header.Size.Height != Height)
        {
            throw new InvalidDataException("Motion JPEG frame dimensions differ from its track.");
        }

        ValidateFormat(header);
        var shifts = GetShifts(source, header);
        var frame = Rent(time, shifts);
        try
        {
            JpegDiscreteCosineTransform.DecodeVideo(input, new(frame, 0, 1), header, token);
            if (header.Components == 1)
            {
                frame.U.AsSpan().Fill(NeutralChroma);
                frame.V.AsSpan().Fill(NeutralChroma);
            }

            output.Add(frame);
        }
        catch
        {
            Recycle(frame);
            throw;
        }
    }

    /// <summary>Splits a QuickTime sample into one or two independently bounded JPEG fields.</summary>
    /// <param name="source">The complete QuickTime sample.</param>
    /// <param name="time">Its presentation time in seconds.</param>
    /// <param name="output">Receives the completed picture.</param>
    /// <param name="token">Cancels parsing and reconstruction.</param>
    /// <exception cref="InvalidDataException">The packet does not match the declared number of fields.</exception>
    private void DecodeFieldPacket(ReadOnlySpan<byte> source, double time, List<VideoFrame> output, CancellationToken token)
    {
        var first = ReadBounds(source, token);
        if (first.Next == 0)
        {
            if (_fields.FieldCount == MotionJpegFieldCoding.MaximumFields || first.PaddedLength != source.Length)
            {
                throw new InvalidDataException("The QuickTime Motion JPEG sample is missing its second field.");
            }

            DecodePicture(source[..first.Length], time, output, token);
            return;
        }

        var remainder = source[first.Next..];
        var second = ReadBounds(remainder, token);
        if (_fields.FieldCount == 1 || second.Next != 0 || second.PaddedLength != remainder.Length)
        {
            throw new InvalidDataException("The QuickTime Motion JPEG sample has extra field data.");
        }

        var head = source[..first.Length];
        var tail = remainder[..second.Length];
        if (_fields.BottomFirst)
        {
            DecodeFields(tail, head, time, output, token);
        }
        else
        {
            DecodeFields(head, tail, time, output, token);
        }
    }

    /// <summary>Weaves the two fields directly into the recycled destination planes.</summary>
    /// <param name="top">The field containing the first output row.</param>
    /// <param name="bottom">The field containing the second output row.</param>
    /// <param name="time">The frame presentation time.</param>
    /// <param name="output">Receives the completed picture.</param>
    /// <param name="token">Cancels field reconstruction.</param>
    /// <exception cref="InvalidDataException">A field's width or height does not fit the track.</exception>
    private void DecodeFields(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, double time, List<VideoFrame> output, CancellationToken token)
    {
        var topInput = ReadInput(top, out var topHeader, token);
        var bottomInput = ReadInput(bottom, out var bottomHeader, token);
        if (topHeader.Size.Width != Width || bottomHeader.Size.Width != Width
            || topHeader.Size.Height != ((Height + 1) >> 1) || bottomHeader.Size.Height != (Height >> 1))
        {
            throw new InvalidDataException("QuickTime Motion JPEG field dimensions differ from the track.");
        }

        ValidateFormat(topHeader);
        ValidateFormat(bottomHeader);
        var topShift = GetShifts(top, topHeader).Horizontal;
        var bottomShift = GetShifts(bottom, bottomHeader).Horizontal;

        // Vertical subsampling belongs to each field, so reconstruct it before weaving the two colour planes.
        var frame = Rent(time, new(topShift == bottomShift ? topShift : 0, 0));
        try
        {
            WriteField(topInput, frame, topHeader, 0, token);
            WriteField(bottomInput, frame, bottomHeader, 1, token);
            output.Add(frame);
        }
        catch
        {
            Recycle(frame);
            throw;
        }
    }

    /// <summary>Checks a field's declared extent in its QuickTime packet.</summary>
    /// <param name="source">The remaining packet bytes at the start of the field.</param>
    /// <param name="token">Cancels the field header scan.</param>
    /// <returns>The checked field bounds.</returns>
    private MotionJpegFieldBounds ReadBounds(ReadOnlySpan<byte> source, CancellationToken token) =>
        _fields.IsMarkerless ? MotionJpegMarkerless.ReadBounds(source) : MotionJpegApplication1.Read(source, token);

    /// <summary>Reads the field's geometry and prepares its JPEG input.</summary>
    /// <param name="source">The bounded field data.</param>
    /// <param name="header">Receives the validated frame geometry.</param>
    /// <param name="token">Cancels the marker or offset parse.</param>
    /// <returns>The input for the shared JPEG decoder.</returns>
    private JpegDiscreteCosineTransformInput ReadInput(ReadOnlySpan<byte> source, out JpegHeader header, CancellationToken token)
    {
        var scan = default(JpegMarkerlessScan);
        if (_fields.IsMarkerless)
        {
            scan = MotionJpegMarkerless.Read(source, out header, token);
        }
        else
        {
            header = JpegHeader.Read(source, sizeOnly: false, token);
        }

        return new(source, _initialTables.Span, true, scan);
    }

    /// <summary>Gets a reusable or newly sized output picture.</summary>
    /// <param name="time">The presentation time.</param>
    /// <param name="shifts">The picture's chroma layout.</param>
    /// <returns>The picture to fill.</returns>
    private VideoFrame Rent(double time, ChromaShifts shifts)
    {
        ref var spare = ref _spares[SpareIndex(shifts.Horizontal, shifts.Vertical)];
        var frame = spare;
        if (frame is null)
        {
            return new(Width, Height, time, shifts.Horizontal, shifts.Vertical);
        }

        spare = null;
        frame.Time = time;
        return frame;
    }

    /// <summary>Identifies the packed video chroma layout.</summary>
    /// <param name="Horizontal">The log base 2 of horizontal subsampling.</param>
    /// <param name="Vertical">The log base 2 of vertical subsampling.</param>
    private readonly record struct ChromaShifts(int Horizontal, int Vertical);
}
