// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;

namespace HyperCodecs.H264;

/// <summary>Decodes H.264 pictures. This version reads intra coded pictures; inter prediction follows.</summary>
[DebuggerDisplay("H264Decoder: {Width}x{Height}")]
public sealed class H264Decoder : VideoDecoder
{
    /// <summary>The offset in the configuration of the byte that holds the NAL length size.</summary>
    private const int LengthSizeAt = 4;

    /// <summary>The mask of the NAL length size minus 1.</summary>
    private const int LengthSizeMask = 3;

    /// <summary>The offset in the configuration of the byte that holds the number of sequence parameter sets.</summary>
    private const int SequenceParameterSetCountAt = 5;

    /// <summary>The mask of the number of sequence parameter sets.</summary>
    private const int SequenceParameterSetCountMask = 0x1F;

    /// <summary>The first byte of the parameter sets in the configuration.</summary>
    private const int SetsAt = 6;

    /// <summary>The bytes of the length of a parameter set in the configuration.</summary>
    private const int SetLengthBytes = 2;

    /// <summary>The length size that marks packets written as a byte stream with start codes, as <see cref="NetworkAbstractionLayerUnits.List"/> takes it.</summary>
    private const int ByteStreamLengthSize = 0;

    /// <summary>The threads kept for each thread the caller allows to run: pictures that wait for the pictures they refer to sleep, and the others take their place.</summary>
    private const int ThreadsPerToken = 2;

    /// <summary>The parameter sets received so far.</summary>
    private readonly H264ParameterSets _sets = new();

    /// <summary>The bytes of the NAL length that start each NAL unit of a packet.</summary>
    private readonly int _lengthSize;

    /// <summary>The NAL units of the packet being decoded.</summary>
    private readonly List<NalRange> _networkAbstractionLayerUnits = [];

    /// <summary>The pictures made so far, which are decoded into again once no later picture can refer to them.</summary>
    private readonly List<H264Picture> _pool = [];

    /// <summary>The working memory every slice uses when the decoder runs a picture on the thread that reads its packet, kept so slices do not allocate it.</summary>
    private readonly H264SliceWork _work = new();

    /// <summary>The picture jobs that are done and free to be used again.</summary>
    private readonly Stack<H264PictureJob> _idleJobs = new();

    /// <summary>The jobs given to the worker threads and not yet waited for, oldest first.</summary>
    private readonly Queue<H264PictureJob> _inFlight = new();

    /// <summary>The frames that have left the reordering queue, in output order, and wait for the pictures that fill them.</summary>
    private readonly List<VideoFrame> _ready = [];

    /// <summary>The frames kept as references for inter prediction.</summary>
    private readonly H264DecodedPictureBuffer _decodedPictureBuffer = new();

    /// <summary>Works out the picture order count of each frame.</summary>
    private readonly H264PictureOrderCountState _pictureOrderCount = new();

    /// <summary>Holds decoded frames until they can be output in order.</summary>
    private readonly H264OutputQueue _queue = new();

    /// <summary>The header of the first slice of the picture being decoded, which is valid when <see cref="_hasFirstHeader"/> is set.</summary>
    private readonly H264SliceHeader _firstHeader = new();

    /// <summary>The header being read, which the decoder reads each slice's header into.</summary>
    private readonly H264SliceHeader _header = new();

    /// <summary>The header read to find which decoder a packet needs.</summary>
    private readonly H264SliceHeader _probeHeader = new();

    /// <summary>The payload of the NAL unit being decoded.</summary>
    private byte[] _rawByteSequencePayload = new byte[1_024];

    /// <summary>The threads that decode pictures, or <see langword="null"/> when pictures are decoded on the thread that reads their packets.</summary>
    private FrameWorkers<H264PictureJob, H264SliceWork>? _workers;

    /// <summary>The job for the picture being read, or <see langword="null"/> between pictures.</summary>
    private H264PictureJob? _job;

    /// <summary>When the picture being read is shown, in seconds.</summary>
    private double _time;

    /// <summary>Whether <see cref="_firstHeader"/> holds the header of the picture being read.</summary>
    private bool _hasFirstHeader;

