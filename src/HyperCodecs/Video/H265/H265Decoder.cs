// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H265;

/// <summary>Decodes H.265 (HEVC) pictures.</summary>
[DebuggerDisplay("H265Decoder: {Width}x{Height}")]
public sealed class H265Decoder : VideoDecoder
{
    /// <summary>The message for a configuration record that ends early.</summary>
    private const string CutShort = "The H.265 configuration is cut short.";

    /// <summary>The offset in the configuration of the byte that holds the NAL length size.</summary>
    private const int LengthSizeAt = 21;

    /// <summary>The mask of the NAL length size minus 1.</summary>
    private const int LengthSizeMask = 3;

    /// <summary>The offset in the configuration of the number of arrays of parameter sets.</summary>
    private const int ArrayCountAt = 22;

    /// <summary>The offset in the configuration of the first array.</summary>
    private const int ArraysAt = 23;

    /// <summary>The bytes that start an array: its type and the number of units in it.</summary>
    private const int ArrayHeaderBytes = 3;

    /// <summary>The mask of the NAL unit type in the first byte of an array.</summary>
    private const int ArrayTypeMask = 0x3F;

    /// <summary>The bytes of the length of a NAL unit in an array.</summary>
    private const int UnitLengthBytes = 2;

    /// <summary>The threads kept for each thread the caller allows to run: pictures that wait for the pictures they refer to sleep, and the others take their place.</summary>
    private const int ThreadsPerToken = 2;

    /// <summary>The pictures the list of spare hardware pictures has room for to begin with: more than a stream keeps, so it does not grow while decoding.</summary>
    private const int SpareCapacity = 32;

    /// <summary>The parameter sets received so far.</summary>
    private readonly H265ParameterSets _sets = new();

    /// <summary>The bytes of the NAL length that start each NAL unit of a packet.</summary>
    private readonly int _lengthSize;

    /// <summary>The NAL units of the packet being decoded.</summary>
    private readonly List<NalRange> _networkAbstractionLayers = [];

    /// <summary>The work areas of inter prediction, shared by every picture.</summary>
    private readonly H265PredictionBuffers _prediction = new();

    /// <summary>The pictures made so far, which are decoded into again once the buffer no longer holds them.</summary>
    private readonly List<H265Picture> _pool = [];

    /// <summary>The hardware that reconstructs the pictures, or <see langword="null"/> when they are reconstructed here.</summary>
    private readonly IH265Hardware? _hardware;

    /// <summary>The slice segments of the picture being decoded, for the hardware.</summary>
    private readonly List<H265HardwareSlice> _hardwareSlices = [];

    /// <summary>The slice segments made for the hardware so far, kept between pictures so keeping a segment makes none.</summary>
    private readonly List<H265HardwareSlice> _hardwareSliceStore = [];

    /// <summary>The pictures that held a hardware surface that has been given back, to be used again once the buffer no longer holds them.</summary>
    private readonly List<H265Picture> _spareHardware = [with(SpareCapacity)];

    /// <summary>The NAL units of the slice segments of the picture being decoded, for the hardware.</summary>
    private readonly ArrayBufferWriter<byte> _hardwareBytes = new();

    /// <summary>The pictures that hold a hardware surface.</summary>
    private readonly List<H265Picture> _live = [];

    /// <summary>The decoded picture buffer.</summary>
    private readonly H265DecodedPictureBuffer _decodedPictureBuffer = new();

    /// <summary>Works out picture order counts.</summary>
    private readonly H265PictureOrderCountState _pictureOrderCount = new();

    /// <summary>The set of reference pictures of the picture being decoded.</summary>
    private readonly H265ReferencePictureSet _referenceSet = new();

    /// <summary>The slice context, made once and started again for each picture.</summary>
    private readonly H265SliceContext _contextStore;

    /// <summary>The header of the last independent slice segment, which dependent segments continue; valid when <see cref="_hasLastIndependent"/> is set.</summary>
    private readonly H265SliceHeader _lastIndependent = new();

    /// <summary>The header being read, which the decoder reads each segment's header into.</summary>
    private readonly H265SliceHeader _header = new();

    /// <summary>Makes a stand-in for a missing reference of the picture being started; made once so deriving the reference picture set allocates no delegate.</summary>
    private readonly Func<int, H265Picture> _makeMissing;

    /// <summary>The picture jobs that are done and free to be used again.</summary>
    private readonly Stack<H265PictureJob> _idleJobs = new();

    /// <summary>The jobs given to the worker threads and not yet waited for, oldest first.</summary>
    private readonly Queue<H265PictureJob> _inFlight = new();

