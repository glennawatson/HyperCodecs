// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Decodes H.263 pictures in display order.</summary>
internal sealed class H263Decoder : VideoDecoder
{
    /// <summary>The offset of the profile in a 3GPP decoder-specific box payload.</summary>
    private const int ProfileOffset = 6;

    /// <summary>Whether the container declares a maximum picture size.</summary>
    private readonly bool _limitsTrackSize;

    /// <summary>Whether packets hold Sorenson Spark pictures rather than H.263 pictures.</summary>
    private readonly bool _isSorenson;

    /// <summary>The available private reconstruction surfaces, separate from the active reference.</summary>
    private readonly H263SurfaceCache _reconstructions = new();

    /// <summary>The preceding picture, kept private so callers can modify or recycle their output.</summary>
    private VideoFrame? _reference;

    /// <summary>The available resampling surfaces, separate from the decoded references.</summary>
    private H263SurfaceCache? _predictions;

    /// <summary>The reusable coefficient history for Annex I pictures.</summary>
    private H263IntraHistory? _intraHistory;

    /// <summary>The visible and coded geometry of the valid preceding picture, or default after a reset.</summary>
    private H263Format _referenceFormat;

    /// <summary>The extended options from the most recently decoded picture.</summary>
    private H263ExtendedOptions _extendedOptions;

