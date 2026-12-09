// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Decodes MPEG-4 Part 2 Visual video of the Simple and Advanced Simple profiles into 8 bit 4:2:0 frames.</summary>
internal sealed class Mpeg4Decoder : VideoDecoder
{
    /// <summary>The size of a packet that only stands in for a picture that has no data.</summary>
    private const int MaximumStubSize = 19;

    /// <summary>The number of pictures kept: two anchors and the picture being decoded.</summary>
    private const int PictureCount = 3;

    /// <summary>The start code value of a visual object sequence header.</summary>
    private const byte SequenceStartCode = Mpeg4StartCodes.Sequence;

    /// <summary>The bit of the byte after a plane start code that distinguishes predicted pictures from intra and bidirectional ones.</summary>
    private const byte PredictedBit = 0x40;

    /// <summary>The fewest bytes after a picture that can hold another picture.</summary>
    private const int MinimumPackedTail = 7;

    /// <summary>Reads the macroblocks of pictures.</summary>
    private readonly Mpeg4PictureDecoder _pictureDecoder = new();

    /// <summary>The times of the pictures.</summary>
    private readonly Mpeg4PictureTimes _times = new();

    /// <summary>The pictures that hold the anchors and the picture being decoded.</summary>
    private readonly Mpeg4Picture[] _pictures = new Mpeg4Picture[PictureCount];

    /// <summary>The track the decoder was created for, which is the basis of the H.263 decoder for short header pictures.</summary>
    private readonly MediaTrack _track;

    /// <summary>The bytes of the layer header that was last read, so that a repeated header is not read again.</summary>
    private byte[] _layerBytes = [];

    /// <summary>The bytes of the picture that follows a picture in the same packet of a packed stream.</summary>
    private byte[] _packed = [];

    /// <summary>The number of valid bytes in <see cref="_packed"/>.</summary>
    private int _packedLength;

    /// <summary>The layer, or <see langword="null"/> until a layer header has been read.</summary>
    private Mpeg4VideoObjectLayer? _layer;

    /// <summary>The picture state for the layer.</summary>
    private Mpeg4PictureContext? _context;

    /// <summary>The most recent anchor picture.</summary>
    private Mpeg4Picture? _newest;

    /// <summary>The anchor picture before the most recent one, which is the next anchor to be output when pictures are reordered.</summary>
    private Mpeg4Picture? _previous;

    /// <summary>The H.263 decoder that handles pictures with a short video header.</summary>
    private H263Decoder? _shortHeader;

    /// <summary>Whether the stream identified itself as one that packs bidirectional pictures.</summary>
    private bool _divxPacked;

    /// <summary>Whether pictures are output as soon as they are decoded.</summary>
    private bool _lowDelay;

    /// <summary>Whether the first layer header has been read.</summary>
    private bool _hasLayerHeader;

    /// <summary>Whether the last picture was one that is not coded.</summary>
    private bool _skippedLast;

    /// <summary>The time of the last packet.</summary>
    private double _lastTime;

    /// <summary>The byte position where the last picture ended, relative to the start of the data it was decoded from.</summary>
    private int _lastEnd;

    /// <summary>Initializes a new instance of the <see cref="Mpeg4Decoder"/> class.</summary>
    /// <param name="track">The track.</param>
    /// <param name="layer">The layer from the track's configuration, or <see langword="null"/> when there is none.</param>
    private Mpeg4Decoder(MediaTrack track, Mpeg4VideoObjectLayer? layer)
        : base(layer?.Width ?? track.Width, layer?.Height ?? track.Height)
    {
        _track = track;
        if (layer is not null)
        {
            ApplyLayer(layer);
        }
    }