    /// <summary>The frames that have left the decoded picture buffer, in output order, and wait for the pictures that fill them.</summary>
    private readonly List<VideoFrame> _ready = [];

    /// <summary>The payload of the NAL unit being decoded.</summary>
    private byte[] _rawByteSequencePayload = new byte[1_024];

    /// <summary>The slice context of the picture being decoded, or <see langword="null"/> between pictures.</summary>
    private H265SliceContext? _context;

    /// <summary>The threads that decode pictures, or <see langword="null"/> when pictures are decoded on the thread that reads their packets.</summary>
    private FrameWorkers<H265PictureJob, H265SliceContext>? _workers;

    /// <summary>The job for the picture being read, or <see langword="null"/> between pictures and when the hardware decodes.</summary>
    private H265PictureJob? _job;

    /// <summary>The parameter sets of the picture being started, for <see cref="_makeMissing"/>.</summary>
    private H265ParameterPair _startSets;

    /// <summary>Whether <see cref="_lastIndependent"/> holds a header.</summary>
    private bool _hasLastIndependent;

    /// <summary>The layout in use, with the parameter sets it was made from.</summary>
    private H265PictureLayout? _layout;

    /// <summary>The picture parameter set the layout was made from.</summary>
    private H265PictureParameterSet? _layoutPictureParameterSet;

    /// <summary>The sequence parameter set the layout was made from.</summary>
    private H265SequenceParameterSet? _layoutSequenceParameterSet;

    /// <summary>Whether the next IRAP picture starts a new coded video sequence, because the stream just started or an end of sequence came.</summary>
    private bool _expectNewSequence = true;

    /// <summary>Whether leading pictures that need pictures from before the last random access point are skipped.</summary>
    private bool _skipRandomAccessSkippedLeading;

    /// <summary>The time of the packet being decoded.</summary>
    private double _time;

    /// <summary>Initializes a new instance of the <see cref="H265Decoder"/> class.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="lengthSize">The bytes of the length in front of each NAL unit.</param>
    /// <param name="hardware">The hardware that reconstructs the pictures, or <see langword="null"/> to reconstruct them here.</param>
    private H265Decoder(int width, int height, int lengthSize, IH265Hardware? hardware)
        : base(width, height)
    {
        _lengthSize = lengthSize;
        _hardware = hardware;
        _contextStore = new(_prediction);
        _makeMissing = MakeMissingForStart;
    }

    /// <summary>Makes a decoder for an H.265 track.</summary>
    /// <param name="track">The track, whose configuration is the HEVC decoder configuration record.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="NotSupportedException">The stream uses a feature this decoder does not read.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static H265Decoder Create(MediaTrack track) => Make(track, null);

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        var data = packet.Data;
        if (!NetworkAbstractionLayerUnits.ListLengthPrefixed(data, _lengthSize, _networkAbstractionLayers))
        {
            throw new InvalidDataException("An H.265 packet is not valid.");
        }

        EnsureWorkers();
        _time = packet.Time;
        foreach (var networkAbstractionLayerUnit in _networkAbstractionLayers)
        {
            HandleNetworkAbstractionLayer(data.Slice(networkAbstractionLayerUnit.Offset, networkAbstractionLayerUnit.Length), _ready);
        }