    /// <summary>Initializes a new instance of the <see cref="H263Decoder"/> class.</summary>
    /// <param name="track">The validated video track.</param>
    private H263Decoder(MediaTrack track)
        : base(track.Width, track.Height)
    {
        _isSorenson = track.Codec == MediaCodec.SorensonSpark;
        _limitsTrackSize = !_isSorenson && !track.Configuration.IsEmpty;
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Recycle(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var validSize = _isSorenson ? H263SorensonHeader.IsValidSize(frame.Width, frame.Height) : H263Format.IsValidSize(frame.Width, frame.Height);
        if (validSize && frame.BitsPerSample == VideoFrame.ByteSampleBits
            && frame.HorizontalChromaShift == 1 && frame.VerticalChromaShift == 1)
        {
            RecycleFrame(frame);
        }
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _referenceFormat = default;
        _extendedOptions = default;
    }

    /// <summary>Constructs the decoder for a supported configuration.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>The decoder or null for an unsupported size or profile.</returns>
    internal static H263Decoder? Create(MediaTrack track) => Supports(track) ? new(track) : null;

    /// <summary>Gets the reorder delay of a supported H.263 track.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>Zero for the supported picture types, or negative one for an unsupported configuration.</returns>
    internal static int ReorderDepth(MediaTrack track) => Supports(track) ? 0 : -1;

    /// <summary>Decodes one complete H.263 picture and appends it to the output.</summary>
    /// <param name="packet">The encoded picture.</param>
    /// <param name="output">Receives the picture after successful reconstruction.</param>
    /// <param name="cancellationToken">Cancels the decode before a picture is published.</param>
    /// <exception cref="InvalidDataException">The packet's dimensions or prediction reference do not match the track.</exception>
    internal void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        var bits = new MostSignificantBitReader(packet.Data);
        var header = _isSorenson ? H263SorensonHeader.Read(ref bits, cancellationToken) : H263PictureHeader.Read(ref bits, _extendedOptions, cancellationToken);
        ValidateGeometry(header);
        var format = header.Format;
        var reference = GetReference(header, cancellationToken);
        var frame = RentFrame(format.Width, format.Height, packet.Time);
        var reconstruction = format.RequiresCrop ? _reconstructions.Rent(format.CodedWidth, format.CodedHeight, packet.Time) : frame;
        var published = false;
        try
        {
            var history = header.Options.UsesAdvancedIntra ? _intraHistory ??= new() : null;
            H263PictureRows.Read(ref bits, header, reconstruction, reference, history, cancellationToken);
            if (format.RequiresCrop)
            {
                H263PicturePlanes.CopyVisible(reconstruction, frame, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            frame.SampleAspectRatio = header.Options.Source.SampleAspectRatio;
            if (header.IsDisposable)
            {
                PublishDisposable(frame, reconstruction, output);
                published = true;
                return;
            }

            Publish(frame, reconstruction, output);
            _referenceFormat = format;
            _extendedOptions = header.ExtendedOptions;
            published = true;
        }
        finally
        {
            if (!published)
            {
                RecycleFrame(frame);
                if (reconstruction != frame)
                {
                    _reconstructions.Return(reconstruction);
                }
            }
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _reference = null;
        _reconstructions.Clear();
        _predictions = null;
        _intraHistory = null;
        Reset();
    }

    /// <summary>Checks the size and optional decoder profile in the track description.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>Whether the track can carry the supported H.263 pictures.</returns>
    private static bool Supports(MediaTrack track)
    {
        var configuration = track.Configuration.Span;

        // A profile allows optional tools but does not require each picture to use them. The picture header checks actual tool use.
        return track.Codec == MediaCodec.SorensonSpark
            ? H263SorensonHeader.IsValidSize(track.Width, track.Height)
            : H263Format.IsValidSize(track.Width, track.Height)
                && (configuration.IsEmpty || (configuration.Length > ProfileOffset && configuration[ProfileOffset] <= H263Format.HighestAnnexXProfile));
    }

    /// <summary>Checks that the picture fits the track's declared limits.</summary>
    /// <param name="header">The current picture header.</param>
    /// <exception cref="InvalidDataException">The size exceeds the track dimensions.</exception>
    private void ValidateGeometry(in H263PictureHeader header)
    {
        var format = header.Format;
        if (_limitsTrackSize && (format.Width > Width || format.Height > Height))
        {
            throw new InvalidDataException("The H.263 picture exceeds its track dimensions.");
        }
    }

    /// <summary>Gets the previous reference, resampling it when the current picture invokes Annex P.</summary>
    /// <param name="header">The current picture header.</param>
    /// <param name="cancellationToken">Cancels resampling between rows.</param>
    /// <returns>The reference used for this picture, or null for an intra picture.</returns>
    /// <exception cref="InvalidDataException">A prediction reference is absent or cannot be resampled.</exception>
    private VideoFrame? GetReference(in H263PictureHeader header, CancellationToken cancellationToken)
    {
        if (!header.IsPredictive)
        {
            return null;
        }

        if (_reference is not { } reference || _referenceFormat == default)
        {
            throw new InvalidDataException("The predicted H.263 picture has no reference.");
        }

        var format = header.Format;
        if (!header.Warp.IsExplicit && format == _referenceFormat)
        {
            return reference;
        }

        if (!header.CanResampleReference)
        {
            throw new InvalidDataException("A predicted H.263 picture needs an extended header to resample its reference.");
        }

        var resampled = (_predictions ??= new()).GetScratch(format);
        H263ReferenceResampler.Resample(reference, _referenceFormat, resampled, format, header.Warp.Parameters, header.Motion.RoundsDown, cancellationToken);
        return resampled;
    }

    /// <summary>Publishes the visible picture and retains the entire coded area as a private reference.</summary>
    /// <param name="frame">The visible picture to return.</param>
    /// <param name="reconstruction">The entire decoded picture before cropping.</param>
    /// <param name="output">The caller's presentation queue.</param>
    private void Publish(VideoFrame frame, VideoFrame reconstruction, List<VideoFrame> output)
    {
        var previous = _reference;
        var copyReference = frame == reconstruction;
        var next = copyReference ? GetReferenceTarget(frame, previous) : reconstruction;
        output.Add(frame);
        if (copyReference)
        {
            frame.Y.AsSpan().CopyTo(next.Y);
            frame.U.AsSpan().CopyTo(next.U);
            frame.V.AsSpan().CopyTo(next.V);
        }

        if (previous is not null && previous != next)
        {
            _reconstructions.Return(previous);
        }

        _reference = next;
    }

    /// <summary>Publishes a disposable picture without making it the reference, as the SWF specification defines for Sorenson Spark.</summary>
    /// <param name="frame">The visible picture to return.</param>
    /// <param name="reconstruction">The entire decoded picture before cropping, which is returned to the cache when it is separate.</param>
    /// <param name="output">The caller's presentation queue.</param>
    private void PublishDisposable(VideoFrame frame, VideoFrame reconstruction, List<VideoFrame> output)
    {
        output.Add(frame);
        if (reconstruction != frame)
        {
            _reconstructions.Return(reconstruction);
        }
    }

    /// <summary>Gets an owned surface for the next reference.</summary>
    /// <param name="frame">The complete macroblock picture returned to the caller.</param>
    /// <param name="previous">The previous reference, which may be reused if the size matches.</param>
    /// <returns>The private reference for the next picture.</returns>
    private VideoFrame GetReferenceTarget(VideoFrame frame, VideoFrame? previous) =>
        previous?.Width == frame.Width && previous.Height == frame.Height
            ? previous
            : _reconstructions.Rent(frame.Width, frame.Height, 0);
}
