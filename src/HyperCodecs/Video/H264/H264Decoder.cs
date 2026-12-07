// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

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
    private const int SpsCountAt = 5;

    /// <summary>The mask of the number of sequence parameter sets.</summary>
    private const int SpsCountMask = 0x1F;

    /// <summary>The first byte of the parameter sets in the configuration.</summary>
    private const int SetsAt = 6;

    /// <summary>The bytes of the length of a parameter set in the configuration.</summary>
    private const int SetLengthBytes = 2;

    /// <summary>The pixels in a crop unit of 4:2:0 video.</summary>
    private const int CropUnit = 2;

    /// <summary>The threads kept for each thread the caller allows to run: pictures that wait for the pictures they refer to sleep, and the others take their place.</summary>
    private const int ThreadsPerToken = 2;

    /// <summary>The parameter sets received so far.</summary>
    private readonly H264ParameterSets _sets = new();

    /// <summary>The bytes of the NAL length that start each NAL unit of a packet.</summary>
    private readonly int _lengthSize;

    /// <summary>The NAL units of the packet being decoded.</summary>
    private readonly List<NalRange> _nals = [];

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
    private readonly H264Dpb _dpb = new();

    /// <summary>Works out the picture order count of each frame.</summary>
    private readonly H264PocState _poc = new();

    /// <summary>Holds decoded frames until they can be output in order.</summary>
    private readonly H264OutputQueue _queue = new();

    /// <summary>The header of the first slice of the picture being decoded, which is valid when <see cref="_hasFirstHeader"/> is set.</summary>
    private readonly H264SliceHeader _firstHeader = new();

    /// <summary>The header being read, which the decoder reads each slice's header into.</summary>
    private readonly H264SliceHeader _header = new();

    /// <summary>The payload of the NAL unit being decoded.</summary>
    private byte[] _rbsp = new byte[1_024];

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
    /// <param name="track">The track, whose configuration is the AVC decoder configuration record.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="NotSupportedException">The stream uses a feature this decoder does not read.</exception>
    public static H264Decoder Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var data = track.Configuration.Span;
        if (data.Length < SetsAt)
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

        var sequenceParameterSet = sets.FirstSps() ?? throw new NotSupportedException("The H.264 configuration has no sequence parameter set.");
        var width = (sequenceParameterSet.WidthInMbs * H264Picture.LumaSize) - (CropUnit * (sequenceParameterSet.Crop.Left + sequenceParameterSet.Crop.Right));
        var height = (sequenceParameterSet.HeightInMbs * H264Picture.LumaSize) - (CropUnit * (sequenceParameterSet.Crop.Top + sequenceParameterSet.Crop.Bottom));
        if (!sequenceParameterSet.FrameMbsOnly)
        {
            throw new NotSupportedException("Interlaced H.264 is not supported yet.");
        }

        var decoder = new H264Decoder(width, height, (data[LengthSizeAt] & LengthSizeMask) + 1);
        AddConfiguredSets(data, decoder._sets);
        return decoder;
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        var data = packet.Data;
        if (!NalUnits.ListLengthPrefixed(data, _lengthSize, _nals))
        {
            throw new InvalidDataException("An H.264 packet is not valid.");
        }

        EnsureWorkers();
        _job = null;
        _slices = 0;
        _time = packet.Time;
        H264Sps? sequenceParameterSet = null;
        try
        {
            foreach (var nalUnit in _nals)
            {
                sequenceParameterSet = HandleNal(data.Slice(nalUnit.Offset, nalUnit.Length)) ?? sequenceParameterSet;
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
        _queue.Flush(_ready);
        Drain(output, true);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        WaitForJobs();
        _queue.Clear();
        _ready.Clear();
        _poc.Reset();
        AbandonJob();
        _hasFirstHeader = false;
        _dpb.Clear();
    }

    /// <summary>Reads the parameter sets of a track's configuration record.</summary>
    /// <param name="track">The track, whose configuration is the AVC decoder configuration record.</param>
    /// <param name="lengthSize">Receives the bytes of the length in front of each NAL unit.</param>
    /// <returns>The sets, or <see langword="null"/> when the configuration cannot be read.</returns>
    internal static H264ParameterSets? ReadSets(MediaTrack track, out int lengthSize)
    {
        ArgumentNullException.ThrowIfNull(track);
        var data = track.Configuration.Span;
        lengthSize = 0;
        if (data.Length < SetsAt)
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

        lengthSize = (data[LengthSizeAt] & LengthSizeMask) + 1;
        return sets;
    }

    /// <summary>Finds how many pictures a track's sequence lets come before another in decoding order and after it in output order.</summary>
    /// <param name="track">The track, whose configuration is the AVC decoder configuration record.</param>
    /// <returns>The number of pictures, or -1 when the configuration cannot be read.</returns>
    internal static int ReorderDepth(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var data = track.Configuration.Span;
        if (data.Length < SetsAt)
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

        var sequenceParameterSet = sets.FirstSps();
        if (sequenceParameterSet is null)
        {
            return -1;
        }

        return sequenceParameterSet.MaxNumReorderFrames >= 0 ? sequenceParameterSet.MaxNumReorderFrames : sequenceParameterSet.DpbFrames;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        WaitForJobs();
        _workers?.Dispose();
    }

    /// <summary>Adds the parameter sets of a decoder configuration record.</summary>
    /// <param name="data">The record.</param>
    /// <param name="sets">Receives the sets.</param>
    /// <exception cref="InvalidDataException">A set is damaged or the record is cut short.</exception>
    private static void AddConfiguredSets(ReadOnlySpan<byte> data, H264ParameterSets sets)
    {
        var position = SetsAt;
        var spsCount = data[SpsCountAt] & SpsCountMask;
        for (var index = 0; index < spsCount; index++)
        {
            var set = NextSet(data, ref position);
            sets.AddSps(Unescape(set));
        }

        if (position >= data.Length)
        {
            return;
        }

        var ppsCount = data[position];
        position++;
        for (var index = 0; index < ppsCount; index++)
        {
            var set = NextSet(data, ref position);
            sets.AddPps(Unescape(set));
        }
    }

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
    /// <param name="nalUnit">The NAL unit.</param>
    /// <returns>The payload.</returns>
    private static byte[] Unescape(ReadOnlySpan<byte> nalUnit)
    {
        var buffer = new byte[nalUnit.Length];
        var length = NalUnits.Unescape(nalUnit, buffer, 1);
        return buffer.AsSpan(0, length).ToArray();
    }

    /// <summary>Handles one NAL unit of a packet.</summary>
    /// <param name="nalUnit">The NAL unit.</param>
    /// <returns>The sequence parameter set a slice used, or <see langword="null"/>.</returns>
    private H264Sps? HandleNal(ReadOnlySpan<byte> nalUnit)
    {
        var type = H264Nal.TypeOf(nalUnit[0]);
        if (type is H264Nal.Slice or H264Nal.IdrSlice)
        {
            return DecodeSlice(nalUnit);
        }

        if (type == H264Nal.Sps)
        {
            _sets.AddSps(UnescapeIntoScratch(nalUnit));
        }
        else if (type == H264Nal.Pps)
        {
            _sets.AddPps(UnescapeIntoScratch(nalUnit));
        }

        return null;
    }

    /// <summary>Gets the payload of a NAL unit without its header or emulation prevention bytes, in a buffer the decoder keeps.</summary>
    /// <param name="nalUnit">The NAL unit.</param>
    /// <returns>The payload, which is valid until the next call.</returns>
    private ReadOnlySpan<byte> UnescapeIntoScratch(ReadOnlySpan<byte> nalUnit)
    {
        if (_rbsp.Length < nalUnit.Length)
        {
            _rbsp = new byte[nalUnit.Length];
        }

        var length = NalUnits.Unescape(nalUnit, _rbsp, 1);
        return _rbsp.AsSpan(0, length);
    }

    /// <summary>Makes the number of worker threads match <see cref="VideoDecoder.MaxThreads"/>, waiting for the pictures under way when it changes.</summary>
    private void EnsureWorkers()
    {
        var wanted = MaxThreads > 1 ? MaxThreads * ThreadsPerToken : 0;
        if (wanted == (_workers?.Count ?? 0))
        {
            return;
        }

        WaitForJobs();
        _workers?.Dispose();
        _workers = wanted > 0 ? CreateWorkers() : null;
    }

    /// <summary>Starts the threads that decode pictures, and the tokens that let as many of them run as <see cref="VideoDecoder.MaxThreads"/> allows.</summary>
    /// <returns>The threads.</returns>
    private FrameWorkers<H264PictureJob, H264SliceWork> CreateWorkers()
    {
        var tokens = new WorkTokens(MaxThreads);
        return new(MaxThreads * ThreadsPerToken, tokens, () => new(tokens), H264PictureRunner.Run, "HyperCodecs frame worker");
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
        var picture = RentPicture(sets.Sps.WidthInMbs, sets.Sps.HeightInMbs);
        picture.Uid = _pictureCount;
        picture.ChromaQpOffsetCb = sets.Pps.ChromaQpOffset;
        picture.ChromaQpOffsetCr = sets.Pps.SecondChromaQpOffset;
        picture.Poc = _poc.Next(header, sets.Sps);
        _firstHeader.CopyFrom(header);
        _hasFirstHeader = true;
        var job = _idleJobs.Count > 0 ? _idleJobs.Pop() : new();
        job.Begin(picture, RentFrame(Width, Height, _time));
        return job;
    }

    /// <summary>Runs a picture job on a worker thread, or here when the decoder uses one thread, and queues the picture's frame for output.</summary>
    /// <param name="job">The job, with all the slices of the picture.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set of the picture.</param>
    /// <param name="first">The header of the picture's first slice.</param>
    private void Dispatch(H264PictureJob job, H264Sps sequenceParameterSet, H264SliceHeader first)
    {
        job.SetSps(sequenceParameterSet);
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

        var limit = sequenceParameterSet.MaxNumReorderFrames >= 0 ? sequenceParameterSet.MaxNumReorderFrames : sequenceParameterSet.DpbFrames;
        _queue.Add(new(picture.Poc, frame), first.IsIdr, limit, _ready);
        _dpb.Mark(picture.ReferenceEntry(first.Picture.FrameNum), first, sequenceParameterSet);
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
            if (_pool[i].MbWidth != columns || _pool[i].MbHeight != rows)
            {
                _pool.RemoveAt(i);
            }
        }

        foreach (var candidate in _pool)
        {
            if (_dpb.Holds(candidate) || !candidate.IsIdle())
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
    /// <param name="nalUnit">The NAL unit.</param>
    /// <returns>The sequence parameter set the slice uses.</returns>
    /// <exception cref="NotSupportedException">The slice is not an intra slice.</exception>
    /// <exception cref="InvalidDataException">The picture has more slices than macroblocks.</exception>
    private H264Sps DecodeSlice(ReadOnlySpan<byte> nalUnit)
    {
        if (_rbsp.Length < nalUnit.Length)
        {
            _rbsp = new byte[nalUnit.Length];
        }

        var length = NalUnits.Unescape(nalUnit, _rbsp, 1);
        var rbsp = _rbsp.AsSpan(0, length);
        var header = _header;
        H264SliceHeaderReader.Read(rbsp, nalUnit[0], _sets, header, out var sequenceParameterSet, out var pictureParameterSet, out var dataBit);
        var sets = new H264SliceSets(sequenceParameterSet, pictureParameterSet);
        var job = _job ??= BeginJob(header, sets);
        if (_slices >= job.Picture.SliceFilters.Length)
        {
            throw new InvalidDataException("An H.264 picture has more slices than macroblocks.");
        }

        job.Picture.SliceFilters[_slices] = new(header.Tail.DisableDeblockingFilterIdc, header.Tail.AlphaC0OffsetDiv2 << 1, header.Tail.BetaOffsetDiv2 << 1);
        if (_scale is null || !ReferenceEquals(_scaleSource, pictureParameterSet.Scaling))
        {
            _scale = new(pictureParameterSet.Scaling);
            _scaleSource = pictureParameterSet.Scaling;
        }

        _slices++;
        var slice = job.NextSlice();
        slice.Fill(rbsp, header, sets, _scale, dataBit, _slices);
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
        if (header.IsB)
        {
            var lists = _dpb.BuildListsB(header, slice.Sets.Sps, job.Picture.Poc);
            slice.CopyLists(lists.L0, lists.L1);
        }
        else if (header.IsP)
        {
            slice.CopyLists(_dpb.BuildList0(header, slice.Sets.Sps), null);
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