        FinishPicture(_ready);
        Drain(output, false);
    }

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        FinishPicture(_ready);
        BumpAll(_ready);
        Drain(output, true);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        WaitForJobs();
        AbandonJob();
        _ready.Clear();
        _context = null;
        _hasLastIndependent = false;
        _hardwareSlices.Clear();
        _hardwareBytes.ResetWrittenCount();
        _decodedPictureBuffer.Clear();
        _pictureOrderCount.Reset();
        _expectNewSequence = true;
        _skipRandomAccessSkippedLeading = false;
    }

    /// <summary>Makes a decoder for an H.265 track that leaves the reconstruction of pictures to hardware.</summary>
    /// <param name="track">The track, whose configuration is the HEVC decoder configuration record.</param>
    /// <param name="hardware">The hardware.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="NotSupportedException">The stream uses a feature this decoder does not read.</exception>
    internal static H265Decoder CreateForHardware(MediaTrack track, IH265Hardware hardware)
    {
        ArgumentNullException.ThrowIfNull(hardware);
        return Make(track, hardware);
    }

    /// <summary>Reads the first sequence parameter set of a track's configuration record.</summary>
    /// <param name="track">The track, whose configuration is the HEVC decoder configuration record.</param>
    /// <returns>The set, or <see langword="null"/> when the configuration cannot be read.</returns>
    internal static H265SequenceParameterSet? ReadFirstSequenceParameterSet(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var data = track.Configuration.Span;
        if (data.Length < ArraysAt)
        {
            return null;
        }

        var sets = new H265ParameterSets();
        try
        {
            AddConfiguredSets(data, sets);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        return sets.FirstSequenceParameterSet();
    }

    /// <summary>Finds how many pictures a track's sequence lets come before another in decoding order and after it in output order.</summary>
    /// <param name="track">The track, whose configuration is the HEVC decoder configuration record.</param>
    /// <returns>The number of pictures, or -1 when the configuration cannot be read.</returns>
    internal static int ReorderDepth(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var data = track.Configuration.Span;
        if (data.Length < ArraysAt)
        {
            return -1;
        }

        var sets = new H265ParameterSets();
        try
        {
            AddConfiguredSets(data, sets);
        }
        catch (InvalidDataException)
        {
            return -1;
        }

        return sets.FirstSequenceParameterSet()?.Ordering.MaximumNumberReorder ?? -1;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        WaitForJobs();
        _workers?.Dispose();
    }

    /// <summary>Makes a decoder for an H.265 track.</summary>
    /// <param name="track">The track, whose configuration is the HEVC decoder configuration record.</param>
    /// <param name="hardware">The hardware that reconstructs the pictures, or <see langword="null"/>.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="NotSupportedException">The stream uses a feature this decoder does not read.</exception>
    private static H265Decoder Make(MediaTrack track, IH265Hardware? hardware)
    {
        ArgumentNullException.ThrowIfNull(track);
        var data = track.Configuration.Span;
        if (data.Length < ArraysAt)
        {
            throw new NotSupportedException("The H.265 track has no configuration record.");
        }

        var sets = new H265ParameterSets();
        try
        {
            AddConfiguredSets(data, sets);
        }
        catch (InvalidDataException exception)
        {
            throw new NotSupportedException("The H.265 configuration is damaged.", exception);
        }

        var sequenceParameterSet = sets.FirstSequenceParameterSet() ?? throw new NotSupportedException("The H.265 configuration has no sequence parameter set.");
        H265Support.Check(sequenceParameterSet);
        var shown = H265FrameConverter.ShownSize(sequenceParameterSet);
        var decoder = new H265Decoder(shown.Width, shown.Height, (data[LengthSizeAt] & LengthSizeMask) + 1, hardware);
        AddConfiguredSets(data, decoder._sets);
        return decoder;
    }

    /// <summary>Reads the parameter sets in a decoder configuration record.</summary>
    /// <param name="data">The record.</param>
    /// <param name="sets">Receives the sets.</param>
    /// <exception cref="InvalidDataException">The record is damaged.</exception>
    private static void AddConfiguredSets(ReadOnlySpan<byte> data, H265ParameterSets sets)
    {
        var position = ArraysAt;
        var arrays = data[ArrayCountAt];
        for (var index = 0; index < arrays; index++)
        {
            if (position + ArrayHeaderBytes > data.Length)
            {
                throw new InvalidDataException(CutShort);
            }

            var type = data[position] & ArrayTypeMask;
            var count = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 1)..]);
            position += ArrayHeaderBytes;
            for (var unit = 0; unit < count; unit++)
            {
                var length = ReadUnitLength(data, position);
                AddUnit(sets, type, data.Slice(position + UnitLengthBytes, length));
                position += UnitLengthBytes + length;
            }
        }
    }

    /// <summary>Reads the length of a NAL unit in a configuration array and checks that the unit fits.</summary>
    /// <param name="data">The record.</param>
    /// <param name="position">Where the length is.</param>
    /// <returns>The length.</returns>
    /// <exception cref="InvalidDataException">The unit does not fit.</exception>
    private static int ReadUnitLength(ReadOnlySpan<byte> data, int position)
    {
        if (position + UnitLengthBytes > data.Length)
        {
            throw new InvalidDataException(CutShort);
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
        if (position + UnitLengthBytes + length > data.Length)
        {
            throw new InvalidDataException(CutShort);
        }

        return length;
    }

    /// <summary>Adds a parameter set from a NAL unit.</summary>
    /// <param name="sets">Receives the set.</param>
    /// <param name="type">The NAL unit type.</param>
    /// <param name="networkAbstractionLayerUnit">The NAL unit including its header.</param>
    private static void AddUnit(H265ParameterSets sets, int type, ReadOnlySpan<byte> networkAbstractionLayerUnit)
    {
        if (type is not (H265NetworkAbstractionLayer.SequenceParameterSet or H265NetworkAbstractionLayer.PictureParameterSet))
        {
            return;
        }

        // Streams repeat their parameter sets before every key picture; a set that is already stored is not read again,
        // so the picture layout built from it is kept too.
        if (sets.IsStored(type == H265NetworkAbstractionLayer.SequenceParameterSet, networkAbstractionLayerUnit))
        {
            return;
        }

        var raw = networkAbstractionLayerUnit.ToArray();
        var buffer = new byte[networkAbstractionLayerUnit.Length];
        var length = NetworkAbstractionLayerUnits.Unescape(networkAbstractionLayerUnit, buffer, H265NetworkAbstractionLayer.HeaderBytes);
        if (type == H265NetworkAbstractionLayer.SequenceParameterSet)
        {
            sets.Add(H265SequenceParameterSetReader.Read(buffer.AsSpan(0, length)), raw);
        }
        else
        {
            sets.Add(H265PictureParameterSetReader.Read(buffer.AsSpan(0, length)), raw);
        }
    }

    /// <summary>Gives a job the slice segment just read, with its own copy of the reference lists built for it.</summary>
    /// <param name="job">The job of the picture.</param>
    /// <param name="rawByteSequencePayload">The payload of the segment's network abstraction layer unit.</param>
    /// <param name="header">The segment header.</param>
    /// <param name="context">The context, whose reference lists belong to this segment.</param>
    private static void AddSegment(H265PictureJob job, ReadOnlySpan<byte> rawByteSequencePayload, H265SliceHeader header, H265SliceContext context)
    {
        job.NextSlice().Fill(rawByteSequencePayload, header, context);
        foreach (var picture in context.ReferenceList0)
        {
            job.Use(picture);
        }

        foreach (var picture in context.ReferenceList1)
        {
            job.Use(picture);
        }
    }

    /// <summary>Handles one network abstraction layer unit of a packet.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit including its header.</param>
    /// <param name="output">Receives frames that become ready.</param>
    private void HandleNetworkAbstractionLayer(ReadOnlySpan<byte> networkAbstractionLayerUnit, List<VideoFrame> output)
    {
        if (networkAbstractionLayerUnit.Length <= H265NetworkAbstractionLayer.HeaderBytes || H265NetworkAbstractionLayer.LayerOf(networkAbstractionLayerUnit) != 0)
        {
            return;
        }

        var type = H265NetworkAbstractionLayer.TypeOf(networkAbstractionLayerUnit);
        if (type is H265NetworkAbstractionLayer.SequenceParameterSet or H265NetworkAbstractionLayer.PictureParameterSet)
        {
            FinishPicture(output);
            AddUnit(_sets, type, networkAbstractionLayerUnit);
        }
        else if (type is H265NetworkAbstractionLayer.EndOfSequence or H265NetworkAbstractionLayer.EndOfBitstream)
        {
            FinishPicture(output);
            _expectNewSequence = true;
        }
        else if (H265NetworkAbstractionLayer.IsSlice(type))
        {
            HandleSlice(networkAbstractionLayerUnit, type, output);
        }
    }

    /// <summary>Decodes one slice segment, starting a picture first when the segment begins one.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit including its header.</param>
    /// <param name="type">The NAL unit type.</param>
    /// <param name="output">Receives frames that become ready.</param>
    private void HandleSlice(ReadOnlySpan<byte> networkAbstractionLayerUnit, int type, List<VideoFrame> output)
    {
        if (_rawByteSequencePayload.Length < networkAbstractionLayerUnit.Length)
        {
            _rawByteSequencePayload = new byte[networkAbstractionLayerUnit.Length];
        }

        var length = NetworkAbstractionLayerUnits.Unescape(networkAbstractionLayerUnit, _rawByteSequencePayload, H265NetworkAbstractionLayer.HeaderBytes);
        var rawByteSequencePayload = _rawByteSequencePayload.AsSpan(0, length);
        if ((rawByteSequencePayload[0] & 0x80) != 0)
        {
            FinishPicture(output);
        }

        var header = _header;
        H265SliceHeaderReader.Read(rawByteSequencePayload, type, _sets, _hasLastIndependent ? _lastIndependent : null, header);
        if (header.Segment.First && !StartPicture(header, type, H265NetworkAbstractionLayer.TemporalIdentifierOf(networkAbstractionLayerUnit), output))
        {
            return;
        }

        if (_context is null)
        {
            return;
        }

        if (!header.Segment.Dependent)
        {
            _lastIndependent.CopyFrom(header);
            _hasLastIndependent = true;
        }

        _context.Header = header;
        H265ReferenceListBuilder.Build(_context, _referenceSet);
        _context.SliceIndex = _context.Picture.SliceReferenceCount - 1;
        if (_job is { } job)
        {
            AddSegment(job, rawByteSequencePayload, header, _context);
            return;
        }

        KeepForHardware(networkAbstractionLayerUnit, header, _context);
    }

    /// <summary>Keeps a slice segment, with the reference lists built for it, until the picture is complete and goes to the hardware.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit including its header.</param>
    /// <param name="header">The slice segment header.</param>
    /// <param name="context">The context, whose reference lists belong to this segment.</param>
    private void KeepForHardware(ReadOnlySpan<byte> networkAbstractionLayerUnit, H265SliceHeader header, H265SliceContext context)
    {
        var offset = _hardwareBytes.WrittenCount;
        _hardwareBytes.Write(networkAbstractionLayerUnit);
        while (_hardwareSliceStore.Count <= _hardwareSlices.Count)
        {
            _hardwareSliceStore.Add(new());
        }

        var kept = _hardwareSliceStore[_hardwareSlices.Count];
        kept.Fill(header, context.ReferenceList0, context.ReferenceList1, offset, networkAbstractionLayerUnit.Length);
        _hardwareSlices.Add(kept);
    }

    /// <summary>Gives the hardware the slices of the finished picture and keeps the frame it returns until the picture is output.</summary>
    /// <param name="hardware">The hardware that reconstructs the picture.</param>
    /// <param name="context">The context of the picture.</param>
    private void DecodeOnHardware(IH265Hardware hardware, H265SliceContext context)
    {
        var picture = context.Picture;
        var shown = H265FrameConverter.ShownSize(context.SequenceParameterSet);
        var frame = RentFrame(shown.Width, shown.Height, picture.Time);
        hardware.Decode(new(picture, context.SequenceParameterSet, context.PictureParameterSet, _referenceSet, _decodedPictureBuffer.Pictures, _hardwareSlices, _hardwareBytes.WrittenMemory), frame);
        picture.OutputFrame = frame;
        _hardwareSlices.Clear();
        _hardwareBytes.ResetWrittenCount();
    }

    /// <summary>Gives back the surface of every picture that is no longer a reference, because its frame was read when it was decoded.</summary>
    /// <param name="hardware">The hardware that owns the surfaces.</param>
    private void ReleaseSurfaces(IH265Hardware hardware)
    {
        for (var index = _live.Count - 1; index >= 0; index--)
        {
            if (_live[index].ReferenceState != H265Picture.Unused && _decodedPictureBuffer.Pictures.Contains(_live[index]))
            {
                continue;
            }

            hardware.ReturnSurface(_live[index].Surface);
            _spareHardware.Add(_live[index]);
            _live.RemoveAt(index);
        }
    }

    /// <summary>Starts a picture: works out its order count and reference pictures, and releases pictures from the buffer.</summary>
    /// <param name="header">The header of the picture's first slice segment.</param>
    /// <param name="type">The NAL unit type.</param>
    /// <param name="temporalIdentifier">The temporal sub-layer.</param>
    /// <param name="output">Receives frames that become ready.</param>
    /// <returns><see langword="false"/> when the picture is skipped.</returns>
    /// <exception cref="InvalidDataException">The slice names parameter sets that were not sent.</exception>
    private bool StartPicture(H265SliceHeader header, int type, int temporalIdentifier, List<VideoFrame> output)
    {
        var (sequenceParameterSet, pictureParameterSet) = _sets.Find(header.Segment.PictureParameterSetIdentifier);
        H265Support.Check(sequenceParameterSet);
        H265Support.Check(pictureParameterSet);
        var intraRandomAccessPoint = H265NetworkAbstractionLayer.IsIntraRandomAccessPoint(type);
        var noRandomAccessSkippedLeadingOutput = intraRandomAccessPoint
            && (H265NetworkAbstractionLayer.IsInstantaneousDecodingRefresh(type) || H265NetworkAbstractionLayer.IsBrokenLinkAccess(type) || _expectNewSequence);
        if (intraRandomAccessPoint)
        {
            _skipRandomAccessSkippedLeading = noRandomAccessSkippedLeadingOutput;
            _expectNewSequence = false;
        }

        _context = null;
        if (H265NetworkAbstractionLayer.IsRandomAccessSkippedLeading(type) && _skipRandomAccessSkippedLeading)
        {
            return false;
        }

        var pictureOrderCount = _pictureOrderCount.Compute(sequenceParameterSet, header, type, temporalIdentifier, noRandomAccessSkippedLeadingOutput);
        if (intraRandomAccessPoint && noRandomAccessSkippedLeadingOutput)
        {
            ReleasePrior(header, output);
        }

        _startSets = new(sequenceParameterSet, pictureParameterSet);
        H265ReferencePictureSetDerivation.Derive(
            _referenceSet,
            _decodedPictureBuffer,
            sequenceParameterSet,
            header,
            pictureOrderCount,
            H265NetworkAbstractionLayer.IsInstantaneousDecodingRefresh(type),
            _makeMissing);
        _decodedPictureBuffer.RemoveUnused();
        MakeRoom(sequenceParameterSet, output);
        BeginPicture(header, new(sequenceParameterSet, pictureParameterSet), pictureOrderCount);
        return true;
    }

    /// <summary>Makes the picture about to be decoded and the context to decode it in.</summary>
    /// <param name="header">The header of the picture's first slice segment.</param>
    /// <param name="sets">The parameter sets the picture uses.</param>
    /// <param name="pictureOrderCount">The picture order count.</param>
    private void BeginPicture(H265SliceHeader header, H265ParameterPair sets, int pictureOrderCount)
    {
        var (sequenceParameterSet, pictureParameterSet) = sets;
        var layout = LayoutFor(sequenceParameterSet, pictureParameterSet);
        var hardware = _hardware;
        var picture = hardware is null ? RentPicture(sequenceParameterSet, layout) : NewHardwarePicture(hardware, sequenceParameterSet);
        picture.PictureOrderCount = pictureOrderCount;
        picture.Time = _time;
        picture.SequenceParameterSet = sequenceParameterSet;
        picture.NeededForOutput = header.PictureOutput;
        _contextStore.Begin(sequenceParameterSet, pictureParameterSet, layout, picture);
        _context = _contextStore;
        if (hardware is not null)
        {
            return;
        }

        var shown = H265FrameConverter.ShownSize(sequenceParameterSet);
        var frame = picture.NeededForOutput ? RentFrame(shown.Width, shown.Height, picture.Time) : null;
        var job = _idleJobs.Count > 0 ? _idleJobs.Pop() : new();
        job.Begin(picture, new(sequenceParameterSet, pictureParameterSet, layout), frame);
        _job = job;
    }

    /// <summary>Makes the number of worker threads match <see cref="VideoDecoder.MaximumThreads"/>, waiting for the pictures under way when it changes.</summary>
    private void EnsureWorkers()
    {
        var wanted = _hardware is null && MaximumThreads > 1 ? MaximumThreads * ThreadsPerToken : 0;
        if (wanted == (_workers?.Count ?? 0))
        {
            return;
        }

        WaitForJobs();
        _workers?.Dispose();
        _workers = wanted > 0 ? CreateWorkers() : null;
    }

    /// <summary>Starts the threads that decode pictures, and the tokens that let as many of them run as <see cref="VideoDecoder.MaximumThreads"/> allows.</summary>
    /// <returns>The threads.</returns>
    private FrameWorkers<H265PictureJob, H265SliceContext> CreateWorkers()
    {
        var tokens = new WorkTokens(MaximumThreads);
        return new(MaximumThreads * ThreadsPerToken, tokens, () => new(new(), tokens), H265PictureRunner.Run, "HyperCodecs frame worker");
    }

    /// <summary>Waits for every picture under way, without reporting a failure: a picture that failed reports it when its frame is taken.</summary>
    private void WaitForJobs()
    {
        while (_inFlight.Count > 0)
        {
            Retire(_inFlight.Dequeue());
        }
    }

    /// <summary>Waits for a job that has left the queue of jobs under way, and keeps it for use again once its frame has been given out.</summary>
    /// <param name="job">The job.</param>
    private void Retire(H265PictureJob job)
    {
        job.WaitQuietly();
        if (job.Unqueue())
        {
            _idleJobs.Push(job);
        }
    }

    /// <summary>Gives up the picture being read, because reading it failed.</summary>
    private void AbandonJob()
    {
        if (_job is not { } job)
        {
            return;
        }

        _job = null;
        job.Picture.AbortDecoding();
        job.Finish();
        _idleJobs.Push(job);
    }

    /// <summary>Runs the job of the picture just read on a worker thread, or here when the decoder uses one thread.</summary>
    /// <param name="job">The job, with all the slice segments of the picture.</param>
    private void Dispatch(H265PictureJob job)
    {
        var frame = job.Frame;
        if (_workers is { } workers)
        {
            while (_inFlight.Count > 0 && (_inFlight.Count >= workers.Count || _inFlight.Peek().IsDone))
            {
                Retire(_inFlight.Dequeue());
            }

            job.Queue(frame is not null);
            if (frame is not null)
            {
                frame.Pending = job;
            }

            _inFlight.Enqueue(job);
            workers.Submit(job);
            return;
        }

        H265PictureRunner.Run(job, _contextStore);
        job.Wait();
        _idleJobs.Push(job);
    }

    /// <summary>Moves the frames that are complete from the list of released frames to the output, in order.</summary>
    /// <param name="output">Receives the frames.</param>
    /// <param name="force">Whether to wait for the frames that are not complete yet.</param>
    private void Drain(List<VideoFrame> output, bool force)
    {
        var taken = 0;
        try
        {
            while (taken < _ready.Count)
            {
                var frame = _ready[taken];
                if (frame.Pending is H265PictureJob job)
                {
                    if (!force && !job.IsDone)
                    {
                        break;
                    }

                    frame.Pending = null;
                    taken++;
                    var keep = job.Settle();
                    job.Wait();
                    if (keep)
                    {
                        _idleJobs.Push(job);
                    }
                }
                else
                {
                    taken++;
                }

                output.Add(frame);
            }
        }
        finally
        {
            _ready.RemoveRange(0, taken);
        }
    }

    /// <summary>Finds a picture to decode into: one the buffer no longer holds, made like new, or a new one when every kept picture is still in the buffer.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="layout">The layout of the picture.</param>
    /// <returns>The picture.</returns>
    private H265Picture RentPicture(H265SequenceParameterSet sequenceParameterSet, H265PictureLayout layout)
    {
        for (var index = _pool.Count - 1; index >= 0; index--)
        {
            if (!_pool[index].Fits(sequenceParameterSet, layout))
            {
                _pool.RemoveAt(index);
            }
        }

        foreach (var candidate in _pool)
        {
            if (_decodedPictureBuffer.Pictures.Contains(candidate) || !candidate.IsIdle())
            {
                continue;
            }

            candidate.Recycle();
            return candidate;
        }

        var created = new H265Picture(sequenceParameterSet, layout);
        _pool.Add(created);
        return created;
    }

    /// <summary>Makes a picture whose samples live in a hardware surface, first giving back the surfaces nothing refers to any more.</summary>
    /// <param name="hardware">The hardware that owns the surfaces.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The picture.</returns>
    private H265Picture NewHardwarePicture(IH265Hardware hardware, H265SequenceParameterSet sequenceParameterSet)
    {
        ReleaseSurfaces(hardware);
        return CreateHardwarePicture(hardware, sequenceParameterSet);
    }

    /// <summary>Takes a picture that gave its surface back and that the buffer no longer holds, made like new.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The picture, or <see langword="null"/> when there is none of the right size.</returns>
    private H265Picture? TakeSpareHardware(H265SequenceParameterSet sequenceParameterSet)
    {
        for (var index = _spareHardware.Count - 1; index >= 0; index--)
        {
            var candidate = _spareHardware[index];
            if (candidate.Width != sequenceParameterSet.Width || candidate.Height != sequenceParameterSet.Height)
            {
                _spareHardware.RemoveAt(index);
                continue;
            }

            if (_decodedPictureBuffer.Pictures.Contains(candidate))
            {
                continue;
            }

            _spareHardware.RemoveAt(index);
            candidate.Recycle();
            candidate.IsKept = false;
            candidate.OutputFrame = null;
            return candidate;
        }

        return null;
    }

    /// <summary>Makes a picture whose samples live in a hardware surface.</summary>
    /// <param name="hardware">The hardware that owns the surfaces.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The picture.</returns>
    private H265Picture CreateHardwarePicture(IH265Hardware hardware, H265SequenceParameterSet sequenceParameterSet)
    {
        var picture = TakeSpareHardware(sequenceParameterSet) ?? new H265Picture(sequenceParameterSet);
        picture.Surface = hardware.RentSurface();
        _live.Add(picture);
        return picture;
    }

    /// <summary>Handles the pictures still in the buffer when a new coded video sequence starts.</summary>
    /// <param name="header">The header of the first slice segment of the new sequence.</param>
    /// <param name="output">Receives frames that become ready.</param>
    private void ReleasePrior(H265SliceHeader header, List<VideoFrame> output)
    {
        if (!header.Segment.NoOutputOfPriorPictures)
        {
            BumpAll(output);
        }

        _decodedPictureBuffer.Clear();
    }

    /// <summary>Makes room in the buffer by outputting pictures, as the bumping process requires before a picture is decoded (C.5.2.2).</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="output">Receives frames that become ready.</param>
    private void MakeRoom(H265SequenceParameterSet sequenceParameterSet, List<VideoFrame> output)
    {
        var ordering = sequenceParameterSet.Ordering;
        while (_decodedPictureBuffer.MustBump(ordering))
        {
            BumpOne(output);
            _decodedPictureBuffer.RemoveUnused();
        }
    }

    /// <summary>Outputs the picture that comes first in output order.</summary>
    /// <param name="output">Receives the frame.</param>
    private void BumpOne(List<VideoFrame> output)
    {
        if (_decodedPictureBuffer.TakeNextFrame() is { } frame)
        {
            output.Add(frame);
        }
    }

    /// <summary>Outputs every waiting picture in output order.</summary>
    /// <param name="output">Receives the frames.</param>
    private void BumpAll(List<VideoFrame> output)
    {
        while (_decodedPictureBuffer.CountWaiting() > 0)
        {
            BumpOne(output);
        }
    }

    /// <summary>Finishes the picture being decoded: filters it, stores it and outputs pictures that are due.</summary>
    /// <param name="output">Receives frames that become ready.</param>
    private void FinishPicture(List<VideoFrame> output)
    {
        var context = _context;
        if (context is null)
        {
            return;
        }

        _context = null;
        var picture = context.Picture;
        if (_job is { } job)
        {
            _job = null;
            picture.OutputFrame = job.Frame;
            Dispatch(job);
        }
        else if (_hardware is { } hardware)
        {
            DecodeOnHardware(hardware, context);
        }

        picture.ReferenceState = 1;
        picture.LatencyCount = 0;
        if (picture.NeededForOutput)
        {
            _decodedPictureBuffer.AgeFollowing(picture.PictureOrderCount);
        }

        _decodedPictureBuffer.Pictures.Add(picture);
        var ordering = context.SequenceParameterSet.Ordering;
        while (_decodedPictureBuffer.CountWaiting() > ordering.MaximumNumberReorder || _decodedPictureBuffer.LatencyExceeded(ordering))
        {
            BumpOne(output);
        }
    }

    /// <summary>Gets the picture layout for a pair of parameter sets, reusing the last one when the sets are the same.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The layout.</returns>
    private H265PictureLayout LayoutFor(H265SequenceParameterSet sequenceParameterSet, H265PictureParameterSet pictureParameterSet)
    {
        if (_layout is null || !ReferenceEquals(_layoutPictureParameterSet, pictureParameterSet) || !ReferenceEquals(_layoutSequenceParameterSet, sequenceParameterSet))
        {
            _layout = new(sequenceParameterSet, pictureParameterSet);
            _layoutPictureParameterSet = pictureParameterSet;
            _layoutSequenceParameterSet = sequenceParameterSet;
        }

        return _layout;
    }

    /// <summary>Makes a stand-in for a reference picture of the picture being started that the stream did not provide.</summary>
    /// <param name="pictureOrderCount">The picture order count of the missing picture.</param>
    /// <returns>The picture.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private H265Picture MakeMissingForStart(int pictureOrderCount) => MakeMissing(_startSets.SequenceParameterSet, _startSets.PictureParameterSet, pictureOrderCount);

    /// <summary>Makes a mid-grey stand-in for a reference picture the stream did not provide.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="pictureOrderCount">The picture order count of the missing picture.</param>
    /// <returns>The picture.</returns>
    private H265Picture MakeMissing(H265SequenceParameterSet sequenceParameterSet, H265PictureParameterSet pictureParameterSet, int pictureOrderCount)
    {
        if (_hardware is { } hardware)
        {
            var stand = CreateHardwarePicture(hardware, sequenceParameterSet);
            stand.PictureOrderCount = pictureOrderCount;
            stand.SequenceParameterSet = sequenceParameterSet;
            stand.ReferenceState = 1;
            stand.IsGenerated = true;
            return stand;
        }

        var picture = new H265Picture(sequenceParameterSet, LayoutFor(sequenceParameterSet, pictureParameterSet))
        {
            PictureOrderCount = pictureOrderCount,
            SequenceParameterSet = sequenceParameterSet,
            ReferenceState = 1,
            IsGenerated = true,
        };
        Array.Fill(picture.Luma, (ushort)(1 << (sequenceParameterSet.BitDepthLuma - 1)));
        Array.Fill(picture.ChromaBlue, (ushort)(1 << (sequenceParameterSet.BitDepthChroma - 1)));
        Array.Fill(picture.ChromaRed, (ushort)(1 << (sequenceParameterSet.BitDepthChroma - 1)));
        picture.FinishDecoding();
        return picture;
    }
}
