// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>
/// Decodes the H.264 streams the fast decoder does not: interlaced pictures, chroma formats other than 4:2:0, sample depths above 8 bits,
/// separately coded colour planes, lossless coding, flexible macroblock ordering and the Extended profile tools.
/// </summary>
[DebuggerDisplay("H264FullDecoder: {_dpb.Frames.Count} frames kept")]
internal sealed class H264FullDecoder
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count eight: the width of an 8x8 block or a shift of eight.</summary>
    private const int Eightfold = 8;

    /// <summary>The bits of the colour plane number in a slice header.</summary>
    private const int ColourPlaneBits = 2;

    /// <summary>The parameter sets received so far, shared with the decoder that owns this one.</summary>
    private readonly H264ParameterSets _sets;

    /// <summary>Makes pictures to hand out.</summary>
    private readonly Func<int, int, double, int, int, int, VideoFrame> _rent;

    /// <summary>The frames kept for reference and output.</summary>
    private readonly H264FullDecodedPictureBuffer _decodedPictureBuffer = new();

    /// <summary>Works out the picture order counts of frames and fields.</summary>
    private readonly H264FullOrderCounter _order = new();

    /// <summary>Decodes the macroblocks of slices.</summary>
    private readonly H264FullSliceDecoder _slices = new();

    /// <summary>Filters decoded pictures.</summary>
    private readonly H264FullDeblocker _deblocker = new();

    /// <summary>The slice being decoded.</summary>
    private readonly H264FullSlice _slice = new();

    /// <summary>The data of the slice being decoded.</summary>
    private readonly H264FullSliceData _data = new();

    /// <summary>The header being read.</summary>
    private readonly H264SliceHeader _header = new();

    /// <summary>The header of the first slice of the picture being decoded.</summary>
    private readonly H264SliceHeader _firstHeader = new();

    /// <summary>The frames that were decoded and wait for their turn to be output.</summary>
    private readonly List<H264FullFrame> _waiting = [];

    /// <summary>The frames that are free to decode into again.</summary>
    private readonly List<H264FullFrame> _pool = [];

    /// <summary>The NAL units of the packet.</summary>
    private readonly List<NalRange> _networkAbstractionLayerUnits;

    /// <summary>The pictures that have left the queue and are not handed to the caller yet.</summary>
    private readonly List<VideoFrame> _ready = [];

    /// <summary>The payloads of the second and third data partitions.</summary>
    private readonly byte[][] _partitionBytes = [new byte[1_024], new byte[1_024]];

    /// <summary>Reads the slice number that follows the header of the first data partition.</summary>
    private readonly H264FullBits _headerBits = new();

    /// <summary>The readers of the second and third data partitions.</summary>
    private readonly H264FullBits[] _partitions = [new(), new()];

    /// <summary>The payload of the slice NAL unit, or of the first partition.</summary>
    private byte[] _rawByteSequencePayload = new byte[1_024];

    /// <summary>The frame being decoded, or <see langword="null"/> between pictures.</summary>
    private H264FullFrame? _current;

    /// <summary>The frame whose first field was decoded and whose second field may follow.</summary>
    private H264FullFrame? _firstField;

    /// <summary>The sequence parameter set of the picture being decoded.</summary>
    private H264SequenceParameterSet? _sequenceParameterSet;

    /// <summary>The sequence parameter set the kept frames were decoded with.</summary>
    private H264SequenceParameterSet? _keptSequenceParameterSet;

    /// <summary>The structure of the picture being decoded.</summary>
    private H264FullStructure _structure;

    /// <summary>The level scale factors of the picture parameter set last used.</summary>
    private H264FullScale? _scale;

    /// <summary>The scaling lists the level scale factors were made from.</summary>
    private H264ScalingLists? _scaleSource;

    /// <summary>The picture order count of the top field of the picture being decoded.</summary>
    private int _topOrder;

    /// <summary>The picture order count of the bottom field of the picture being decoded.</summary>
    private int _bottomOrder;

    /// <summary>The frame number of the previous reference picture.</summary>
    private int _previousReferenceFrameNumber;

    /// <summary>The number given to the next frame.</summary>
    private int _frameCount;

    /// <summary>When the packet being decoded is shown.</summary>
    private double _time;

    /// <summary>Initializes a new instance of the <see cref="H264FullDecoder"/> class.</summary>
    /// <param name="sets">The parameter sets, shared with the owner.</param>
    /// <param name="networkAbstractionLayerUnits">A list the decoder keeps for the NAL units of a packet.</param>
    /// <param name="rent">Makes pictures to hand out, given a width, height, time, horizontal shift, vertical shift and precision.</param>
    internal H264FullDecoder(H264ParameterSets sets, List<NalRange> networkAbstractionLayerUnits, Func<int, int, double, int, int, int, VideoFrame> rent)
    {
        _sets = sets;
        _networkAbstractionLayerUnits = networkAbstractionLayerUnits;
        _rent = rent;
    }

    /// <summary>Checks whether a stream needs this decoder.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>Whether the fast decoder cannot decode the stream.</returns>
    internal static bool IsNeededFor(H264SequenceParameterSet sequenceParameterSet, H264PictureParameterSet pictureParameterSet) =>
        !sequenceParameterSet.FrameMacroblocksOnly || sequenceParameterSet.ChromaFormat != 1 || sequenceParameterSet.BitDepthLuma != Eightfold
            || sequenceParameterSet.BitDepthChroma != Eightfold || sequenceParameterSet.SeparateColourPlanes
        || sequenceParameterSet.TransformBypass || sequenceParameterSet.ProfileIndicator == H264SequenceParameterSet.ExtendedProfile || pictureParameterSet.SliceGroups is not null;

    /// <summary>Checks whether two slice headers carry different picture order count syntax.</summary>
    /// <param name="current">The picture fields of the slice.</param>
    /// <param name="previous">The picture fields of the first slice of the picture.</param>
    /// <returns>Whether any of the picture order count values differ.</returns>
    internal static bool DiffersInOrderCount(in H264PictureIdentifier current, in H264PictureIdentifier previous) =>
        current.PictureOrderCountLeastSignificantBits != previous.PictureOrderCountLeastSignificantBits
        || current.DeltaPictureOrderCountBottom != previous.DeltaPictureOrderCountBottom
        || current.DeltaPictureOrderCount0 != previous.DeltaPictureOrderCount0
        || current.DeltaPictureOrderCount1 != previous.DeltaPictureOrderCount1;

    /// <summary>Decodes the NAL units of a packet.</summary>
    /// <param name="data">The packet.</param>
    /// <param name="time">When the packet's picture is shown, in seconds.</param>
    /// <param name="output">Receives the pictures that are ready.</param>
    /// <exception cref="InvalidDataException">The packet is not valid.</exception>
    internal void Decode(ReadOnlySpan<byte> data, double time, List<VideoFrame> output)
    {
        _time = time;
        try
        {
            for (var index = 0; index < _networkAbstractionLayerUnits.Count; index++)
            {
                index = HandleNetworkAbstractionLayer(data, index);
            }

            FinishPicture();
        }
        catch
        {
            Abandon();
            throw;
        }
        finally
        {
            output.AddRange(_ready);
            _ready.Clear();
        }
    }

    /// <summary>Gives out every picture still waiting.</summary>
    /// <param name="output">Receives the pictures.</param>
    internal void Flush(List<VideoFrame> output)
    {
        FinishPicture();
        CloseFirstField();
        ReleaseAll();
        output.AddRange(_ready);
        _ready.Clear();
    }

    /// <summary>Forgets every frame and picture.</summary>
    internal void Reset()
    {
        Abandon();
        _firstField = null;
        _waiting.Clear();
        _ready.Clear();
        foreach (var frame in _decodedPictureBuffer.Frames)
        {
            frame.NeedsOutput = false;
            frame.Mark(H264FullStructure.Frame, H264FullReference.Unused);
            _pool.Add(frame);
        }

        _decodedPictureBuffer.Clear();
        _order.Reset();
        _previousReferenceFrameNumber = 0;
        _keptSequenceParameterSet = null;
    }

    /// <summary>Gets the payload of a NAL unit without its header and emulation prevention bytes.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit.</param>
    /// <param name="buffer">The buffer to use, which grows when it is too small.</param>
    /// <returns>The payload.</returns>
    private static ReadOnlySpan<byte> Unescape(ReadOnlySpan<byte> networkAbstractionLayerUnit, ref byte[] buffer)
    {
        if (buffer.Length < networkAbstractionLayerUnit.Length)
        {
            buffer = new byte[networkAbstractionLayerUnit.Length];
        }

        var length = NetworkAbstractionLayerUnits.Unescape(networkAbstractionLayerUnit, buffer, 1);
        return buffer.AsSpan(0, length);
    }

    /// <summary>Checks whether a slice starts a new picture (clause 7.4.1.2.4).</summary>
    /// <param name="header">The header of the slice.</param>
    /// <param name="first">The header of the first slice of the current picture.</param>
    /// <returns>Whether the slice belongs to another picture.</returns>
    private static bool IsNewPicture(H264SliceHeader header, H264SliceHeader first)
    {
        var current = header.Picture;
        var previous = first.Picture;
        return current.FrameNumber != previous.FrameNumber
            || header.PictureParameterSetIdentifier != first.PictureParameterSetIdentifier
            || current.FieldPicture != previous.FieldPicture
            || current.BottomField != previous.BottomField
            || (header.NetworkAbstractionLayerReferenceIndicator == 0) != (first.NetworkAbstractionLayerReferenceIndicator == 0)
            || header.IsInstantaneousDecodingRefresh != first.IsInstantaneousDecodingRefresh
            || (header.IsInstantaneousDecodingRefresh && current.InstantaneousDecodingRefreshPictureIdentifier != previous.InstantaneousDecodingRefreshPictureIdentifier)
            || DiffersInOrderCount(current, previous);
    }

    /// <summary>Fills the lines of the field that was never decoded with the lines of the field that was.</summary>
    /// <param name="frame">The frame.</param>
    private static void FillMissingField(H264FullFrame frame)
    {
        for (var plane = 0; plane < H264FullFrame.PlaneCount; plane++)
        {
            var samples = frame.Plane(plane);
            var width = frame.PlaneWidth(plane);
            var height = frame.PlaneHeight(plane);
            for (var row = 0; row + 1 < height; row += Twice)
            {
                var from = (frame.HasTop ? row : row + 1) * width;
                var to = (frame.HasTop ? row + 1 : row) * width;
                samples.AsSpan(from, width).CopyTo(samples.AsSpan(to, width));
            }
        }
    }

    /// <summary>Gets the structure of the picture a slice belongs to.</summary>
    /// <param name="picture">The picture fields of the slice header.</param>
    /// <returns>The structure.</returns>
    private static H264FullStructure StructureOf(in H264PictureIdentifier picture)
    {
        if (!picture.FieldPicture)
        {
            return H264FullStructure.Frame;
        }

        return picture.BottomField ? H264FullStructure.Bottom : H264FullStructure.Top;
    }

    /// <summary>Clears the macroblock data of every structure of a made-up frame.</summary>
    /// <param name="pictures">The pictures of one colour plane.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    private static void BeginEveryStructure(H264FullPicture[] pictures, H264SequenceParameterSet sequenceParameterSet)
    {
        foreach (var picture in pictures)
        {
            picture.Begin(sequenceParameterSet.WidthInMacroblocks, sequenceParameterSet.HeightInMacroblocks, H264FullStructure.Frame, false);
        }
    }

    /// <summary>Handles one NAL unit.</summary>
    /// <param name="data">The packet.</param>
    /// <param name="index">The index of the NAL unit.</param>
    /// <returns>The index of the last NAL unit handled.</returns>
    private int HandleNetworkAbstractionLayer(ReadOnlySpan<byte> data, int index)
    {
        var range = _networkAbstractionLayerUnits[index];
        var networkAbstractionLayerUnit = data.Slice(range.Offset, range.Length);
        var type = H264NetworkAbstractionLayer.TypeOf(networkAbstractionLayerUnit[0]);
        if (type is H264NetworkAbstractionLayer.Slice or H264NetworkAbstractionLayer.InstantaneousDecodingRefreshSlice)
        {
            DecodeSlice(networkAbstractionLayerUnit, null, null);
        }
        else if (type == H264NetworkAbstractionLayer.PartitionA)
        {
            return DecodePartitioned(data, index);
        }
        else if (type == H264NetworkAbstractionLayer.SequenceParameterSet)
        {
            _sets.AddSequenceParameterSet(Unescape(networkAbstractionLayerUnit, ref _rawByteSequencePayload));
        }
        else if (type == H264NetworkAbstractionLayer.PictureParameterSet)
        {
            _sets.AddPictureParameterSet(Unescape(networkAbstractionLayerUnit, ref _rawByteSequencePayload));
        }

        return index;
    }

    /// <summary>Decodes a slice whose data is split into partitions.</summary>
    /// <param name="data">The packet.</param>
    /// <param name="index">The index of the NAL unit of the first partition.</param>
    /// <returns>The index of the last partition that belongs to the slice.</returns>
    private int DecodePartitioned(ReadOnlySpan<byte> data, int index)
    {
        var first = _networkAbstractionLayerUnits[index];
        var last = index;
        H264FullBits? second = null;
        H264FullBits? third = null;
        var sliceIdentifier = -1;
        var next = index + 1;
        var firstUnit = data.Slice(first.Offset, first.Length);
        var identity = ReadPartitionedIdentity(firstUnit);
        sliceIdentifier = identity;
        while (next < _networkAbstractionLayerUnits.Count)
        {
            var range = _networkAbstractionLayerUnits[next];
            var unit = data.Slice(range.Offset, range.Length);
            var type = H264NetworkAbstractionLayer.TypeOf(unit[0]);
            if (type is not (H264NetworkAbstractionLayer.PartitionB or H264NetworkAbstractionLayer.PartitionC))
            {
                break;
            }

            var which = type - H264NetworkAbstractionLayer.PartitionB;
            if (ReadPartition(unit, which, sliceIdentifier))
            {
                if (which == 0)
                {
                    second = _partitions[0];
                }
                else
                {
                    third = _partitions[1];
                }
            }

            last = next;
            next++;
        }

        DecodeSlice(firstUnit, second, third);
        return last;
    }

    /// <summary>Reads the slice number from the first partition of a slice.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit of the first partition.</param>
    /// <returns>The slice number.</returns>
    private int ReadPartitionedIdentity(ReadOnlySpan<byte> networkAbstractionLayerUnit)
    {
        var rawByteSequencePayload = Unescape(networkAbstractionLayerUnit, ref _rawByteSequencePayload);
        H264SliceHeaderReader.Read(rawByteSequencePayload, networkAbstractionLayerUnit[0], _sets, _header, out _, out _, out var dataBit);
        var bits = _headerBits;
        bits.Start(_rawByteSequencePayload, rawByteSequencePayload.Length, dataBit);
        return (int)bits.ReadUnsignedExponentialGolomb();
    }

    /// <summary>Reads the start of a second or third data partition.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit.</param>
    /// <param name="which">0 for the second partition, 1 for the third.</param>
    /// <param name="sliceIdentifier">The slice number of the first partition.</param>
    /// <returns>Whether the partition belongs to the slice and was set up for reading.</returns>
    private bool ReadPartition(ReadOnlySpan<byte> networkAbstractionLayerUnit, int which, int sliceIdentifier)
    {
        var rawByteSequencePayload = Unescape(networkAbstractionLayerUnit, ref _partitionBytes[which]);
        var bits = _partitions[which];
        bits.Start(_partitionBytes[which], rawByteSequencePayload.Length, 0);
        if ((int)bits.ReadUnsignedExponentialGolomb() != sliceIdentifier)
        {
            return false;
        }

        // Reading the header of the first partition already found both sets, so neither is missing.
        var pictureParameterSet = RequiredState.Value(_sets.GetPictureParameterSet(_header.PictureParameterSetIdentifier));
        if (RequiredState.Value(_sets.GetSequenceParameterSet(pictureParameterSet.SequenceParameterSetIdentifier)).SeparateColourPlanes)
        {
            _ = bits.ReadBits(ColourPlaneBits);
        }

        if (pictureParameterSet.RedundantPictureCountPresent)
        {
            _ = bits.ReadUnsignedExponentialGolomb();
        }

        return !bits.IsOverrun;
    }

    /// <summary>Decodes a slice.</summary>
    /// <param name="networkAbstractionLayerUnit">The NAL unit of the slice, or of its first partition.</param>
    /// <param name="partitionB">The reader of the second partition, or <see langword="null"/>.</param>
    /// <param name="partitionC">The reader of the third partition, or <see langword="null"/>.</param>
    private void DecodeSlice(ReadOnlySpan<byte> networkAbstractionLayerUnit, H264FullBits? partitionB, H264FullBits? partitionC)
    {
        var rawByteSequencePayload = Unescape(networkAbstractionLayerUnit, ref _rawByteSequencePayload);
        H264SliceHeaderReader.Read(rawByteSequencePayload, networkAbstractionLayerUnit[0], _sets, _header, out var sequenceParameterSet, out var pictureParameterSet, out var dataBit);
        var partitioned = H264NetworkAbstractionLayer.TypeOf(networkAbstractionLayerUnit[0]) == H264NetworkAbstractionLayer.PartitionA;
        if (partitioned)
        {
            var bits = _headerBits;
            bits.Start(_rawByteSequencePayload, rawByteSequencePayload.Length, dataBit);
            _ = bits.ReadUnsignedExponentialGolomb();
            dataBit = bits.Position;
        }

        if (_header.Picture.RedundantPictureCount > 0)
        {
            return;
        }

        if (_current is not null && IsNewPicture(_header, _firstHeader))
        {
            FinishPicture();
        }

        if (_current is null)
        {
            StartPicture(sequenceParameterSet);
        }

        _data.SetPayload(_rawByteSequencePayload, rawByteSequencePayload.Length, dataBit);
        _data.IsPartitioned = partitioned;
        _data.PartitionB = partitionB;
        _data.PartitionC = partitionC;
        RunSlice(sequenceParameterSet, pictureParameterSet);
    }

    /// <summary>Starts the picture of a slice: finds its frame, works out its order count and clears its macroblock data.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    private void StartPicture(H264SequenceParameterSet sequenceParameterSet)
    {
        var header = _header;
        _firstHeader.CopyFrom(header);
        _structure = StructureOf(header.Picture);
        if (!ReferenceEquals(_sequenceParameterSet, sequenceParameterSet) && _keptSequenceParameterSet is not null && !sequenceParameterSet.Equals(_keptSequenceParameterSet))
        {
            FlushForNewSequence();
        }

        _sequenceParameterSet = sequenceParameterSet;
        _keptSequenceParameterSet = sequenceParameterSet;
        if (header.IsInstantaneousDecodingRefresh)
        {
            CloseFirstField();
            ReleaseAll();
        }
        else
        {
            FillGaps(sequenceParameterSet, header.Picture.FrameNumber);
        }

        var second = IsSecondField(header);
        var frame = second ? RequiredState.Value(_firstField) : RentFrame(sequenceParameterSet, header.Picture.FrameNumber);
        if (!second)
        {
            CloseFirstField();
            frame.Time = _time;
        }

        _firstField = null;
        _current = frame;
        _order.Compute(header, sequenceParameterSet, _structure, out _topOrder, out _bottomOrder);
        StoreOrders(frame);
        frame.CodedAsFrame = _structure == H264FullStructure.Frame;
        BeginPictures(frame, sequenceParameterSet);
        if (!second)
        {
            _decodedPictureBuffer.Frames.Add(frame);
        }
    }

    /// <summary>Stores the order counts of the picture being started in its frame.</summary>
    /// <param name="frame">The frame.</param>
    private void StoreOrders(H264FullFrame frame)
    {
        if (_structure != H264FullStructure.Bottom)
        {
            frame.TopOrder = _topOrder;
        }

        if (_structure != H264FullStructure.Top)
        {
            frame.BottomOrder = _bottomOrder;
        }
    }

    /// <summary>Clears the macroblock data of the picture being started, for every colour plane that is coded on its own.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    private void BeginPictures(H264FullFrame frame, H264SequenceParameterSet sequenceParameterSet)
    {
        var planes = sequenceParameterSet.SeparateColourPlanes ? H264FullFrame.PlaneCount : 1;
        var rows = _structure == H264FullStructure.Frame ? sequenceParameterSet.HeightInMacroblocks : sequenceParameterSet.HeightInMacroblocks >> 1;
        var macroblockAdaptiveFrameField = _structure == H264FullStructure.Frame && sequenceParameterSet.MacroblockAdaptiveFrameField && !sequenceParameterSet.FrameMacroblocksOnly;
        for (var plane = 0; plane < planes; plane++)
        {
            frame.PicturesOf(plane)[(int)_structure].Begin(sequenceParameterSet.WidthInMacroblocks, rows, _structure, macroblockAdaptiveFrameField);
        }
    }

    /// <summary>Checks whether the picture being started is the second field of the frame whose first field was just decoded.</summary>
    /// <param name="header">The header of the picture.</param>
    /// <returns>Whether it is.</returns>
    private bool IsSecondField(H264SliceHeader header)
    {
        if (_firstField is not { } first || _structure == H264FullStructure.Frame || header.IsInstantaneousDecodingRefresh)
        {
            return false;
        }

        var hasOpposite = _structure == H264FullStructure.Top ? first.HasBottom : first.HasTop;
        var hasSame = _structure == H264FullStructure.Top ? first.HasTop : first.HasBottom;
        return hasOpposite && !hasSame && first.FrameNumber == header.Picture.FrameNumber;
    }

    /// <summary>Gets a frame to decode into.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="frameNumber">The frame number.</param>
    /// <returns>The frame, ready to decode into.</returns>
    private H264FullFrame RentFrame(H264SequenceParameterSet sequenceParameterSet, int frameNumber)
    {
        var width = sequenceParameterSet.WidthInMacroblocks * H264Picture.LumaSize;
        var height = sequenceParameterSet.HeightInMacroblocks * H264Picture.LumaSize;
        var hasChroma = sequenceParameterSet.ChromaFormat != 0;
        var chromaWidth = hasChroma ? width / sequenceParameterSet.ChromaWidthDivisor : 0;
        var chromaHeight = hasChroma ? height / sequenceParameterSet.ChromaHeightDivisor : 0;
        var frame = TakeFromPool() ?? new();
        _frameCount++;
        frame.Begin(width, height, chromaWidth, chromaHeight, _frameCount);
        frame.FrameNumber = frameNumber;
        frame.SequenceParameterSet = sequenceParameterSet;
        return frame;
    }

    /// <summary>Takes the frame that was given back last out of the pool.</summary>
    /// <returns>The frame, or <see langword="null"/> when the pool is empty.</returns>
    private H264FullFrame? TakeFromPool()
    {
        if (_pool.Count == 0)
        {
            return null;
        }

        var last = _pool[^1];
        _pool.RemoveAt(_pool.Count - 1);
        return last;
    }

    /// <summary>Outputs and forgets every frame when the sequence changes its size or format.</summary>
    private void FlushForNewSequence()
    {
        CloseFirstField();
        ReleaseAll();
        foreach (var frame in _decodedPictureBuffer.Frames)
        {
            frame.Mark(H264FullStructure.Frame, H264FullReference.Unused);
            frame.NeedsOutput = false;
        }

        _decodedPictureBuffer.Clear();
        _pool.Clear();
        _order.Reset();
    }

    /// <summary>Makes up the frames that a gap in the frame numbers lost (clause 8.2.5.2).</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="frameNumber">The frame number of the picture being started.</param>
    private void FillGaps(H264SequenceParameterSet sequenceParameterSet, int frameNumber)
    {
        var maxFrameNumber = 1 << sequenceParameterSet.Log2MaxFrameNumber;
        if (frameNumber == _previousReferenceFrameNumber || frameNumber == (_previousReferenceFrameNumber + 1) % maxFrameNumber || _decodedPictureBuffer.Frames.Count == 0)
        {
            return;
        }

        var missing = (frameNumber - _previousReferenceFrameNumber - 1 + maxFrameNumber) % maxFrameNumber;
        var keep = Math.Max(sequenceParameterSet.MaxReferenceFrames, 1);
        var unused = (_previousReferenceFrameNumber + 1) % maxFrameNumber;
        for (var index = 0; index < missing; index++)
        {
            if (missing - index <= keep)
            {
                InsertMissingFrame(sequenceParameterSet, unused, maxFrameNumber);
            }
            else
            {
                _order.ComputeMissing(unused, sequenceParameterSet, out _, out _);
            }

            _previousReferenceFrameNumber = unused;
            unused = (unused + 1) % maxFrameNumber;
        }
    }

    /// <summary>Adds a made-up frame as a short-term reference.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="frameNumber">The frame number of the frame.</param>
    /// <param name="maxFrameNumber">The range of frame numbers.</param>
    private void InsertMissingFrame(H264SequenceParameterSet sequenceParameterSet, int frameNumber, int maxFrameNumber)
    {
        _decodedPictureBuffer.ComputeWraps(frameNumber, maxFrameNumber);
        _decodedPictureBuffer.SlideWindow(sequenceParameterSet.MaxReferenceFrames);
        Prune();
        var frame = RentFrame(sequenceParameterSet, frameNumber);
        _order.ComputeMissing(frameNumber, sequenceParameterSet, out var top, out var bottom);
        frame.TopOrder = top;
        frame.BottomOrder = bottom;
        frame.HasTop = true;
        frame.HasBottom = true;
        frame.NonExisting = true;
        frame.CodedAsFrame = true;
        frame.NeedsOutput = false;
        frame.Mark(H264FullStructure.Frame, H264FullReference.ShortTerm);
        var planes = sequenceParameterSet.SeparateColourPlanes ? H264FullFrame.PlaneCount : 1;
        for (var plane = 0; plane < planes; plane++)
        {
            BeginEveryStructure(frame.PicturesOf(plane), sequenceParameterSet);
        }

        _decodedPictureBuffer.Frames.Add(frame);
    }

    /// <summary>Decodes the macroblocks of the slice that was just read.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <exception cref="InvalidDataException">The slice is not valid.</exception>
    private void RunSlice(H264SequenceParameterSet sequenceParameterSet, H264PictureParameterSet pictureParameterSet)
    {
        var frame = RequiredState.Value(_current);
        var plane = sequenceParameterSet.SeparateColourPlanes ? _header.Picture.ColourPlaneIdentifier : 0;
        var picture = frame.PicturesOf(plane)[(int)_structure];
        picture.Slices.Add(DeblockingOf(pictureParameterSet));
        if (_scale is null || !ReferenceEquals(_scaleSource, pictureParameterSet.Scaling))
        {
            _scale = new(pictureParameterSet.Scaling);
            _scaleSource = pictureParameterSet.Scaling;
        }

        var entropy = pictureParameterSet.ContextAdaptiveBinaryArithmeticCoding ? (H264FullEntropy)_slices.ContextAdaptiveBinaryArithmeticCoding : _slices.ContextAdaptiveVariableLengthCoding;
        _slice.Begin(sequenceParameterSet, pictureParameterSet, _header, _scale, picture, frame);
        _slice.Attach(entropy, picture.Slices.Count - 1);
        _slice.TopOrder = frame.TopOrder;
        _slice.BottomOrder = frame.BottomOrder;
        if (!_header.IsIntra)
        {
            _decodedPictureBuffer.BuildLists(_slice, frame, CurrentOrder(frame), sequenceParameterSet.PictureOrderCount.Type == 0);
        }

        _slices.Decode(_slice, _data);
    }

    /// <summary>Gets the deblocking settings of the slice that was just read.</summary>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The settings.</returns>
    private H264FullSliceInfo DeblockingOf(H264PictureParameterSet pictureParameterSet)
    {
        var tail = _header.Tail;
        var isSwitching = _header.SliceType is H264SliceHeader.SwitchingIntra or H264SliceHeader.SwitchingPredicted;
        return new(
            tail.DisableDeblockingFilterIndicator,
            tail.AlphaC0OffsetDividedBy2 << 1,
            tail.BetaOffsetDividedBy2 << 1,
            pictureParameterSet.ChromaQuantiserOffset,
            pictureParameterSet.SecondChromaQuantiserOffset,
            isSwitching);
    }

    /// <summary>Gets the picture order count of the picture being decoded.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The count of the frame, or of its field.</returns>
    private int CurrentOrder(H264FullFrame frame) => _structure switch
    {
        H264FullStructure.Frame => Math.Min(frame.TopOrder, frame.BottomOrder),
        H264FullStructure.Top => frame.TopOrder,
        _ => frame.BottomOrder,
    };

    /// <summary>Finishes the picture being decoded: filters it, marks it and queues its frame for output.</summary>
    private void FinishPicture()
    {
        if (_current is not { } frame || _sequenceParameterSet is not { } sequenceParameterSet)
        {
            return;
        }

        _current = null;
        var planes = sequenceParameterSet.SeparateColourPlanes ? H264FullFrame.PlaneCount : 1;
        for (var plane = 0; plane < planes; plane++)
        {
            var picture = frame.PicturesOf(plane)[(int)_structure];
            _deblocker.Run(frame, picture, sequenceParameterSet, sequenceParameterSet.SeparateColourPlanes ? plane : -1);
        }

        var header = _firstHeader;
        var hadReset = MarkPicture(frame, sequenceParameterSet, header);
        frame.HasTop |= _structure != H264FullStructure.Bottom;
        frame.HasBottom |= _structure != H264FullStructure.Top;
        var leastSignificantBits = header.Picture.PictureOrderCountLeastSignificantBits;
        if (hadReset)
        {
            leastSignificantBits = ResetOrders(frame);
            frame.FrameNumber = 0;
        }

        _order.Finish(header.Picture.FrameNumber, header.NetworkAbstractionLayerReferenceIndicator != 0, hadReset, leastSignificantBits);
        if (header.NetworkAbstractionLayerReferenceIndicator != 0)
        {
            _previousReferenceFrameNumber = hadReset ? 0 : header.Picture.FrameNumber;
        }

        QueueFrame(frame, sequenceParameterSet, hadReset || header.IsInstantaneousDecodingRefresh);
        Prune();
    }

    /// <summary>Marks the finished picture as a reference or not, and applies the marking operations of its header.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="header">The header of the picture's first slice.</param>
    /// <returns>Whether the picture reset the order counts.</returns>
    private bool MarkPicture(H264FullFrame frame, H264SequenceParameterSet sequenceParameterSet, H264SliceHeader header)
    {
        if (header.NetworkAbstractionLayerReferenceIndicator == 0)
        {
            return false;
        }

        if (header.IsInstantaneousDecodingRefresh)
        {
            _decodedPictureBuffer.MarkInstantaneousDecodingRefresh(frame, _structure, header.Marking.LongTermReference);
            return false;
        }

        _decodedPictureBuffer.ComputeWraps(header.Picture.FrameNumber, 1 << sequenceParameterSet.Log2MaxFrameNumber);
        var hadReset = false;
        var markedLong = false;
        if (header.Marking.Adaptive)
        {
            markedLong = _decodedPictureBuffer.Adapt(frame, _structure, header, out hadReset);
        }
        else if (!FirstFieldIsShortTerm(frame))
        {
            _decodedPictureBuffer.SlideWindow(sequenceParameterSet.MaxReferenceFrames);
        }

        if (!markedLong)
        {
            frame.Mark(_structure, H264FullReference.ShortTerm);
        }

        return hadReset;
    }

    /// <summary>Checks whether the picture is a second field whose first field is a short-term reference.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>Whether it is.</returns>
    private bool FirstFieldIsShortTerm(H264FullFrame frame)
    {
        if (_structure == H264FullStructure.Frame)
        {
            return false;
        }

        var first = _structure == H264FullStructure.Top ? H264FullStructure.Bottom : H264FullStructure.Top;
        var hasFirst = first == H264FullStructure.Top ? frame.HasTop : frame.HasBottom;
        return hasFirst && frame.ReferenceOf(first) == H264FullReference.ShortTerm;
    }

    /// <summary>Makes the picture order counts of a picture that reset them relative to the picture itself.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The least significant bits to remember for the next picture's count.</returns>
    private int ResetOrders(H264FullFrame frame)
    {
        if (_structure == H264FullStructure.Frame)
        {
            var reference = Math.Min(frame.TopOrder, frame.BottomOrder);
            frame.TopOrder -= reference;
            frame.BottomOrder -= reference;
            return frame.TopOrder;
        }

        if (_structure == H264FullStructure.Top)
        {
            frame.TopOrder = 0;
            return 0;
        }

        frame.BottomOrder = 0;
        return 0;
    }

    /// <summary>Queues a finished frame, or a first field to wait for its second.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="flushFirst">Whether every frame decoded before leaves first.</param>
    private void QueueFrame(H264FullFrame frame, H264SequenceParameterSet sequenceParameterSet, bool flushFirst)
    {
        if (_structure != H264FullStructure.Frame && !(frame.HasTop && frame.HasBottom))
        {
            _firstField = frame;
            if (flushFirst)
            {
                ReleaseAll();
            }

            return;
        }

        _firstField = null;
        if (flushFirst)
        {
            ReleaseAll();
        }

        frame.NeedsOutput = true;
        _waiting.Add(frame);
        ReleaseOverLimit(sequenceParameterSet);
    }

    /// <summary>Gives out waiting frames until no more wait than the reorder limit allows.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    private void ReleaseOverLimit(H264SequenceParameterSet sequenceParameterSet)
    {
        var limit = sequenceParameterSet.MaxNumberReorderFrames >= 0 ? sequenceParameterSet.MaxNumberReorderFrames : sequenceParameterSet.DecodedPictureBufferFrames;
        while (_waiting.Count > limit)
        {
            ReleaseFirst();
        }
    }

    /// <summary>Queues the frame of a first field that no second field followed.</summary>
    private void CloseFirstField()
    {
        if (_firstField is not { } frame)
        {
            return;
        }

        _firstField = null;
        FillMissingField(frame);
        frame.NeedsOutput = true;
        _waiting.Add(frame);
        ReleaseOverLimit(RequiredState.Value(frame.SequenceParameterSet));
    }

    /// <summary>Gives out the waiting frame that comes first in output order.</summary>
    private void ReleaseFirst()
    {
        var first = 0;
        for (var index = 1; index < _waiting.Count; index++)
        {
            first = _waiting[index].Order < _waiting[first].Order ? index : first;
        }

        var frame = _waiting[first];
        _waiting.RemoveAt(first);
        frame.NeedsOutput = false;
        _ready.Add(H264FullOutput.Convert(frame, _rent));
    }

    /// <summary>Gives out every waiting frame.</summary>
    private void ReleaseAll()
    {
        while (_waiting.Count > 0)
        {
            ReleaseFirst();
        }
    }

    /// <summary>Moves frames that are neither references nor waiting to the pool.</summary>
    private void Prune()
    {
        var frames = _decodedPictureBuffer.Frames;
        for (var index = frames.Count - 1; index >= 0; index--)
        {
            var frame = frames[index];
            if (frame.IsReference || frame.NeedsOutput || ReferenceEquals(frame, _current) || ReferenceEquals(frame, _firstField))
            {
                continue;
            }

            frames.RemoveAt(index);
            _pool.Add(frame);
        }
    }

    /// <summary>Drops the picture being decoded after a failure.</summary>
    private void Abandon()
    {
        if (_current is not { } frame)
        {
            return;
        }

        _current = null;
        if (frame.HasTop != frame.HasBottom)
        {
            _firstField = frame;
            return;
        }

        _ = _decodedPictureBuffer.Frames.Remove(frame);
        _pool.Add(frame);
    }
}
