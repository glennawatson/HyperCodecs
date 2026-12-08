// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>Decodes Flash Screen Video, version 1 and version 2, into full-range BT.601 pictures with a colour-difference sample for every pixel.</summary>
/// <remarks>
/// A picture is a grid of blocks stored from the bottom left, each block holding its pixels as zlib data. An inter packet leaves a block unchanged when the
/// block has no data. A key packet may change the size of the picture or of its blocks; an inter packet may not. Version 2 adds a 15-bit and
/// palette colour space, blocks that change only some lines of the key picture, blocks whose zlib data is primed with the data of a key block, a stream
/// palette, and a second set of blocks applied over the key picture.
/// </remarks>
internal sealed class ScreenVideoDecoder : VideoDecoder
{
    /// <summary>The picture the decoder keeps from packet to packet.</summary>
    private readonly ScreenVideoState _state;

    /// <summary>Initializes a new instance of the <see cref="ScreenVideoDecoder"/> class.</summary>
    /// <param name="track">The validated video track.</param>
    private ScreenVideoDecoder(MediaTrack track)
        : base(track.Width, track.Height) => _state = new(track.Codec == MediaCodec.ScreenVideo2);

    /// <summary>Gets the last decoded picture as blue, green and red bytes, top row first, before conversion to luma and colour difference.</summary>
    internal ReadOnlySpan<byte> Pixels => _state.Canvas.AsSpan(0, _state.Geometry.ImageWidth * _state.Geometry.ImageHeight * ScreenVideoPixels.BytesPerPixel);

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Recycle(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.BitsPerSample == VideoFrame.ByteSampleBits && frame.HorizontalChromaShift == 0 && frame.VerticalChromaShift == 0)
        {
            RecycleFrame(frame);
        }
    }

    /// <inheritdoc/>
    public override void Reset() => _state.Reset();

    /// <summary>Constructs the decoder for a supported track.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>The decoder, or null when the track holds neither Screen Video version.</returns>
    internal static ScreenVideoDecoder? Create(MediaTrack track) => Supports(track) ? new(track) : null;

    /// <summary>Gets the reorder delay of a Screen Video track, which has none.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>Zero, or -1 for a track that is not Screen Video.</returns>
    internal static int ReorderDepth(MediaTrack track) => Supports(track) ? 0 : -1;

    /// <summary>Decodes one packet and appends its picture to the output.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="output">Receives the picture.</param>
    /// <param name="cancellationToken">Stops decoding between rows of blocks.</param>
    /// <exception cref="InvalidDataException">The packet is not a valid Screen Video packet for this stream.</exception>
    internal void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        ScreenVideoPicture.Decode(_state, packet.Data, packet.IsKey, cancellationToken);
        var width = _state.Geometry.ImageWidth;
        var height = _state.Geometry.ImageHeight;
        var frame = RentFrame(width, height, packet.Time, 0, 0, VideoFrame.ByteSampleBits);
        _state.Luma.AsSpan(0, width * height).CopyTo(frame.Y);
        _state.BlueDifference.AsSpan(0, width * height).CopyTo(frame.U);
        _state.RedDifference.AsSpan(0, width * height).CopyTo(frame.V);
        output.Add(frame);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _state.Dispose();
        }
    }

    /// <summary>Checks the codec.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>Whether the track holds Screen Video.</returns>
    private static bool Supports(MediaTrack track) => track.Codec is MediaCodec.ScreenVideo or MediaCodec.ScreenVideo2;
}
