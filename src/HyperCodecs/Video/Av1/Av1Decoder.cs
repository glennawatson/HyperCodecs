// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Video.Av1;

/// <summary>Decodes single-block eight-bit monochrome AV1 video with skipped residuals.</summary>
[System.Diagnostics.DebuggerDisplay("Av1Decoder: {Width}x{Height}")]
public sealed class Av1Decoder : VideoDecoder
{
    /// <summary>The separate frame-header OBU type.</summary>
    private const int FrameHeader = 3;

    /// <summary>The tile-group OBU type.</summary>
    private const int TileGroup = 4;

    /// <summary>The redundant frame header OBU type.</summary>
    private const int RedundantFrameHeader = 7;

    /// <summary>The large-scale tile list OBU type.</summary>
    private const int TileList = 8;

    /// <summary>The chroma sample for neutral colour in an eight-bit plane.</summary>
    private const byte NeutralChroma = 0x80;

    /// <summary>The track's fixed destination geometry.</summary>
    private readonly ImageSize _size;

    /// <summary>The coded and visible dimensions of the packed luma raster.</summary>
    private readonly Av1RasterTarget _target;

    /// <summary>The reference slots and their storage.</summary>
    private readonly Av1ReferenceState _references;

    /// <summary>The sequence from the immutable configuration record, if any.</summary>
    private readonly Av1VideoSequence? _initialSequence;

    /// <summary>The current sequence in decode order.</summary>
    private Av1VideoSequence? _sequence;

    /// <summary>Whether the decoder has released its reference storage.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="Av1Decoder"/> class.</summary>
    /// <param name="width">The width in samples.</param>
    /// <param name="height">The height in samples.</param>
    /// <param name="sequence">The optional out-of-band sequence.</param>
    private Av1Decoder(int width, int height, Av1VideoSequence? sequence)
        : base(width, height)
    {
        _size = new(width, height);
        _target = new(_size, _size, width);
        _references = new(width * height);
        _initialSequence = sequence;
        _sequence = sequence;
    }

