// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Decodes FFV1 version 3 video into its native YCbCr planes.</summary>
[System.Diagnostics.DebuggerDisplay("Ffv1Decoder: {Width}x{Height}")]
public sealed class Ffv1Decoder : VideoDecoder
{
    /// <summary>The constant chroma value for grayscale pictures.</summary>
    private const byte NeutralChroma = 128;

    /// <summary>The shared configuration and immutable quantizers.</summary>
    private readonly Ffv1DecodingConfiguration _configuration;

    /// <summary>The decoder's owned slice models and workspace.</summary>
    private readonly Ffv1PictureState _picture;

    /// <summary>Whether the models have survived a complete preceding frame.</summary>
    private bool _hasPicture;

    /// <summary>Initializes a new instance of the <see cref="Ffv1Decoder"/> class.</summary>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <param name="configuration">The validated stream layout.</param>
    private Ffv1Decoder(int width, int height, Ffv1DecodingConfiguration configuration)
        : base(width, height)
    {
        _configuration = configuration;
        _picture = new(configuration, width);
    }

    /// <summary>Creates a decoder for a supported FFV1 track.</summary>
    /// <param name="track">The track with an RFC 9043 Configuration Record.</param>
    /// <returns>The decoder, or null for an unsupported track.</returns>
    /// <exception cref="InvalidDataException">The FFV1 configuration is malformed.</exception>
    public static Ffv1Decoder? Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var configuration = ReadTrack(track);
        return configuration is null ? null : new(track.Width, track.Height, configuration);
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <summary>Decodes a packet, appending the picture only after every slice has been reconstructed.</summary>
    /// <param name="packet">The complete container packet.</param>
    /// <param name="output">Receives the reconstructed picture.</param>
    /// <param name="cancellationToken">Cancels between slices and rows.</param>
    /// <exception cref="InvalidDataException">The packet is malformed or requires missing adaptive state.</exception>
    public void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        var prior = _hasPicture;
        _hasPicture = false;
        Ffv1PacketSlices.Read(packet.Data, _configuration, _picture.Slices, cancellationToken);
        var frame = RentFrame(Width, Height, packet.Time, _configuration.HorizontalShift, _configuration.VerticalShift, _configuration.BitsPerSample);
        try
        {
            DecodeSlices(packet.Data, frame, prior, cancellationToken);
            if (!_configuration.Chroma)
            {
                FillNeutralChroma(frame);
            }

            output.Add(frame);
            _hasPicture = true;
        }
        finally
        {
            if (!_hasPicture)
            {
                Recycle(frame);
            }
        }
    }

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Reset() => _hasPicture = false;

    /// <summary>Returns zero for a readable FFV1 track, which never reorders pictures.</summary>
    /// <param name="track">The track with its codec configuration.</param>
    /// <returns>Zero for FFV1, or negative one if the configuration cannot be decoded.</returns>
    internal static int ReorderDepth(MediaTrack track)
    {
        try
        {
            return ReadTrack(track) is null ? -1 : 0;
        }
        catch (InvalidDataException)
        {
            return -1;
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // State belongs entirely to the decoder and holds no native handles.
    }

    /// <summary>Fills the display chroma planes for a grayscale frame.</summary>
    /// <param name="frame">The frame with only its luma decoded.</param>
    private static void FillNeutralChroma(VideoFrame frame)
    {
        if (frame.BitsPerSample == VideoFrame.ByteSampleBits)
        {
            frame.U.AsSpan().Fill(NeutralChroma);
            frame.V.AsSpan().Fill(NeutralChroma);
            return;
        }

        var centre = (ushort)(1 << (frame.BitsPerSample - 1));
        frame.U16.AsSpan().Fill(centre);
        frame.V16.AsSpan().Fill(centre);
    }

    /// <summary>Reads the configuration from a version 3 FFV1 track.</summary>
    /// <param name="track">The track carrying the configuration.</param>
    /// <returns>The parsed configuration when the format is supported.</returns>
    private static Ffv1DecodingConfiguration? ReadTrack(MediaTrack track)
    {
        if (track.Kind != MediaTrackKind.Video || track.Codec != MediaCodec.Ffv1 || track.Configuration.IsEmpty)
        {
            return null;
        }

        try
        {
            return Ffv1ConfigurationReader.Read(track.Configuration.Span, track.Width, track.Height);
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Decodes each slice in wire order while tracking whether the grid is covered once.</summary>
    /// <param name="packet">The frame payload.</param>
    /// <param name="frame">The output picture.</param>
    /// <param name="prior">Whether the preceding usable picture has live contexts.</param>
    /// <param name="cancellationToken">Cancels between slices and rows.</param>
    /// <exception cref="InvalidDataException">A keyframe is required or the slice grid is not filled.</exception>
    private void DecodeSlices(ReadOnlySpan<byte> packet, VideoFrame frame, bool prior, CancellationToken cancellationToken)
    {
        var slices = _picture.Slices;
        var grid = _configuration.Grid;
        var covered = 0;
        var keyframe = false;
        for (var index = slices.Count - 1; index >= 0; index--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (offset, length) = slices[index];
            var reader = new Ffv1RangeReader(packet.Slice(offset, length), _configuration.Transitions);
            if (index == slices.Count - 1)
            {
                keyframe = ReadKeyframe(ref reader, prior);
                _picture.Begin(keyframe);
            }

            var header = Ffv1SliceHeader.Read(ref reader, _configuration);
            var region = header.Region;
            var context = _picture.Visit(grid, region, keyframe);
            Ffv1SliceDecoder.Read(ref reader, _configuration, header, context, frame, _picture, cancellationToken);
            covered += region.Columns * region.Rows;
        }

        if (covered != grid.Columns * grid.Rows)
        {
            throw new InvalidDataException("The FFV1 picture is missing one or more slices.");
        }
    }

    /// <summary>Reads the frame flag and validates whether adaptive decoding can start.</summary>
    /// <param name="reader">The range coder at the start of the first slice.</param>
    /// <param name="prior">Whether the preceding picture supplied usable contexts.</param>
    /// <returns>Whether the frame resets its contexts.</returns>
    /// <exception cref="InvalidDataException">The first slice has no usable keyframe flag.</exception>
    private bool ReadKeyframe(ref Ffv1RangeReader reader, bool prior)
    {
        var state = Ffv1RangeStates.Initial;
        var keyframe = reader.ReadBit(ref state);
        if (!keyframe && (_configuration.Intra || !prior))
        {
            throw new InvalidDataException("The FFV1 decoder needs a keyframe before it can decode this packet.");
        }

        return keyframe;
    }
}
