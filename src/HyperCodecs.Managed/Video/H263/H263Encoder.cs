// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.H263;

/// <summary>Writes H.263 intra and predicted pictures in playback order.</summary>
[DebuggerDisplay("H.263 {_format.Geometry.Width}x{_format.Geometry.Height}, picture {_temporalReference}")]
public sealed class H263Encoder
{
    /// <summary>Room for a prediction and a separate reconstruction at each of two alternating sizes.</summary>
    private const int WorkingSurfaceCapacity = 4;

    /// <summary>The quantizer used throughout the sequence.</summary>
    private readonly int _quantizer;

    /// <summary>The motion vector rules used by predicted pictures.</summary>
    private readonly H263MotionMode _motionMode;

    /// <summary>The counter frequency used by the sequence.</summary>
    private readonly H263PictureClock _clock;

    /// <summary>The requested pixel aspect ratio, reapplied when the size changes.</summary>
    private readonly VideoSampleAspectRatio _sampleAspectRatio;

    /// <summary>Whether the encoder signals Annex T quantizers and coefficient ranges.</summary>
    private readonly bool _modifiedQuantization;

    /// <summary>The selected Annex I coefficient prediction mode.</summary>
    private readonly H263IntraPrediction _intraPrediction;

    /// <summary>Whether to signal Annex S inter code tables.</summary>
    private readonly bool _alternativeInterCodes;

    /// <summary>The Annex F motion search mode for predicted pictures.</summary>
    private readonly H263AdvancedPredictionMode _advancedPrediction;

    /// <summary>Whether reconstructed pictures use Annex J deblocking.</summary>
    private readonly bool _deblockingFilter;

    /// <summary>The slice limits and bitstream order requested for this sequence.</summary>
    private readonly H263SliceOptions _sliceOptions;

    /// <summary>The writable prediction and reconstruction surfaces not currently held as a reference.</summary>
    private readonly H263SurfaceCache _workingSurfaces = new(WorkingSurfaceCapacity);

    /// <summary>The source format of the current picture sequence.</summary>
    private H263SourceFormat _format;

    /// <summary>The reusable padded input, allocated only for partial macroblocks.</summary>
    private H263SurfaceCache? _paddedSources;

    /// <summary>Coefficient edges reused across Annex I intra pictures.</summary>
    private H263IntraHistory? _intraHistory;

    /// <summary>The most recently completed picture, kept independently of the caller's frame.</summary>
    private VideoFrame? _reference;

    /// <summary>The next picture clock value.</summary>
    private int _temporalReference;

    /// <summary>The last completed picture identity for Annex K frame identifiers.</summary>
    private H263SliceIdentity _previousSliceIdentity;

    /// <summary>The frame identifier of the last completed Annex K picture.</summary>
    private uint _sliceFrameIdentifier;