    /// <summary>The level scale factors of the picture parameter set last used.</summary>
    private H264LevelScale? _scale;

    /// <summary>The scaling lists the cached level scale factors were made from.</summary>
    private H264ScalingLists? _scaleSource;

    /// <summary>The decoder for the streams the fast decoder cannot read, made when the first such stream arrives.</summary>
    private H264FullDecoder? _full;

    /// <summary>Whether the full decoder is the one decoding the stream.</summary>
    private bool _usingFull;

    /// <summary>The number of slices decoded in the picture.</summary>
    private int _slices;

    /// <summary>The number of pictures started so far, which gives each its identity.</summary>
    private int _pictureCount;

    /// <summary>Initializes a new instance of the <see cref="H264Decoder"/> class.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="lengthSize">The bytes of the length in front of each NAL unit.</param>
    private H264Decoder(int width, int height, int lengthSize)
        : base(width, height)
    {
        _lengthSize = lengthSize;
    }

    /// <summary>Makes a decoder for an H.264 track.</summary>
    /// <param name="track">
    /// The track, whose configuration is the AVC decoder configuration record, or the parameter sets written as a byte stream with start
    /// codes, as MPEG transport streams and AVI files carry them. With a byte stream configuration, packets carry start codes too.
    /// </param>
    /// <returns>The decoder.</returns>
    /// <exception cref="NotSupportedException">The stream uses a feature this decoder does not read.</exception>
    public static H264Decoder Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var data = track.Configuration.Span;
        if (!HasSets(data))
        {
            throw new NotSupportedException("The H.264 track has no configuration record.");
        }

        var sets = new H264ParameterSets();
        try
        {
            AddConfiguredSets(data, sets);
        }
        catch (InvalidDataException exception)
        {
            throw new NotSupportedException("The H.264 configuration is damaged.", exception);
        }

        var sequenceParameterSet = sets.FirstSequenceParameterSet() ?? throw new NotSupportedException("The H.264 configuration has no sequence parameter set.");
        var (width, height) = VisibleSize(sequenceParameterSet);
        var decoder = new H264Decoder(width, height, LengthSizeOf(data));
        AddConfiguredSets(data, decoder._sets);
        return decoder;
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        var data = packet.Data;
        if (!NetworkAbstractionLayerUnits.List(data, _lengthSize, _networkAbstractionLayerUnits))
        {
            throw new InvalidDataException("An H.264 packet is not valid.");
        }

        if (SelectEngine(data, output))
        {
            RequiredState.Value(_full).Decode(data, packet.Time, output);
            return;
        }

        EnsureWorkers();
        _job = null;
        _slices = 0;
        _time = packet.Time;
        H264SequenceParameterSet? sequenceParameterSet = null;
        try
        {
            foreach (var networkAbstractionLayerUnit in _networkAbstractionLayerUnits)
            {
                sequenceParameterSet = HandleNetworkAbstractionLayer(data.Slice(networkAbstractionLayerUnit.Offset, networkAbstractionLayerUnit.Length)) ?? sequenceParameterSet;
            }
        }
        catch
        {
            AbandonJob();
            throw;
        }

        if (_job is { } job && sequenceParameterSet is not null && _hasFirstHeader)
        {
            _job = null;
            Dispatch(job, sequenceParameterSet, _firstHeader);
        }