    /// <summary>Gets the start code that begins a picture.</summary>
    private static ReadOnlySpan<byte> PlaneStartCode => [0, 0, 1, Mpeg4StartCodes.Plane];

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        Flush(output, CancellationToken.None);
    }

    /// <inheritdoc/>
    public override void Recycle(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var layer = _layer;
        var matches = layer is null ? frame.Width == Width && frame.Height == Height : frame.Width == layer.Width && frame.Height == layer.Height;
        if (matches && frame.BitsPerSample == VideoFrame.ByteSampleBits && frame.HorizontalChromaShift == 1 && frame.VerticalChromaShift == 1)
        {
            RecycleFrame(frame);
            return;
        }

        _shortHeader?.Recycle(frame);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _times.Reset();
        _newest = null;
        _previous = null;
        _packedLength = 0;
        _skippedLast = false;
        _shortHeader?.Reset();
    }

    /// <summary>Creates a decoder for a track.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The decoder, or <see langword="null"/> when the track is not supported.</returns>
    internal static Mpeg4Decoder? Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return TryReadConfiguration(track, out var layer) ? new(track, layer) : null;
    }

    /// <summary>Gets the number of pictures the decoder holds back before it outputs one.</summary>
    /// <param name="track">The track.</param>
    /// <returns>-1 when the track is not supported, 0 when pictures are output in decode order, otherwise 1.</returns>
    internal static int ReorderDepth(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (!TryReadConfiguration(track, out var layer))
        {
            return -1;
        }

        return layer is { LowDelay: true } ? 0 : 1;
    }

    /// <summary>Decodes a packet.</summary>
    /// <param name="packet">The packet, holding one picture, or a picture with a bidirectional picture packed after it.</param>
    /// <param name="output">Receives the frames that are ready.</param>
    /// <param name="cancellationToken">The token that cancels the decode.</param>
    /// <exception cref="InvalidDataException">The packet is not valid.</exception>
    /// <exception cref="NotSupportedException">The packet uses a tool outside the Simple and Advanced Simple profiles.</exception>
    internal void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        _lastTime = packet.Time;
        var packetData = packet.Data;
        if (Mpeg4StartCodes.IsShortHeader(packetData))
        {
            (_shortHeader ??= CreateShortHeader()).Decode(packet, output, cancellationToken);
            return;
        }

        _skippedLast = false;
        var data = SelectData(packetData, out var fromBuffer);
        var offset = ReadHeaders(data);
        if (offset < 0)
        {
            if (!_hasLayerHeader && data.Length > MaximumStubSize)
            {
                throw new InvalidDataException("An MPEG-4 packet has no video object plane.");
            }

            return;
        }

        if (DecodePicture(data, offset, packet.Time, output, cancellationToken) && _divxPacked)
        {
            KeepPackedTail(packetData, fromBuffer);
        }
    }

    /// <summary>Outputs the picture that is still held back.</summary>
    /// <param name="output">Receives the frame.</param>
    /// <param name="cancellationToken">The token that cancels the decode.</param>
    internal void Flush(List<VideoFrame> output, CancellationToken cancellationToken)
    {
        var newest = _newest;
        if ((_lowDelay && !_skippedLast) || newest is null)
        {
            return;
        }

        Emit(newest, _skippedLast ? _lastTime : newest.Time, output, cancellationToken);
        _newest = null;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _shortHeader?.Dispose();
        _shortHeader = null;
    }

    /// <summary>Reads the layer from a track's configuration.</summary>
    /// <param name="track">The track.</param>
    /// <param name="layer">Receives the layer, or <see langword="null"/> when the track has none.</param>
    /// <returns><see langword="false"/> when the track cannot be decoded.</returns>
    private static bool TryReadConfiguration(MediaTrack track, out Mpeg4VideoObjectLayer? layer)
    {
        try
        {
            layer = Mpeg4LayerFinder.Find(track.Configuration.Span);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            layer = null;
            return false;
        }

        return layer is not null || (track.Width > 0 && track.Height > 0);
    }

    /// <summary>Finds where the data after a start code ends.</summary>
    /// <param name="data">The packet bytes.</param>
    /// <param name="start">The index of the first byte after the start code.</param>
    /// <returns>The index of the next start code, or the length of the data when there is none.</returns>
    private static int EndOfPayload(ReadOnlySpan<byte> data, int start)
    {
        var next = Mpeg4StartCodes.FindNext(data, start);
        return next < 0 ? data.Length : next;
    }

    /// <summary>Creates the decoder of pictures with a short video header.</summary>
    /// <returns>The decoder.</returns>
    /// <exception cref="NotSupportedException">The picture size is not one the short header supports.</exception>
    private H263Decoder CreateShortHeader()
    {
        var layer = _layer;
        var track = _track with { Codec = MediaCodec.H263, Configuration = default, Width = layer?.Width ?? Width, Height = layer?.Height ?? Height };
        return H263Decoder.Create(track) ?? throw new NotSupportedException("The MPEG-4 short video header picture has a size that H.263 does not support.");
    }

    /// <summary>Chooses the data of the next picture: the packet, or the picture that an earlier packet carried along.</summary>
    /// <param name="packetData">The bytes of the packet.</param>
    /// <param name="fromBuffer">Receives whether the data is the stored picture.</param>
    /// <returns>The bytes to decode.</returns>
    private ReadOnlySpan<byte> SelectData(ReadOnlySpan<byte> packetData, out bool fromBuffer)
    {
        fromBuffer = false;
        var length = _packedLength;
        if (length == 0)
        {
            return packetData;
        }

        _packedLength = 0;
        var first = Mpeg4StartCodes.FindNext(packetData, 0);
        if (first >= 0 && packetData[first + Mpeg4StartCodes.Length - 1] == SequenceStartCode)
        {
            return packetData;
        }

        fromBuffer = true;
        return _packed.AsSpan(0, length);
    }

    /// <summary>Remembers the rest of a packet when it holds another picture.</summary>
    /// <param name="packetData">The bytes of the packet.</param>
    /// <param name="fromBuffer">Whether the picture that was just decoded came from the stored data rather than the packet.</param>
    private void KeepPackedTail(ReadOnlySpan<byte> packetData, bool fromBuffer)
    {
        var position = fromBuffer ? 0 : _lastEnd;
        if (packetData.Length - position <= MinimumPackedTail)
        {
            return;
        }

        // The search stops one byte short so that the byte after the start code is always there.
        var found = packetData[position..^1].IndexOf(PlaneStartCode);
        if (found < 0 || (packetData[position + found + PlaneStartCode.Length] & PredictedBit) != 0)
        {
            return;
        }

        var length = packetData.Length - position;
        if (_packed.Length < length)
        {
            _packed = new byte[length];
        }

        packetData[position..].CopyTo(_packed);
        _packedLength = length;
    }

    /// <summary>Reads the headers before a picture.</summary>
    /// <param name="data">The packet bytes.</param>
    /// <returns>The index of the first byte after the picture start code, or -1 when the data has no picture.</returns>
    /// <exception cref="InvalidDataException">A header is not valid.</exception>
    /// <exception cref="NotSupportedException">A header uses a tool outside the Simple and Advanced Simple profiles.</exception>
    private int ReadHeaders(ReadOnlySpan<byte> data)
    {
        var position = 0;
        var sawLayer = false;
        while ((position = Mpeg4StartCodes.FindNext(data, position)) >= 0)
        {
            var code = data[position + Mpeg4StartCodes.Length - 1];
            position += Mpeg4StartCodes.Length;
            if (code == Mpeg4StartCodes.Plane)
            {
                return position;
            }

            var end = EndOfPayload(data, position);
            if (code is >= Mpeg4StartCodes.FirstLayer and <= Mpeg4StartCodes.LastLayer && !sawLayer)
            {
                sawLayer = true;
                ReadLayer(data[position..end]);
            }
            else if (code == Mpeg4StartCodes.UserData && Mpeg4UserData.IsDivxPacked(data[position..end]) is { } packed)
            {
                _divxPacked = packed;
            }
        }

        return -1;
    }

    /// <summary>Reads a layer header unless it repeats the one that was read last.</summary>
    /// <param name="payload">The header bytes, after the start code.</param>
    /// <exception cref="InvalidDataException">The header is not valid.</exception>
    /// <exception cref="NotSupportedException">The header uses a tool outside the Simple and Advanced Simple profiles.</exception>
    private void ReadLayer(ReadOnlySpan<byte> payload)
    {
        _times.ForgetFrameDistance();
        if (_layer is not null && payload.SequenceEqual(_layerBytes))
        {
            return;
        }

        var bits = new MostSignificantBitReader(payload);
        var layer = Mpeg4LayerReader.Read(ref bits);
        _layerBytes = payload.ToArray();
        ApplyLayer(layer);
    }

    /// <summary>Takes in a layer, preparing the pictures and the picture state for it.</summary>
    /// <param name="layer">The layer.</param>
    private void ApplyLayer(Mpeg4VideoObjectLayer layer)
    {
        var resized = _layer is null || layer.HasDifferentSize(_layer);
        if (!_hasLayerHeader || layer.HasControlParameters)
        {
            _lowDelay = layer.LowDelay;
        }

        _hasLayerHeader = true;
        _layer = layer;
        if (resized)
        {
            for (var index = 0; index < _pictures.Length; index++)
            {
                _pictures[index] = new(layer.MacroblockColumns, layer.MacroblockRows);
            }

            _newest = null;
            _previous = null;
        }

        _context = new(layer, _pictures[0]);
    }

    /// <summary>Decodes the picture that starts after a plane start code and outputs the frames that become ready.</summary>
    /// <param name="data">The bytes to decode.</param>
    /// <param name="offset">The index of the first byte after the plane start code.</param>
    /// <param name="time">The presentation time of the packet.</param>
    /// <param name="output">Receives the frames.</param>
    /// <param name="cancellationToken">The token that cancels the decode.</param>
    /// <returns><see langword="true"/> when the picture was decoded; <see langword="false"/> when it was skipped.</returns>
    /// <exception cref="InvalidDataException">The picture is not valid.</exception>
    private bool DecodePicture(ReadOnlySpan<byte> data, int offset, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        var layer = _layer ?? throw new InvalidDataException("An MPEG-4 picture has no layer header before it.");
        var context = RequiredState.Value(_context);
        var bits = new MostSignificantBitReader(data[offset..]);
        var header = Mpeg4PlaneReader.Read(ref bits, layer);
        if (!Admit(layer, header))
        {
            return false;
        }

        var current = FreePicture();
        current.Time = time;
        PrepareContext(context, current, header);
        _pictureDecoder.Decode(ref bits, context, cancellationToken);
        _lastEnd = offset + (int)(bits.BitPosition >> 3);
        Publish(current, header.Type == Mpeg4PictureType.Bidirectional, time, output, cancellationToken);
        return true;
    }

    /// <summary>Takes in the time of a picture and tells whether the picture can be decoded.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="header">The picture header.</param>
    /// <returns><see langword="true"/> when the picture has data and the references it needs.</returns>
    /// <exception cref="InvalidDataException">A predicted picture has no reference.</exception>
    private bool Admit(Mpeg4VideoObjectLayer layer, in Mpeg4PlaneHeader header)
    {
        if (header.Type == Mpeg4PictureType.Bidirectional && _lowDelay && !layer.HasControlParameters)
        {
            _lowDelay = false;
        }

        if (!_times.Update(header, layer.TimeResolution, layer.IsProgressive))
        {
            return false;
        }

        _skippedLast = !header.IsCoded;
        return !_skippedLast && HasReferences(header.Type);
    }

    /// <summary>Tells whether the pictures a picture predicts from are there.</summary>
    /// <param name="type">The coding type of the picture.</param>
    /// <returns><see langword="true"/> when the picture can be decoded; <see langword="false"/> for a bidirectional picture without its anchors, which is skipped.</returns>
    /// <exception cref="InvalidDataException">A predicted picture has no reference.</exception>
    private bool HasReferences(Mpeg4PictureType type)
    {
        if (type == Mpeg4PictureType.Bidirectional)
        {
            return _previous is not null;
        }

        if (type == Mpeg4PictureType.Intra || _newest is not null)
        {
            return true;
        }

        throw new InvalidDataException("A predicted MPEG-4 picture has no reference picture.");
    }

    /// <summary>Sets up the picture state for a picture.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="current">The picture to decode into.</param>
    /// <param name="header">The picture header.</param>
    /// <exception cref="InvalidDataException">The sprite warping points are not valid.</exception>
    private void PrepareContext(Mpeg4PictureContext context, Mpeg4Picture current, in Mpeg4PlaneHeader header)
    {
        context.Header = header;
        context.Current = current;
        var bidirectional = header.Type == Mpeg4PictureType.Bidirectional;
        context.Last = bidirectional ? _previous : _newest;
        context.Next = bidirectional ? _newest : null;
        context.AnchorTime = _times.AnchorDistance;
        context.BidirectionalTime = _times.BidirectionalDistance;
        context.AnchorFieldTime = _times.AnchorFieldDistance;
        context.BidirectionalFieldTime = _times.BidirectionalFieldDistance;
        if (context.UsesGlobalMotion)
        {
            context.ConfigureGlobalMotion(header.Warp);
        }

        context.Prediction.Configure(context.Layer.QuarterPixel, context.Layer.Width, context.Layer.Height);
    }

    /// <summary>Finds a picture that is not an anchor; with three pictures and two anchors, the last one is free when the others are not.</summary>
    /// <returns>The picture.</returns>
    private Mpeg4Picture FreePicture()
    {
        for (var index = 0; index < _pictures.Length - 1; index++)
        {
            var picture = _pictures[index];
            if (picture != _newest && picture != _previous)
            {
                return picture;
            }
        }

        return _pictures[^1];
    }

    /// <summary>Retains a decoded anchor and outputs the frame that is due.</summary>
    /// <param name="current">The picture that was decoded.</param>
    /// <param name="bidirectional">Whether the picture was a bidirectional one.</param>
    /// <param name="time">The presentation time of the packet.</param>
    /// <param name="output">Receives the frame.</param>
    /// <param name="cancellationToken">The token that cancels the decode.</param>
    private void Publish(Mpeg4Picture current, bool bidirectional, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        if (!bidirectional)
        {
            _previous = _newest;
            _newest = current;
        }

        if (bidirectional || _lowDelay)
        {
            Emit(current, time, output, cancellationToken);
        }
        else if (_previous is { } previous)
        {
            Emit(previous, previous.Time, output, cancellationToken);
        }
    }

    /// <summary>Copies the visible part of a picture into a frame.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="time">The presentation time of the frame.</param>
    /// <param name="output">Receives the frame.</param>
    /// <param name="cancellationToken">The token that cancels the copy.</param>
    private void Emit(Mpeg4Picture picture, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        var layer = RequiredState.Value(_layer);
        var frame = RentFrame(layer.Width, layer.Height, time);
        MpegVideoCodedFrames.CopyVisible(picture.Samples, frame, cancellationToken);
        output.Add(frame);
    }
}