    /// <summary>Creates a decoder for a supported AV1 track.</summary>
    /// <param name="track">The track, with an optional AV1 codec configuration record.</param>
    /// <returns>The decoder, or null for an unsupported configuration.</returns>
    /// <exception cref="InvalidDataException">The codec configuration is malformed.</exception>
    public static Av1Decoder? Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return Av1VideoConfiguration.TryRead(track, out var sequence) ? new(track.Width, track.Height, sequence) : null;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <summary>Decodes a packet in coded order and appends the pictures it displays.</summary>
    /// <param name="packet">One container packet in the AV1 low-overhead OBU format.</param>
    /// <param name="output">Receives pictures in display order.</param>
    /// <param name="cancellationToken">Cancels between OBUs and reconstruction rows.</param>
    /// <exception cref="InvalidDataException">The packet is malformed or a reference picture is unavailable.</exception>
    /// <exception cref="NotSupportedException">The packet enables a decoding tool outside the supported subset.</exception>
    public void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        ReadTemporalUnit(packet.Data, packet.Time, output, cancellationToken);
    }

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Reset()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _references.Reset();
        _sequence = _initialSequence;
    }

    /// <summary>Gets the output reorder depth for an available managed AV1 track.</summary>
    /// <param name="track">The track and its codec configuration.</param>
    /// <returns>Zero for a supported track, or negative one when it cannot be opened.</returns>
    internal static int ReorderDepth(MediaTrack track)
    {
        try
        {
            return Av1VideoConfiguration.TryRead(track, out _) ? 0 : -1;
        }
        catch (InvalidDataException)
        {
            return -1;
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _references.Release();
        _disposed = true;
    }

    /// <summary>Rejects a separate picture header that was not followed by its tile.</summary>
    /// <param name="pending">Whether a separate frame header remains open.</param>
    /// <exception cref="InvalidDataException">A frame is missing its tile group.</exception>
    private static void CheckComplete(bool pending)
    {
        if (pending)
        {
            throw new InvalidDataException("An AV1 frame is missing its tile group.");
        }
    }

    /// <summary>Populates neutral chroma and appends a completely decoded frame.</summary>
    /// <param name="frame">The frame with its native luma plane.</param>
    /// <param name="output">Receives the frame.</param>
    private static void Append(VideoFrame frame, List<VideoFrame> output)
    {
        frame.U.AsSpan().Fill(NeutralChroma);
        frame.V.AsSpan().Fill(NeutralChroma);
        output.Add(frame);
    }

    /// <summary>Processes complete decoded or displayed pictures in a packet's OBUs.</summary>
    /// <param name="data">The bytes of the temporal unit.</param>
    /// <param name="time">The display timestamp.</param>
    /// <param name="output">Receives each completed displayed picture.</param>
    /// <param name="cancellationToken">Cancels OBU and tile processing.</param>
    /// <exception cref="InvalidDataException">A tile group has no frame header.</exception>
    private void ReadTemporalUnit(ReadOnlySpan<byte> data, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        Av1VideoFrameHeader? pending = null;
        while (!data.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var payload = Av1OpenBitstreamUnit.ReadVideo(data, out var type, out var count);
            data = data[count..];
            if (type == TileGroup)
            {
                var header = pending ?? throw new InvalidDataException("An AV1 tile group has no frame header.");
                Reconstruct(payload, header, time, output, cancellationToken);
                pending = null;
            }
            else if (type is not (Av1OpenBitstreamUnit.Metadata or Av1OpenBitstreamUnit.Padding))
            {
                CheckComplete(pending.HasValue);
                pending = ReadFrameOrControl(payload, type, time, output, cancellationToken);
            }
        }

        CheckComplete(pending.HasValue);
    }

    /// <summary>Applies a control OBU or parses a new picture header.</summary>
    /// <param name="payload">The OBU body.</param>
    /// <param name="type">The OBU type.</param>
    /// <param name="time">The display timestamp.</param>
    /// <param name="output">Receives any displayed picture.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A header waiting for a separate tile group, if any.</returns>
    /// <exception cref="InvalidDataException">A temporal delimiter has a nonempty body.</exception>
    /// <exception cref="NotSupportedException">The OBU uses large-scale tiles or redundant headers.</exception>
    private Av1VideoFrameHeader? ReadFrameOrControl(ReadOnlySpan<byte> payload, int type, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        switch (type)
        {
            case Av1OpenBitstreamUnit.SequenceHeader:
            {
                ReadSequence(payload, cancellationToken);
                break;
            }

            case Av1OpenBitstreamUnit.Frame or FrameHeader:
            {
                return ReadFrame(payload, type == Av1OpenBitstreamUnit.Frame, time, output, cancellationToken);
            }

            case Av1OpenBitstreamUnit.TemporalDelimiter when !payload.IsEmpty:
            {
                throw new InvalidDataException("An AV1 temporal delimiter has a payload.");
            }

            case TileList or RedundantFrameHeader:
            {
                throw new NotSupportedException("Large-scale tiles and redundant headers are not supported by managed AV1 video.");
            }
        }

        return null;
    }

    /// <summary>Replaces the sequence and clears references if its decoding fields changed.</summary>
    /// <param name="payload">The sequence header payload.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    private void ReadSequence(ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        var sequence = Av1SequenceHeader.Read(payload, cancellationToken);
        Av1VideoConfiguration.CheckSequence(sequence, _size);
        if (sequence == _sequence)
        {
            return;
        }

        _references.Reset();
        _sequence = sequence;
    }

    /// <summary>Parses a frame header and executes it if its data is already available.</summary>
    /// <param name="payload">The OBU body.</param>
    /// <param name="combined">Whether the OBU carries the tile after its header.</param>
    /// <param name="time">The display timestamp.</param>
    /// <param name="output">Receives a displayed picture.</param>
    /// <param name="cancellationToken">Cancels picture processing.</param>
    /// <returns>A new picture header when the tile group must follow separately.</returns>
    /// <exception cref="InvalidDataException">The required sequence is missing.</exception>
    private Av1VideoFrameHeader? ReadFrame(ReadOnlySpan<byte> payload, bool combined, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        var sequence = _sequence ?? throw new InvalidDataException("An AV1 frame has no sequence header.");
        var header = Av1UncompressedHeader.Read(payload, sequence, _size, _references.Slots, combined, cancellationToken);
        if (header.Existing >= 0)
        {
            ShowExisting(header.Existing, time, output);
        }
        else if (combined)
        {
            Reconstruct(payload[header.Tile.TileOffset..], header, time, output, cancellationToken);
        }
        else
        {
            return header;
        }

        return null;
    }

    /// <summary>Decodes a tile and publishes the result after it succeeds.</summary>
    /// <param name="tile">The complete tile-group bytes for one tile.</param>
    /// <param name="header">The frame header.</param>
    /// <param name="time">The display timestamp.</param>
    /// <param name="output">Receives a displayed picture.</param>
    /// <param name="cancellationToken">Cancels tile reconstruction.</param>
    private void Reconstruct(ReadOnlySpan<byte> tile, in Av1VideoFrameHeader header, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        if (header.Refresh == 0 && header.Picture.Show)
        {
            ShowNew(tile, header, time, output, cancellationToken);
            _references.Refresh(header.Invalidate, default);
            return;
        }

        var buffer = _references.FindSpare();
        var luma = _references.Rent(buffer);
        DecodeTile(tile, header, luma, cancellationToken);
        if (header.Picture.Show)
        {
            ShowStored(luma, time, output);
        }

        _references.Refresh(header.Invalidate, default);
        _references.Refresh(header.Refresh, new(buffer, header.Picture.Kind, header.OrderHint, header.Picture.Showable, header.DefaultCumulativeDistributionFunction));
    }

    /// <summary>Reconstructs a new display-only picture directly into its rented luma plane.</summary>
    /// <param name="tile">The arithmetic-coded tile.</param>
    /// <param name="header">The picture header.</param>
    /// <param name="time">The display timestamp.</param>
    /// <param name="output">Receives the output frame.</param>
    /// <param name="cancellationToken">Cancels tile reconstruction.</param>
    private void ShowNew(ReadOnlySpan<byte> tile, in Av1VideoFrameHeader header, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        var frame = RentFrame(Width, Height, time);
        try
        {
            DecodeTile(tile, header, frame.Y, cancellationToken);
            Append(frame, output);
        }
        catch
        {
            Recycle(frame);
            throw;
        }
    }

    /// <summary>Reconstructs an intra or predicted block into native luma samples.</summary>
    /// <param name="tile">The arithmetic-coded tile.</param>
    /// <param name="header">The picture header.</param>
    /// <param name="luma">The packed output luma plane.</param>
    /// <param name="cancellationToken">Cancels tile reconstruction.</param>
    private void DecodeTile(ReadOnlySpan<byte> tile, in Av1VideoFrameHeader header, Span<byte> luma, CancellationToken cancellationToken)
    {
        var sequence = _sequence.GetValueOrDefault();
        if (!header.Picture.Intra)
        {
            Av1InterTile.Decode(tile, sequence, header, _size, _references, luma, cancellationToken);
            return;
        }

        var filterIntra = (sequence.Tools & Av1VideoTools.FilterIntra) != 0;
        var layout = new Av1TileDecode(Av1StillBlock.Pad(_size), _target, header.Tile, sequence.FullRange) { NativeLuma = true, FilterIntra = filterIntra };
        Av1StillBlock.Decode(tile, layout, luma, cancellationToken);
    }

    /// <summary>Displays a showable picture by its saved reference slot.</summary>
    /// <param name="slot">The named reference slot.</param>
    /// <param name="time">The current display timestamp.</param>
    /// <param name="output">Receives the output frame.</param>
    /// <exception cref="InvalidDataException">The named reference cannot be displayed.</exception>
    private void ShowExisting(int slot, double time, List<VideoFrame> output)
    {
        var reference = _references.Slots[slot];
        if (!reference.Showable)
        {
            throw new InvalidDataException("An AV1 show-existing header names a picture that cannot be displayed.");
        }

        ShowStored(_references.Read(slot), time, output);
        if (reference.Kind == Av1FrameKind.Key)
        {
            _references.Refresh(Av1ReferenceState.RefreshAll, reference with { Showable = false });
        }
    }

    /// <summary>Copies a stored luma plane to output without exposing live reference storage.</summary>
    /// <param name="luma">The internal reference samples.</param>
    /// <param name="time">The display timestamp.</param>
    /// <param name="output">Receives the output frame.</param>
    private void ShowStored(ReadOnlySpan<byte> luma, double time, List<VideoFrame> output)
    {
        var frame = RentFrame(Width, Height, time);
        luma.CopyTo(frame.Y);
        Append(frame, output);
    }
}
