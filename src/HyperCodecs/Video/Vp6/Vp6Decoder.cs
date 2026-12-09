// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Decodes On2 VP6 pictures, with or without an alpha plane, in display order.</summary>
/// <remarks>
/// A Flash Video track's one configuration byte gives the columns (high four bits) and rows (low four bits) to cut from the
/// right and bottom of the coded picture. Without it, a track size that rounds up to the coded size is used as the visible size.
/// A VP6A packet starts with the 24-bit length of the colour picture; the alpha picture follows it as a second VP6 stream.
/// </remarks>
internal sealed class Vp6Decoder : VideoDecoder
{
    /// <summary>The bytes of the colour picture length in a VP6A packet.</summary>
    private const int AlphaOffsetBytes = 3;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The shift of the column cut in the configuration byte.</summary>
    private const int CropWidthShift = 4;

    /// <summary>The mask of the row cut in the configuration byte.</summary>
    private const int CropHeightMask = 0x0F;

    /// <summary>The mask that rounds a size down to whole macroblocks.</summary>
    private const int MacroblockMask = Vp6Geometry.MacroblockSize - 1;

    /// <summary>Whether coded rows run from the bottom of the picture.</summary>
    private readonly bool _isBottomUp;

    /// <summary>The configuration byte, or -1 when the track has none.</summary>
    private readonly int _crop;

    /// <summary>The colour stream.</summary>
    private readonly Vp6Stream _colour = new(false);

    /// <summary>The alpha stream, or null when packets carry no alpha picture.</summary>
    private readonly Vp6Stream? _alpha;

    /// <summary>Initializes a new instance of the <see cref="Vp6Decoder"/> class.</summary>
    /// <param name="track">The validated video track.</param>
    private Vp6Decoder(MediaTrack track)
        : base(track.Width, track.Height)
    {
        _isBottomUp = track.Codec == MediaCodec.Vp6;
        _crop = track.Configuration.IsEmpty ? -1 : track.Configuration.Span[0];
        _alpha = track.Codec == MediaCodec.Vp6Alpha ? new(true) : null;
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Recycle(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.BitsPerSample == VideoFrame.ByteSampleBits && frame.HorizontalChromaShift == 1 && frame.VerticalChromaShift == 1)
        {
            RecycleFrame(frame);
        }
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _colour.Forget();
        _alpha?.Forget();
    }

    /// <summary>Constructs the decoder for a supported track.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>The decoder, or null when the configuration is not a single crop byte or empty.</returns>
    internal static Vp6Decoder? Create(MediaTrack track) => Supports(track) ? new(track) : null;

    /// <summary>Gets the reorder delay of a VP6 track, which has none.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>Zero, or -1 for an unsupported configuration.</returns>
    internal static int ReorderDepth(MediaTrack track) => Supports(track) ? 0 : -1;

    /// <summary>Decodes one picture and appends it to the output.</summary>
    /// <param name="packet">The encoded picture.</param>
    /// <param name="output">Receives the picture.</param>
    /// <param name="cancellationToken">Stops decoding between macroblock rows.</param>
    /// <exception cref="InvalidDataException">The packet is not a valid VP6 picture for this stream.</exception>
    internal void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        var data = packet.Data;
        var colourData = data;
        if (_alpha is not null)
        {
            if (data.Length < AlphaOffsetBytes)
            {
                throw new InvalidDataException("A VP6A packet is too short for its colour picture length.");
            }

            var colourLength = (((data[0] << ByteBits) | data[1]) << ByteBits) | data[AlphaOffsetBytes - 1];
            data = data[AlphaOffsetBytes..];
            if (data.Length < colourLength)
            {
                throw new InvalidDataException("A VP6A colour picture runs past the end of its packet.");
            }

            colourData = data[..colourLength];
            data = data[colourLength..];
        }

        var colour = Vp6PictureDecoder.Decode(colourData, _colour, cancellationToken);
        if (_alpha is not null)
        {
            DecodeAlpha(data, _alpha, cancellationToken);
        }

        var frame = RentFrame(VisibleWidth(), VisibleHeight(), packet.Time);
        frame.SetAlpha(_alpha is not null);
        Vp6FrameWriter.Write(colour, _alpha?.Previous, frame, _isBottomUp);
        output.Add(frame);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing) => Reset();

    /// <summary>Checks the codec and configuration.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>Whether the track can be decoded.</returns>
    private static bool Supports(MediaTrack track) =>
        track.Codec is MediaCodec.Vp6 or MediaCodec.Vp6Flash or MediaCodec.Vp6Alpha && track.Configuration.Length <= 1;

    /// <summary>Works out one visible dimension.</summary>
    /// <param name="coded">The coded size.</param>
    /// <param name="track">The size the track declares.</param>
    /// <param name="cut">The samples the configuration cuts, from 0 to 15, or -1 without a configuration.</param>
    /// <returns>The visible size.</returns>
    private static int Visible(int coded, int track, int cut)
    {
        if (cut < 0)
        {
            return track > 0 && ((track + MacroblockMask) & ~MacroblockMask) == coded ? track : coded;
        }

        // A cut is at most 15 and a coded size at least one 16-sample macroblock, so a sample always remains.
        return coded - cut;
    }

    /// <summary>Decodes the alpha picture and checks that it matches the colour picture's size.</summary>
    /// <param name="data">The alpha picture.</param>
    /// <param name="alpha">The alpha stream.</param>
    /// <param name="cancellationToken">Stops decoding between macroblock rows.</param>
    /// <exception cref="InvalidDataException">The alpha picture is not valid or has another size.</exception>
    private void DecodeAlpha(ReadOnlySpan<byte> data, Vp6Stream alpha, CancellationToken cancellationToken)
    {
        _ = Vp6PictureDecoder.Decode(data, alpha, cancellationToken);
        if (alpha.Columns != _colour.Columns || alpha.Rows != _colour.Rows)
        {
            throw new InvalidDataException("A VP6A alpha picture has a different size from its colour picture.");
        }
    }

    /// <summary>Gets the visible width.</summary>
    /// <returns>The width in pixels.</returns>
    private int VisibleWidth()
    {
        var coded = _colour.Columns * Vp6Geometry.MacroblockSize;
        return Visible(coded, Width, _crop < 0 ? -1 : _crop >> CropWidthShift);
    }

    /// <summary>Gets the visible height.</summary>
    /// <returns>The height in pixels.</returns>
    private int VisibleHeight()
    {
        var coded = _colour.Rows * Vp6Geometry.MacroblockSize;
        return Visible(coded, Height, _crop < 0 ? -1 : _crop & CropHeightMask);
    }
}