    /// <summary>Initializes a new instance of the <see cref="H263Encoder"/> class.</summary>
    /// <param name="width">The standard luma width from H.263 Table 2.</param>
    /// <param name="height">The matching luma height.</param>
    /// <param name="quantizer">The quantizer code, from 1 to 31.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions or quantizer do not fit the baseline format.</exception>
    public H263Encoder(int width, int height, int quantizer)
        : this(width, height, quantizer, H263MotionMode.Bounded)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="H263Encoder"/> class with a motion vector mode.</summary>
    /// <param name="width">The visible luma width. Nonstandard sizes require an extended mode.</param>
    /// <param name="height">The matching luma height.</param>
    /// <param name="quantizer">The quantizer code, from 1 to 31.</param>
    /// <param name="motionMode">Selects the header layout and motion vector rules.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, quantizer or motion mode are invalid.</exception>
    public H263Encoder(int width, int height, int quantizer, H263MotionMode motionMode)
        : this(width, height, quantizer, motionMode, default)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="H263Encoder"/> class with a picture clock.</summary>
    /// <param name="width">The visible luma width. Nonstandard sizes require an extended mode.</param>
    /// <param name="height">The matching luma height.</param>
    /// <param name="quantizer">The quantizer code, from 1 to 31.</param>
    /// <param name="motionMode">The header layout and motion vector rules.</param>
    /// <param name="clock">The clock to signal. A custom clock requires an extended header mode.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, quantizer, motion mode or clock are invalid.</exception>
    public H263Encoder(int width, int height, int quantizer, H263MotionMode motionMode, H263PictureClock clock)
        : this(width, height, quantizer, motionMode, clock, default)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="H263Encoder"/> class with a pixel aspect ratio.</summary>
    /// <param name="width">The visible luma width. Nonstandard sizes require an extended mode.</param>
    /// <param name="height">The matching visible luma height.</param>
    /// <param name="quantizer">The quantizer code, from 1 to 31.</param>
    /// <param name="motionMode">The header layout and motion vector rules.</param>
    /// <param name="clock">The clock to signal. A custom clock requires an extended header mode.</param>
    /// <param name="sampleAspectRatio">The ratio to signal, or default for standard pixels in a standard picture and square pixels in a custom picture.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, quantizer, motion mode, aspect ratio or clock are invalid.</exception>
    public H263Encoder(int width, int height, int quantizer, H263MotionMode motionMode, H263PictureClock clock, VideoSampleAspectRatio sampleAspectRatio)
        : this(width, height, quantizer, motionMode, clock, sampleAspectRatio, useModifiedQuantization: false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="H263Encoder"/> class with optional Annex T quantization.</summary>
    /// <param name="width">The visible luma width.</param>
    /// <param name="height">The visible luma height.</param>
    /// <param name="quantizer">The initial luma quantizer of each picture, from 1 to 31.</param>
    /// <param name="motionMode">The header layout and motion vector rules.</param>
    /// <param name="clock">The clock to signal.</param>
    /// <param name="sampleAspectRatio">The ratio to signal, or default for the picture format's usual ratio.</param>
    /// <param name="useModifiedQuantization">Whether to use Annex T quantizers and coefficient ranges. Requires an extended motion mode.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, quantizer, aspect ratio, or motion mode are invalid.</exception>
    /// <exception cref="ArgumentException">Annex T is requested without extended headers.</exception>
    public H263Encoder(
        int width,
        int height,
        int quantizer,
        H263MotionMode motionMode,
        H263PictureClock clock,
        VideoSampleAspectRatio sampleAspectRatio,
        bool useModifiedQuantization)
    {
        if (motionMode is < H263MotionMode.Bounded or > H263MotionMode.ExtendedUnlimited)
        {
            throw new ArgumentOutOfRangeException(nameof(motionMode));
        }

        if (clock.IsCustom && motionMode < H263MotionMode.ExtendedBounded)
        {
            throw new ArgumentOutOfRangeException(nameof(clock), "A custom clock requires an extended H.263 picture header.");
        }

        if (useModifiedQuantization && motionMode < H263MotionMode.ExtendedBounded)
        {
            throw new ArgumentException("H.263 modified quantization requires an extended picture header.", nameof(useModifiedQuantization));
        }

        H263PictureWriter.ValidateQuantizer(quantizer);
        _format = H263CustomFormat.ForEncoding(width, height, sampleAspectRatio, motionMode);
        _quantizer = quantizer;
        _motionMode = motionMode;
        _clock = clock;
        _sampleAspectRatio = sampleAspectRatio;
        _modifiedQuantization = useModifiedQuantization;
    }

    /// <summary>Initializes a new instance of the <see cref="H263Encoder"/> class with the selected intra predictor.</summary>
    /// <param name="width">The visible luma width.</param>
    /// <param name="height">The visible luma height.</param>
    /// <param name="quantizer">The initial luma quantizer.</param>
    /// <param name="options">The picture header and coefficient coding options.</param>
    private H263Encoder(int width, int height, int quantizer, in H263EncoderOptions options)
        : this(width, height, quantizer, options.MotionMode, options.Clock, options.SampleAspectRatio, options.UseModifiedQuantization)
    {
        _intraPrediction = options.IntraPrediction;
        _alternativeInterCodes = options.UseAlternativeInterCodes;
        _advancedPrediction = options.AdvancedPrediction;
        _deblockingFilter = options.UseDeblockingFilter;
        _sliceOptions = options.Slices;
    }

    /// <summary>Creates an H.263 encoder with the requested optional prediction and coding modes.</summary>
    /// <param name="width">The visible luma width.</param>
    /// <param name="height">The visible luma height.</param>
    /// <param name="quantizer">The initial luma quantizer, from 1 to 31.</param>
    /// <param name="options">The picture header and coding options. Annex I, Annex K and Annex S require an extended motion mode.</param>
    /// <returns>The encoder for the requested sequence.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The picture dimensions, quantizer or coding options are invalid.</exception>
    /// <exception cref="ArgumentException">The optional coding mode requires extended picture headers.</exception>
    public static H263Encoder Create(int width, int height, int quantizer, in H263EncoderOptions options)
    {
        if (options.IntraPrediction is < H263IntraPrediction.Disabled or > H263IntraPrediction.FromLeft)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Invalid H.263 intra prediction mode.");
        }

        if (options.AdvancedPrediction is < H263AdvancedPredictionMode.Disabled or > H263AdvancedPredictionMode.BlockVectors)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Invalid H.263 advanced prediction mode.");
        }