        _job = null;
        _hasFirstHeader = false;
        Drain(output, false);
    }

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_usingFull)
        {
            RequiredState.Value(_full).Flush(output);
            return;
        }

        _queue.Flush(_ready);
        Drain(output, true);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _full?.Reset();
        WaitForJobs();
        _queue.Clear();
        _ready.Clear();
        _pictureOrderCount.Reset();
        AbandonJob();
        _hasFirstHeader = false;
        _decodedPictureBuffer.Clear();
    }

    /// <summary>Reads the parameter sets of a track's configuration record.</summary>
    /// <param name="track">The track, whose configuration is the AVC decoder configuration record.</param>
    /// <param name="lengthSize">Receives the bytes of the length in front of each NAL unit, or 0 when packets carry start codes.</param>
    /// <returns>The sets, or <see langword="null"/> when the configuration cannot be read.</returns>
    internal static H264ParameterSets? ReadSets(MediaTrack track, out int lengthSize)
    {
        ArgumentNullException.ThrowIfNull(track);
        return ReadSets(track.Configuration.Span, out lengthSize);
    }

    /// <summary>Reads the parameter sets of an AVC decoder configuration record.</summary>
    /// <param name="data">The record.</param>
    /// <param name="lengthSize">Receives the bytes of the length in front of each NAL unit, or 0 when packets carry start codes.</param>
    /// <returns>The sets, or <see langword="null"/> when the record cannot be read.</returns>
    internal static H264ParameterSets? ReadSets(ReadOnlySpan<byte> data, out int lengthSize)
    {
        lengthSize = 0;
        if (!HasSets(data))
        {
            return null;
        }

        var sets = new H264ParameterSets();
        try
        {
            AddConfiguredSets(data, sets);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        lengthSize = LengthSizeOf(data);
        return sets;
    }

    /// <summary>Finds the visible picture size that a configuration record's first sequence parameter set describes.</summary>
    /// <param name="configuration">The AVC decoder configuration record.</param>
    /// <returns>The size, or <see langword="null"/> when the configuration cannot be read or has no sequence parameter set.</returns>
    internal static ImageSize? ConfiguredSize(ReadOnlySpan<byte> configuration) =>
        ReadSets(configuration, out _)?.FirstSequenceParameterSet() is { } sequenceParameterSet ? VisibleSize(sequenceParameterSet) : null;

    /// <summary>Finds the picture size after the sequence parameter set's frame cropping.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The visible width and height.</returns>
    internal static ImageSize VisibleSize(H264SequenceParameterSet sequenceParameterSet) => new(
        (sequenceParameterSet.WidthInMacroblocks * H264Picture.LumaSize) - (sequenceParameterSet.CropUnitX * (sequenceParameterSet.Crop.Left + sequenceParameterSet.Crop.Right)),
        (sequenceParameterSet.HeightInMacroblocks * H264Picture.LumaSize) - (sequenceParameterSet.CropUnitY * (sequenceParameterSet.Crop.Top + sequenceParameterSet.Crop.Bottom)));

    /// <summary>Finds how many pictures a track's sequence lets come before another in decoding order and after it in output order.</summary>
    /// <param name="track">The track, whose configuration is the AVC decoder configuration record.</param>
    /// <returns>The number of pictures, or -1 when the configuration cannot be read.</returns>
    internal static int ReorderDepth(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var data = track.Configuration.Span;
        if (!HasSets(data))
        {
            return -1;
        }

        var sets = new H264ParameterSets();
        try
        {
            AddConfiguredSets(data, sets);
        }
        catch (InvalidDataException)
        {
            return -1;
        }

        var sequenceParameterSet = sets.FirstSequenceParameterSet();
        if (sequenceParameterSet is null)
        {
            return -1;
        }

        return sequenceParameterSet.MaxNumberReorderFrames >= 0 ? sequenceParameterSet.MaxNumberReorderFrames : sequenceParameterSet.DecodedPictureBufferFrames;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // The class has no finalizer, so this only runs from Dispose().
        WaitForJobs();
        _workers?.Dispose();
    }

    /// <summary>Adds the parameter sets of a decoder configuration record.</summary>
    /// <param name="data">The record.</param>
    /// <param name="sets">Receives the sets.</param>
    /// <exception cref="InvalidDataException">A set is damaged or the record is cut short.</exception>
    private static void AddConfiguredSets(ReadOnlySpan<byte> data, H264ParameterSets sets)
    {
        if (IsByteStream(data))
        {
            AddByteStreamSets(data, sets);
            return;
        }

        var position = SetsAt;
        var sequenceParameterSetCount = data[SequenceParameterSetCountAt] & SequenceParameterSetCountMask;
        for (var index = 0; index < sequenceParameterSetCount; index++)
        {
            var set = NextSet(data, ref position);
            sets.AddSequenceParameterSet(Unescape(set));
        }

        if (position >= data.Length)
        {
            return;
        }

        var pictureParameterSetCount = data[position];
        position++;
        for (var index = 0; index < pictureParameterSetCount; index++)
        {
            var set = NextSet(data, ref position);
            sets.AddPictureParameterSet(Unescape(set));
        }
    }

    /// <summary>Adds the sequence and picture parameter sets of a configuration written as a byte stream with start codes.</summary>
    /// <param name="data">The configuration.</param>
    /// <param name="sets">Receives the sets.</param>
    /// <exception cref="InvalidDataException">A set is damaged.</exception>
    private static void AddByteStreamSets(ReadOnlySpan<byte> data, H264ParameterSets sets)
    {
        var position = 0;
        while (NetworkAbstractionLayerUnits.TryNextInByteStream(data, ref position, out var unit))
        {
            var networkAbstractionLayerUnit = data.Slice(unit.Offset, unit.Length);
            var type = H264NetworkAbstractionLayer.TypeOf(networkAbstractionLayerUnit[0]);
            if (type == H264NetworkAbstractionLayer.SequenceParameterSet)
            {
                sets.AddSequenceParameterSet(Unescape(networkAbstractionLayerUnit));
            }
            else if (type == H264NetworkAbstractionLayer.PictureParameterSet)
            {
                sets.AddPictureParameterSet(Unescape(networkAbstractionLayerUnit));
            }
        }
    }

    /// <summary>
    /// Checks whether a configuration is written as a byte stream with start codes, which begins with a zero byte, rather than as a
    /// decoder configuration record, which begins with its version.
    /// </summary>
    /// <param name="data">The configuration.</param>
    /// <returns>Whether the configuration is a byte stream.</returns>
    private static bool IsByteStream(ReadOnlySpan<byte> data) => !data.IsEmpty && data[0] == 0;

    /// <summary>Checks whether a configuration is long enough to hold parameter sets.</summary>
    /// <param name="data">The configuration.</param>
    /// <returns>Whether it is a byte stream, or a record at least as long as its fixed fields.</returns>
    private static bool HasSets(ReadOnlySpan<byte> data) => IsByteStream(data) || data.Length >= SetsAt;

    /// <summary>Gets the bytes of the length in front of each NAL unit of a packet.</summary>
    /// <param name="data">The configuration.</param>
    /// <returns>The length size, or <see cref="ByteStreamLengthSize"/> when packets carry start codes instead.</returns>
    private static int LengthSizeOf(ReadOnlySpan<byte> data) => IsByteStream(data) ? ByteStreamLengthSize : (data[LengthSizeAt] & LengthSizeMask) + 1;

    /// <summary>Reads one length-prefixed parameter set from a configuration record.</summary>
    /// <param name="data">The record.</param>
    /// <param name="position">The position of the length, which moves past the set.</param>
    /// <returns>The set's NAL unit.</returns>
    /// <exception cref="InvalidDataException">The record is cut short.</exception>
    private static ReadOnlySpan<byte> NextSet(ReadOnlySpan<byte> data, ref int position)
    {
        if (position + SetLengthBytes > data.Length)
        {
            throw new InvalidDataException("The H.264 configuration is cut short.");
        }

        var length = (data[position] << 8) | data[position + 1];
        position += SetLengthBytes;
        if (position + length > data.Length)
        {
            throw new InvalidDataException("The H.264 configuration is cut short.");
        }

        var set = data.Slice(position, length);
        position += length;
        return set;
    }

    /// <summary>Gets the payload of a NAL unit without its header or emulation prevention bytes.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit.</param>
    /// <returns>The payload.</returns>
    private static byte[] Unescape(ReadOnlySpan<byte> networkAbstractionLayerUnit)
    {
        var buffer = new byte[networkAbstractionLayerUnit.Length];
        var length = NetworkAbstractionLayerUnits.Unescape(networkAbstractionLayerUnit, buffer, 1);
        return buffer.AsSpan(0, length).ToArray();
    }

    /// <summary>Picks the decoder a packet needs, giving out what the other one holds when the stream switches.</summary>
    /// <param name="data">The packet.</param>
    /// <param name="output">Receives the pictures the decoder that is left holds.</param>
    /// <returns>Whether the full decoder decodes the packet.</returns>
    private bool SelectEngine(ReadOnlySpan<byte> data, List<VideoFrame> output)
    {
        var wantFull = _usingFull;
        foreach (var range in _networkAbstractionLayerUnits)
        {
            var unit = data.Slice(range.Offset, range.Length);
            var type = H264NetworkAbstractionLayer.TypeOf(unit[0]);
            if (type == H264NetworkAbstractionLayer.SequenceParameterSet)
            {
                _sets.AddSequenceParameterSet(UnescapeIntoScratch(unit));
            }
            else if (type == H264NetworkAbstractionLayer.PictureParameterSet)
            {
                _sets.AddPictureParameterSet(UnescapeIntoScratch(unit));
            }
            else if (type is H264NetworkAbstractionLayer.Slice or H264NetworkAbstractionLayer.InstantaneousDecodingRefreshSlice or H264NetworkAbstractionLayer.PartitionA)
            {
                var rawByteSequencePayload = UnescapeIntoScratch(unit);
                H264SliceHeaderReader.Read(rawByteSequencePayload, unit[0], _sets, _probeHeader, out var sequenceParameterSet, out var pictureParameterSet, out _);
                wantFull = H264FullDecoder.IsNeededFor(sequenceParameterSet, pictureParameterSet);
                break;
            }
        }

        if (wantFull == _usingFull)
        {
            return wantFull;
        }

        if (_usingFull)
        {
            var full = RequiredState.Value(_full);
            full.Flush(output);
            full.Reset();
        }
        else
        {
            Flush(output);
            Reset();
        }

        _full ??= new(_sets, _networkAbstractionLayerUnits, RentWithLayout);
        _usingFull = wantFull;
        return wantFull;
    }

    /// <summary>Gets a picture to fill with the layout the full decoder asks for.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="time">When the picture is shown.</param>
    /// <param name="horizontalShift">The log base 2 of the horizontal chroma subsampling.</param>
    /// <param name="verticalShift">The log base 2 of the vertical chroma subsampling.</param>
    /// <param name="bitsPerSample">The precision of each sample.</param>
    /// <returns>The picture.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private VideoFrame RentWithLayout(int width, int height, double time, int horizontalShift, int verticalShift, int bitsPerSample) =>
        RentFrame(width, height, time, horizontalShift, verticalShift, bitsPerSample);

    /// <summary>Handles one NAL unit of a packet.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit.</param>
    /// <returns>The sequence parameter set a slice used, or <see langword="null"/>.</returns>
    private H264SequenceParameterSet? HandleNetworkAbstractionLayer(ReadOnlySpan<byte> networkAbstractionLayerUnit)
    {
        var type = H264NetworkAbstractionLayer.TypeOf(networkAbstractionLayerUnit[0]);
        if (type is H264NetworkAbstractionLayer.Slice or H264NetworkAbstractionLayer.InstantaneousDecodingRefreshSlice)
        {
            return DecodeSlice(networkAbstractionLayerUnit);
        }

        if (type == H264NetworkAbstractionLayer.SequenceParameterSet)
        {
            _sets.AddSequenceParameterSet(UnescapeIntoScratch(networkAbstractionLayerUnit));
        }
        else if (type == H264NetworkAbstractionLayer.PictureParameterSet)
        {
            _sets.AddPictureParameterSet(UnescapeIntoScratch(networkAbstractionLayerUnit));
        }

        return null;
    }

    /// <summary>Gets the payload of a NAL unit without its header or emulation prevention bytes, in a buffer the decoder keeps.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit.</param>
    /// <returns>The payload, which is valid until the next call.</returns>
    private ReadOnlySpan<byte> UnescapeIntoScratch(ReadOnlySpan<byte> networkAbstractionLayerUnit)
    {
        if (_rawByteSequencePayload.Length < networkAbstractionLayerUnit.Length)
        {
            _rawByteSequencePayload = new byte[networkAbstractionLayerUnit.Length];
        }

        var length = NetworkAbstractionLayerUnits.Unescape(networkAbstractionLayerUnit, _rawByteSequencePayload, 1);
        return _rawByteSequencePayload.AsSpan(0, length);
    }

    /// <summary>Makes the number of worker threads match <see cref="VideoDecoder.MaximumThreads"/>, waiting for the pictures under way when it changes.</summary>
    private void EnsureWorkers()
    {
        var wanted = MaximumThreads > 1 ? MaximumThreads * ThreadsPerToken : 0;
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
    private FrameWorkers<H264PictureJob, H264SliceWork> CreateWorkers()
    {
        var tokens = new WorkTokens(MaximumThreads);
        return new(MaximumThreads * ThreadsPerToken, tokens, () => new(tokens), H264PictureRunner.Run, "HyperCodecs frame worker");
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
    private void Retire(H264PictureJob job)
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

    /// <summary>Starts the job for the picture whose first slice has just been read.</summary>
    /// <param name="header">The header of the first slice.</param>
    /// <param name="sets">The parameter sets the slice uses.</param>
    /// <returns>The job.</returns>
    private H264PictureJob BeginJob(H264SliceHeader header, H264SliceSets sets)
    {
        _pictureCount++;
        var picture = RentPicture(sets.SequenceParameterSet.WidthInMacroblocks, sets.SequenceParameterSet.HeightInMacroblocks);
        picture.UniqueIdentifier = _pictureCount;
        picture.ChromaQuantiserOffsetBlue = sets.PictureParameterSet.ChromaQuantiserOffset;
        picture.ChromaQuantiserOffsetRed = sets.PictureParameterSet.SecondChromaQuantiserOffset;
        picture.PictureOrderCount = _pictureOrderCount.Next(header, sets.SequenceParameterSet);
        _firstHeader.CopyFrom(header);
        _hasFirstHeader = true;
        var job = _idleJobs.Count > 0 ? _idleJobs.Pop() : new();
        var size = VisibleSize(sets.SequenceParameterSet);
        job.Begin(picture, RentFrame(size.Width, size.Height, _time));
        return job;
    }

    /// <summary>Runs a picture job on a worker thread, or here when the decoder uses one thread, and queues the picture's frame for output.</summary>
    /// <param name="job">The job, with all the slices of the picture.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set of the picture.</param>
    /// <param name="first">The header of the picture's first slice.</param>
    private void Dispatch(H264PictureJob job, H264SequenceParameterSet sequenceParameterSet, H264SliceHeader first)
    {
        job.SetSequenceParameterSet(sequenceParameterSet);
        var picture = job.Picture;
        var frame = job.Frame;
        if (_workers is { } workers)
        {
            while (_inFlight.Count > 0 && (_inFlight.Count >= workers.Count || _inFlight.Peek().IsDone))
            {
                Retire(_inFlight.Dequeue());
            }

            job.Queue(true);
            frame.Pending = job;
            _inFlight.Enqueue(job);
            workers.Submit(job);
        }
        else
        {
            H264PictureRunner.Run(job, _work);
            job.Wait();
            _idleJobs.Push(job);
        }

        QueueAndMark(picture, frame, sequenceParameterSet, first);
    }

    /// <summary>Queues a picture for output and marks it as a reference, restarting the picture order count when its marking resets the memory.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="frame">The picture's frame.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set of the picture.</param>
    /// <param name="first">The header of the picture's first slice.</param>
    private void QueueAndMark(H264Picture picture, VideoFrame frame, H264SequenceParameterSet sequenceParameterSet, H264SliceHeader first)
    {
        var limit = sequenceParameterSet.MaxNumberReorderFrames >= 0 ? sequenceParameterSet.MaxNumberReorderFrames : sequenceParameterSet.DecodedPictureBufferFrames;
        var resetsMemory = first.Marking.HasMemoryReset;
        _queue.Add(new(resetsMemory ? 0 : picture.PictureOrderCount, frame), first.IsInstantaneousDecodingRefresh || resetsMemory, limit, _ready);
        _decodedPictureBuffer.Mark(picture.ReferenceEntry(first.Picture.FrameNumber), first, sequenceParameterSet);
        if (resetsMemory)
        {
            _pictureOrderCount.ResetAfterMemoryClear();
        }
    }

    /// <summary>Moves the frames that are complete from the queue of released frames to the output, in order.</summary>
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
                if (frame.Pending is H264PictureJob job)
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

    /// <summary>Finds a picture to decode into: one no later picture can refer to, made like new, or a new one when every kept picture is still a reference.</summary>
    /// <param name="columns">The width in macroblocks.</param>
    /// <param name="rows">The height in macroblocks.</param>
    /// <returns>The picture.</returns>
    private H264Picture RentPicture(int columns, int rows)
    {
        for (var i = _pool.Count - 1; i >= 0; i--)
        {
            if (_pool[i].MacroblockWidth != columns || _pool[i].MacroblockHeight != rows)
            {
                _pool.RemoveAt(i);
            }
        }

        foreach (var candidate in _pool)
        {
            if (_decodedPictureBuffer.Holds(candidate) || !candidate.IsIdle())
            {
                continue;
            }

            candidate.Recycle();
            return candidate;
        }

        var created = new H264Picture(columns, rows);
        _pool.Add(created);
        return created;
    }

    /// <summary>Decodes a slice NAL unit into the current picture.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit.</param>
    /// <returns>The sequence parameter set the slice uses.</returns>
    /// <exception cref="NotSupportedException">The slice is not an intra slice.</exception>
    /// <exception cref="InvalidDataException">The picture has more slices than macroblocks.</exception>
    private H264SequenceParameterSet DecodeSlice(ReadOnlySpan<byte> networkAbstractionLayerUnit)
    {
        if (_rawByteSequencePayload.Length < networkAbstractionLayerUnit.Length)
        {
            _rawByteSequencePayload = new byte[networkAbstractionLayerUnit.Length];
        }

        var length = NetworkAbstractionLayerUnits.Unescape(networkAbstractionLayerUnit, _rawByteSequencePayload, 1);
        var rawByteSequencePayload = _rawByteSequencePayload.AsSpan(0, length);
        var header = _header;
        H264SliceHeaderReader.Read(rawByteSequencePayload, networkAbstractionLayerUnit[0], _sets, header, out var sequenceParameterSet, out var pictureParameterSet, out var dataBit);
        var sets = new H264SliceSets(sequenceParameterSet, pictureParameterSet);
        var job = _job ??= BeginJob(header, sets);
        if (_slices >= job.Picture.SliceFilters.Length)
        {
            throw new InvalidDataException("An H.264 picture has more slices than macroblocks.");
        }

        job.Picture.SliceFilters[_slices] = new(header.Tail.DisableDeblockingFilterIndicator, header.Tail.AlphaC0OffsetDividedBy2 << 1, header.Tail.BetaOffsetDividedBy2 << 1);
        if (_scale is null || !ReferenceEquals(_scaleSource, pictureParameterSet.Scaling))
        {
            _scale = new(pictureParameterSet.Scaling);
            _scaleSource = pictureParameterSet.Scaling;
        }

        _slices++;
        var slice = job.NextSlice();
        slice.Fill(rawByteSequencePayload, header, sets, _scale, dataBit, _slices);
        CopyLists(job, slice);
        return sequenceParameterSet;
    }

    /// <summary>Builds the reference lists of an inter slice and gives the slice its own copy of them, and holds the pictures they name in use for the job.</summary>
    /// <param name="job">The job of the slice's picture.</param>
    /// <param name="slice">The slice.</param>
    /// <exception cref="InvalidDataException">The slice refers to frames that are not there.</exception>
    private void CopyLists(H264PictureJob job, H264SliceJob slice)
    {
        var header = slice.Header;
        if (header.IsBidirectional)
        {
            var lists = _decodedPictureBuffer.BuildListsB(header, slice.Sets.SequenceParameterSet, job.Picture.PictureOrderCount);
            slice.CopyLists(lists.List0, lists.List1);
        }
        else if (header.IsPredicted)
        {
            slice.CopyLists(_decodedPictureBuffer.BuildList0(header, slice.Sets.SequenceParameterSet), null);
        }
        else
        {
            return;
        }

        foreach (var entry in slice.List0)
        {
            job.Use(entry.Picture);
        }

        foreach (var entry in slice.List1)
        {
            job.Use(entry.Picture);
        }
    }
}
