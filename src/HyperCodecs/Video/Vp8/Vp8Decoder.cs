// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Decodes VP8 packets into planar 4:2:0 video frames, retaining prediction state across packets.</summary>
[DebuggerDisplay("VP8: {Width}x{Height}")]
internal sealed class Vp8Decoder : VideoDecoder
{
    /// <summary>The retained reconstruction and prediction workspace.</summary>
    private readonly Vp8VideoPicture _picture;

    /// <summary>Whether the decoder has released its workspace.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="Vp8Decoder"/> class.</summary>
    /// <param name="width">The visible luma width.</param>
    /// <param name="height">The visible luma height.</param>
    private Vp8Decoder(int width, int height)
        : base(width, height) => _picture = new(width, height);

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Reset() => _picture.Reset();

    /// <summary>Creates a decoder for a VP8 track with known coded dimensions.</summary>
    /// <param name="track">The VP8 video track.</param>
    /// <returns>The decoder, or null when the track does not describe supported VP8 video.</returns>
    internal static Vp8Decoder? Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return ReorderDepth(track) < 0 ? null : new(track.Width, track.Height);
    }

    /// <summary>Returns zero for VP8, whose hidden reference frames do not reorder display output.</summary>
    /// <param name="track">The track with its coded dimensions.</param>
    /// <returns>Zero for a valid VP8 track; otherwise negative one.</returns>
    internal static int ReorderDepth(MediaTrack track) =>
        track.Kind == MediaTrackKind.Video && track.Codec == MediaCodec.Vp8
        && track.Width is > 0 and <= Vp8VideoTag.MaximumDimension && track.Height is > 0 and <= Vp8VideoTag.MaximumDimension ? 0 : -1;

    /// <summary>Decodes a packet, retaining its references even if the image is not displayed.</summary>
    /// <param name="packet">One complete coded frame in bitstream order.</param>
    /// <param name="output">Receives the frame when its show flag is set.</param>
    /// <param name="cancellationToken">Cancels reconstruction between macroblock rows.</param>
    internal void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        var complete = false;
        try
        {
            var data = packet.Data;
            var tag = Vp8VideoTag.Read(data, Width, Height);
            var slot = _picture.Begin(tag.Key);
            Reconstruct(data, tag, slot, cancellationToken);
            if (tag.Show)
            {
                Show(slot, packet.Time, output);
            }

            complete = true;
        }
        finally
        {
            if (!complete)
            {
                _picture.Reset();
            }
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // The class has no finalizer, so this only runs from Dispose(). Releasing twice is harmless.
        _disposed = true;
        _picture.Release();
    }

    /// <summary>Copies the visible rectangle without the strided right edge padding.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="stride">The number of samples between consecutive rows.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="width">The visible luma width.</param>
    private static void Crop(ReadOnlySpan<byte> source, int stride, Span<byte> target, int width)
    {
        if (stride == width)
        {
            source[..target.Length].CopyTo(target);
            return;
        }

        var offset = 0;
        for (var start = 0; start < target.Length; start += width)
        {
            source.Slice(offset, width).CopyTo(target[start..]);
            offset += stride;
        }
    }

    /// <summary>Reads the compressed headers, reconstructs the picture and updates the reference assignments.</summary>
    /// <param name="data">The bounded input packet or partition bytes.</param>
    /// <param name="tag">The validated uncompressed frame header.</param>
    /// <param name="slot">The backing buffer index.</param>
    /// <param name="cancellationToken">Cancels processing between macroblock rows.</param>
    private void Reconstruct(ReadOnlySpan<byte> data, in Vp8VideoTag tag, int slot, CancellationToken cancellationToken)
    {
        var control = new Vp8Boolean(data.Slice(tag.Prefix, tag.ControlBytes));
        Span<byte> frameProbabilities = stackalloc byte[Vp8VideoEntropy.Size];
        _picture.Probabilities.CopyTo(frameProbabilities);
        var entropy = new Vp8VideoEntropy(frameProbabilities);
        Span<Vp8Quantization> quantizers = stackalloc Vp8Quantization[Vp8Segmentation.Count];
        var header = Vp8VideoFrameHeader.Read(ref control, tag, _picture, entropy, quantizers);
        var planes = _picture.Planes(slot);
        var partitions = Vp8TokenPartitions.Open(data[(tag.Prefix + tag.ControlBytes)..], header.PartitionCount, _picture.Rows / Vp8Decode.MacroblockEdge);
        var work = new Vp8VideoFrameWork(_picture, planes, header, entropy, quantizers);
        Vp8VideoRows.Decode(ref control, ref partitions, work, cancellationToken);
        if (_picture.Filter.Level != 0)
        {
            Vp8VideoFilter.Apply(planes, _picture.Filter, _picture.FilterLevels, tag.Key, cancellationToken);
        }

        if (header.References.RefreshEntropy)
        {
            frameProbabilities.CopyTo(_picture.Probabilities);
        }

        _picture.Commit(slot, header.References);
    }

    /// <summary>Copies the visible picture into a recyclable frame.</summary>
    /// <param name="slot">The backing buffer index.</param>
    /// <param name="time">When the decoded picture is shown.</param>
    /// <param name="output">The destination for the reconstructed samples or frame.</param>
    private void Show(int slot, double time, List<VideoFrame> output)
    {
        var frame = RentFrame(Width, Height, time);
        var planes = _picture.Planes(slot);
        Crop(planes.Luma, planes.LumaStride, frame.Y, Width);
        Crop(planes.ChromaBlue, planes.ChromaStride, frame.U, frame.ChromaWidth);
        Crop(planes.ChromaRed, planes.ChromaStride, frame.V, frame.ChromaWidth);
        output.Add(frame);
    }
}