        ValidateExtendedModes(options);
        ValidateSlices(options);
        return new(width, height, quantizer, options);
    }

    /// <summary>Appends one eight-bit 4:2:0 picture and advances the H.263 clock by one period.</summary>
    /// <param name="frame">The input picture. Only its sample planes are used.</param>
    /// <param name="forceIntraPicture">Whether to start a new independently decodable group. Extended modes can change size at that picture.</param>
    /// <param name="destination">Receives a complete byte-aligned picture on success. Discard any partial picture after an exception.</param>
    /// <param name="cancellationToken">Cancels encoding without advancing the reference picture or clock.</param>
    /// <returns>Whether the emitted picture is independently decodable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Encode(VideoFrame frame, bool forceIntraPicture, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(frame, forceIntraPicture, default, destination, cancellationToken);

    /// <summary>Appends one picture with a luma quantizer for each macroblock.</summary>
    /// <param name="frame">The input picture.</param>
    /// <param name="forceIntraPicture">Whether to start an independently decodable group.</param>
    /// <param name="macroblockQuantizers">Quantizers from 1 to 31 in row order, including partial edge macroblocks. Pass an empty span to use the picture quantizer.</param>
    /// <param name="destination">Receives the encoded picture. Discard partial data on failure.</param>
    /// <param name="cancellationToken">Cancels without advancing the reference or clock.</param>
    /// <returns>Whether the emitted picture is independently decodable.</returns>
    /// <exception cref="ArgumentException">The quantizers do not fit the picture or modified quantization is not enabled.</exception>
    public bool Encode(
        VideoFrame frame,
        bool forceIntraPicture,
        ReadOnlySpan<byte> macroblockQuantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(frame);
        cancellationToken.ThrowIfCancellationRequested();
        if (forceIntraPicture && _motionMode >= H263MotionMode.ExtendedBounded && (frame.Width != _format.Geometry.Width || frame.Height != _format.Geometry.Height))
        {
            EncodeSizeChange(frame, macroblockQuantizers, destination, cancellationToken);
            return true;
        }

        H263PictureWriter.ValidateFrame(frame, _format.Geometry.Width, _format.Geometry.Height, nameof(frame));
        ValidateMacroblockQuantizers(_format.Geometry, macroblockQuantizers);
        var prediction = forceIntraPicture ? null : _reference;
        if (macroblockQuantizers.IsEmpty && prediction is not null && H263PicturePlanes.MatchesVisible(frame, prediction, cancellationToken))
        {
            WriteMatchingPicture(_format, default, destination, cancellationToken);
        }
        else
        {
            WriteReconstructedPicture(frame, _format, prediction, default, macroblockQuantizers, destination, cancellationToken);
        }

        return prediction is null;
    }

    /// <summary>Writes an H.263+ predicted picture, implicitly resizing the previous reference if the input dimensions changed.</summary>
    /// <param name="frame">The input picture. Only its dimensions and sample planes are used.</param>
    /// <param name="destination">Receives a complete picture on success. Discard any partial picture after an exception.</param>
    /// <param name="cancellationToken">Cancels resampling or encoding without changing the reference or clock.</param>
    /// <exception cref="InvalidOperationException">The encoder does not have an extended-mode reference picture.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EncodeResampled(VideoFrame frame, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeWithResampling(frame, default, default, destination, cancellationToken);

    /// <summary>Writes an H.263+ predicted picture with an explicit Annex P reference warp.</summary>
    /// <param name="frame">The input picture. Only its dimensions and sample planes are used.</param>
    /// <param name="warp">The warping, coordinate precision and border fill parameters.</param>
    /// <param name="destination">Receives a complete picture on success. Discard any partial picture after an exception.</param>
    /// <param name="cancellationToken">Cancels resampling or encoding without changing the reference or clock.</param>
    /// <exception cref="ArgumentOutOfRangeException">A warp parameter is outside the Annex P range.</exception>
    /// <exception cref="InvalidOperationException">The encoder does not have an extended-mode reference picture.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EncodeResampled(VideoFrame frame, in H263ReferenceWarp warp, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeResampledWithQuantizers(frame, warp, default, destination, cancellationToken);

    /// <summary>Writes a predicted picture with implicit resizing and per-macroblock luma quantizers.</summary>
    /// <param name="frame">The input picture.</param>
    /// <param name="macroblockQuantizers">The quantizers from 1 to 31 in row order, or empty for the picture quantizer.</param>
    /// <param name="destination">Receives the encoded picture. Discard partial data on failure.</param>
    /// <param name="cancellationToken">Cancels without advancing the reference or clock.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EncodeResampledWithQuantizers(VideoFrame frame, ReadOnlySpan<byte> macroblockQuantizers, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeWithResampling(frame, default, macroblockQuantizers, destination, cancellationToken);

    /// <summary>Writes a predicted picture with an explicit warp and per-macroblock luma quantizers.</summary>
    /// <param name="frame">The input picture.</param>
    /// <param name="warp">The warping, coordinate precision and border fill parameters.</param>
    /// <param name="macroblockQuantizers">The quantizers from 1 to 31 in row order, or empty for the picture quantizer.</param>
    /// <param name="destination">Receives the encoded picture. Discard partial data on failure.</param>
    /// <param name="cancellationToken">Cancels without advancing the reference or clock.</param>
    public void EncodeResampledWithQuantizers(
        VideoFrame frame,
        in H263ReferenceWarp warp,
        ReadOnlySpan<byte> macroblockQuantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        H263ReferenceWarpHeader.Validate(warp);
        EncodeWithResampling(frame, new(true, warp), macroblockQuantizers, destination, cancellationToken);
    }

    /// <summary>Starts a new elementary sequence at clock zero without reallocating the picture buffers.</summary>
    public void Reset()
    {
        ReplaceReference(null);
        _temporalReference = 0;
        _previousSliceIdentity = default;
        _sliceFrameIdentifier = 0;
    }

    /// <summary>Checks coding modes that require an extended picture header.</summary>
    /// <param name="options">The requested encoder options.</param>
    /// <exception cref="ArgumentException">An enabled mode requires an extended picture header.</exception>
    private static void ValidateExtendedModes(in H263EncoderOptions options)
    {
        if (options.MotionMode >= H263MotionMode.ExtendedBounded)
        {
            return;
        }

        if (options.IntraPrediction != H263IntraPrediction.Disabled)
        {
            throw new ArgumentException("H.263 advanced intra coding requires an extended picture header.", nameof(options));
        }

        if (options.UseAlternativeInterCodes)
        {
            throw new ArgumentException("H.263 alternative inter codes require an extended picture header.", nameof(options));
        }

        if (options.UseDeblockingFilter)
        {
            throw new ArgumentException("H.263 deblocking requires an extended picture header.", nameof(options));
        }
    }

    /// <summary>Checks the slice size limits and their compatibility with the picture header.</summary>
    /// <param name="options">The user-selected coding options.</param>
    /// <exception cref="ArgumentException">A slice option is incompatible with the supplied mode or size limits.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A slice size limit is negative.</exception>
    private static void ValidateSlices(in H263EncoderOptions options)
    {
        var slices = options.Slices;
        ArgumentOutOfRangeException.ThrowIfNegative(slices.MacroblocksPerSlice, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(slices.ColumnsPerSlice, nameof(options));
        if (slices.MacroblocksPerSlice == 0 && slices != default)
        {
            throw new ArgumentException("Specify a positive maximum macroblock count to configure H.263 slices.", nameof(options));
        }

        if (slices.MacroblocksPerSlice != 0 && options.MotionMode < H263MotionMode.ExtendedBounded)
        {
            throw new ArgumentException("H.263 slices require an extended picture header.", nameof(options));
        }
    }

    /// <summary>Extends an input to complete macroblocks only when the encoder needs them.</summary>
    /// <param name="frame">The visible input picture.</param>
    /// <param name="geometry">The visible and coded picture geometry.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The picture ready to encode.</returns>
    private VideoFrame PrepareSource(VideoFrame frame, H263Format geometry, CancellationToken cancellationToken)
    {
        if (!geometry.RequiresCrop)
        {
            return frame;
        }

        var padded = (_paddedSources ??= new()).GetScratch(geometry);
        H263PicturePlanes.Pad(frame, padded, cancellationToken);
        return padded;
    }

    /// <summary>Starts a new geometry only after its intra picture has been written.</summary>
    /// <param name="frame">The first picture of the new size.</param>
    /// <param name="macroblockQuantizers">The luma quantizers in row order, or empty for the picture quantizer.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels while preparing and writing the picture.</param>
    private void EncodeSizeChange(VideoFrame frame, ReadOnlySpan<byte> macroblockQuantizers, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var format = H263CustomFormat.ForEncoding(frame.Width, frame.Height, _sampleAspectRatio, _motionMode);
        H263PictureWriter.ValidateFrame(frame, format.Geometry.Width, format.Geometry.Height, nameof(frame));
        ValidateMacroblockQuantizers(format.Geometry, macroblockQuantizers);
        WriteReconstructedPicture(frame, format, null, default, macroblockQuantizers, destination, cancellationToken);
    }

    /// <summary>Resamples a reference as required by an extended predicted picture.</summary>
    /// <param name="frame">The input picture.</param>
    /// <param name="warp">The optional signalled warp.</param>
    /// <param name="macroblockQuantizers">The luma quantizers in row order, or empty for the picture quantizer.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels resampling or encoding.</param>
    /// <exception cref="InvalidOperationException">There is no reference or the encoder uses a fixed header.</exception>
    private void EncodeWithResampling(
        VideoFrame frame,
        in H263WarpSignal warp,
        ReadOnlySpan<byte> macroblockQuantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(frame);
        cancellationToken.ThrowIfCancellationRequested();
        if (_reference is not { } reference || _motionMode < H263MotionMode.ExtendedBounded)
        {
            throw new InvalidOperationException("H.263 reference resampling needs a previous picture and an extended header.");
        }

        if (!warp.IsExplicit && frame.Width == _format.Geometry.Width && frame.Height == _format.Geometry.Height)
        {
            _ = Encode(frame, forceIntraPicture: false, macroblockQuantizers, destination, cancellationToken);
            return;
        }

        var format = H263CustomFormat.ForEncoding(frame.Width, frame.Height, _sampleAspectRatio, _motionMode);
        H263PictureWriter.ValidateFrame(frame, format.Geometry.Width, format.Geometry.Height, nameof(frame));
        ValidateMacroblockQuantizers(format.Geometry, macroblockQuantizers);
        WriteResampledPicture(frame, reference, format, warp, macroblockQuantizers, destination, cancellationToken);
    }

    /// <summary>Writes a predicted picture against its transformed reference.</summary>
    /// <param name="frame">The visible input picture.</param>
    /// <param name="reference">The previous reconstruction.</param>
    /// <param name="format">The new picture format.</param>
    /// <param name="warp">The optional signalled warp.</param>
    /// <param name="macroblockQuantizers">The luma quantizers in row order, or empty for the picture quantizer.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels resampling or encoding.</param>
    private void WriteResampledPicture(
        VideoFrame frame,
        VideoFrame reference,
        in H263SourceFormat format,
        in H263WarpSignal warp,
        ReadOnlySpan<byte> macroblockQuantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var geometry = format.Geometry;
        var resampled = _workingSurfaces.Rent(geometry.CodedWidth, geometry.CodedHeight, 0);
        try
        {
            H263ReferenceResampler.Resample(reference, _format.Geometry, resampled, geometry, warp.Parameters, (_temporalReference & 1) != 0, cancellationToken);
            if (macroblockQuantizers.IsEmpty && H263PicturePlanes.MatchesVisible(frame, resampled, cancellationToken))
            {
                WriteMatchingPicture(format, warp, destination, cancellationToken);

                // A skipped picture retains the transformed border as well as the visible samples.
                ReplaceReference(resampled);
                return;
            }

            WriteReconstructedPicture(frame, format, resampled, warp, macroblockQuantizers, destination, cancellationToken);
        }
        finally
        {
            if (_reference != resampled)
            {
                _workingSurfaces.Return(resampled);
            }
        }
    }

    /// <summary>Writes an exact prediction as skipped macroblocks.</summary>
    /// <param name="format">The picture format to signal.</param>
    /// <param name="warp">The optional signalled warp.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels before writing the picture.</param>
    private void WriteMatchingPicture(in H263SourceFormat format, in H263WarpSignal warp, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var time = new H263EncodeTime(_temporalReference, _clock);
        var coding = CreatePictureCoding(format, warp, predictive: true);
        H263PictureWriter.WriteSkipped(format, time, _quantizer, coding, destination, cancellationToken);
        AdvancePicture(format, time, coding, predictive: true);
    }

    /// <summary>Encodes and retains a reconstructed picture without exposing its private surface.</summary>
    /// <param name="frame">The visible input picture.</param>
    /// <param name="format">The format to signal.</param>
    /// <param name="prediction">The previous or resampled reference, or null for an intra picture.</param>
    /// <param name="warp">The explicit warp, if present.</param>
    /// <param name="macroblockQuantizers">The luma quantizers in row order, or empty for the picture quantizer.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels writing the picture.</param>
    private void WriteReconstructedPicture(
        VideoFrame frame,
        in H263SourceFormat format,
        VideoFrame? prediction,
        in H263WarpSignal warp,
        ReadOnlySpan<byte> macroblockQuantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var geometry = format.Geometry;
        var source = PrepareSource(frame, geometry, cancellationToken);
        var intraHistory = prediction is null && _intraPrediction != H263IntraPrediction.Disabled ? _intraHistory ??= new() : null;
        var reconstruction = _workingSurfaces.Rent(geometry.CodedWidth, geometry.CodedHeight, 0);
        var time = new H263EncodeTime(_temporalReference, _clock);
        var predictive = prediction is not null;
        var coding = CreatePictureCoding(format, warp, predictive);
        var picture = new H263PictureToEncode(source, reconstruction, prediction, format, time, _quantizer, coding) { IntraPrediction = _intraPrediction, IntraHistory = intraHistory };
        try
        {
            H263PictureWriter.Write(picture, macroblockQuantizers, destination, cancellationToken);
        }
        catch
        {
            _workingSurfaces.Return(reconstruction);
            throw;
        }

        ReplaceReference(reconstruction);
        AdvancePicture(format, time, coding, predictive);
    }

    /// <summary>Assembles the picture flags and changes the slice identifier only if a signalled field changes.</summary>
    /// <param name="format">The format and sample aspect ratio.</param>
    /// <param name="warp">The reference warp, if present.</param>
    /// <param name="predictive">Whether the picture uses a reference.</param>
    /// <returns>The signalled picture parameters.</returns>
    private H263PictureCoding CreatePictureCoding(in H263SourceFormat format, in H263WarpSignal warp, bool predictive)
    {
        const uint FrameIdentifierMask = 0b11;
        var motion = new H263PictureMotion(_motionMode, predictive && _motionMode >= H263MotionMode.ExtendedBounded && (_temporalReference & 1) != 0)
        {
            UsesAdvancedPrediction = predictive && _advancedPrediction != H263AdvancedPredictionMode.Disabled,
            UsesDeblockingFilter = _deblockingFilter,
        };
        var identifier = _sliceFrameIdentifier;
        if (_sliceOptions.MacroblocksPerSlice != 0 && _previousSliceIdentity != new H263SliceIdentity(format, motion, warp, predictive))
        {
            identifier = (identifier + 1) & FrameIdentifierMask;
        }

        return new(motion, warp, _modifiedQuantization)
        {
            UsesAdvancedIntra = _intraPrediction != H263IntraPrediction.Disabled,
            UsesAlternativeInterCodes = _alternativeInterCodes,
            UsesBlockVectors = _advancedPrediction == H263AdvancedPredictionMode.BlockVectors || (_deblockingFilter && _advancedPrediction == H263AdvancedPredictionMode.Disabled),
            Slices = _sliceOptions,
            SliceFrameIdentifier = identifier,
        };
    }

    /// <summary>Retains the signalled settings of a successfully written picture.</summary>
    /// <param name="format">The signalled source format.</param>
    /// <param name="time">The clock value of the completed picture.</param>
    /// <param name="coding">The signalled coding modes and frame identifier.</param>
    /// <param name="predictive">Whether the completed picture uses a reference.</param>
    private void AdvancePicture(in H263SourceFormat format, H263EncodeTime time, in H263PictureCoding coding, bool predictive)
    {
        _format = format;
        _temporalReference = time.NextReference;
        if (coding.Slices.MacroblocksPerSlice == 0)
        {
            return;
        }

        _previousSliceIdentity = new(format, coding.Motion, coding.Warp, predictive);
        _sliceFrameIdentifier = coding.SliceFrameIdentifier;
    }

    /// <summary>Checks a quantizer map before writing any picture data.</summary>
    /// <param name="geometry">The visible and coded picture size.</param>
    /// <param name="macroblockQuantizers">The luma quantizers to use.</param>
    /// <exception cref="ArgumentException">The mode, count, or quantizer values are invalid.</exception>
    private void ValidateMacroblockQuantizers(H263Format geometry, ReadOnlySpan<byte> macroblockQuantizers)
    {
        if (macroblockQuantizers.IsEmpty)
        {
            return;
        }

        if (!_modifiedQuantization || macroblockQuantizers.Length != geometry.Columns * geometry.Rows
            || macroblockQuantizers.ContainsAnyExceptInRange((byte)1, (byte)H263GroupHeader.MaximumQuantizer))
        {
            throw new ArgumentException("Use one quantizer from 1 to 31 per macroblock in modified quantization mode.", nameof(macroblockQuantizers));
        }
    }

    /// <summary>Returns the obsolete reference to the pool when a complete picture replaces it.</summary>
    /// <param name="next">The completed reference, or null at a sequence reset.</param>
    private void ReplaceReference(VideoFrame? next)
    {
        if (_reference is { } previous)
        {
            _workingSurfaces.Return(previous);
        }

        _reference = next;
    }
}
