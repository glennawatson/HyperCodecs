// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Decodes the same reference pictures before each slice of garbage, with one decoder that is reset between slices.
/// Each garbage packet carries its own picture parameter set, which has a different identifier from the reference pictures' set.
/// </summary>
internal sealed class H264GarbageSliceDecoder : IDisposable
{
    /// <summary>The number of pictures that come before the slice with garbage, so that it has pictures to refer to.</summary>
    private const int ReferencePictures = 4;

    /// <summary>The picture order count step between the pictures.</summary>
    private const int OrderStep = 4;

    /// <summary>The seed of the first macroblock of the first reference picture.</summary>
    private const int FirstSeed = 10;

    /// <summary>The frame number of the picture with the garbage.</summary>
    private const int GarbageFrame = ReferencePictures;

    /// <summary>The picture order count least significant bits of the picture with the garbage.</summary>
    private const int GarbageOrder = ReferencePictures * OrderStep;

    /// <summary>The number of colour planes of 4:4:4 video coded as separate planes.</summary>
    private const int PlaneCount = 3;

    /// <summary>The number of different macroblocks a slice of garbage may start at.</summary>
    private const int FirstMacroblocks = 3;

    /// <summary>The number of disable_deblocking_filter_idc values.</summary>
    private const int DeblockingModes = 3;

    /// <summary>The most reference frames the sequence allows.</summary>
    private const int MaximumReferences = 16;

    /// <summary>The kind of stream.</summary>
    private readonly H264GarbageShape _shape;

    /// <summary>The slice type of the garbage.</summary>
    private readonly int _sliceType;

    /// <summary>The sequence parameter set.</summary>
    private readonly H264TestSequenceParameterSet _sequenceParameterSet;

    /// <summary>The picture parameter set of the garbage slice.</summary>
    private readonly H264TestPictureParameterSet _coded;

    /// <summary>The encoded picture parameter set of the garbage slice.</summary>
    private readonly byte[] _codedBytes;

    /// <summary>The packets of the reference pictures.</summary>
    private readonly MediaPacket[] _references;

    /// <summary>The decoder.</summary>
    private readonly H264.H264Decoder _decoder;

    /// <summary>The pictures the decoder gave, handed back after each decode.</summary>
    private readonly List<VideoFrame> _frames = [];

    /// <summary>Initializes a new instance of the <see cref="H264GarbageSliceDecoder"/> class.</summary>
    /// <param name="shape">The kind of stream.</param>
    /// <param name="sliceType">The slice type.</param>
    /// <param name="arithmeticCoding">Whether the slice data is arithmetic coded.</param>
    internal H264GarbageSliceDecoder(H264GarbageShape shape, int sliceType, bool arithmeticCoding)
    {
        _shape = shape;
        _sliceType = sliceType;
        _sequenceParameterSet = shape.MakeSequence(sliceType == H264TestSlice.SwitchingIntraType || shape.Partitioned, MaximumReferences);
        var plain = new H264TestPictureParameterSet();
        _coded = shape.MakePicture(arithmeticCoding);
        _codedBytes = _coded.Build();
        var pictures = new byte[ReferencePictures][][];
        for (var frame = 0; frame < ReferencePictures; frame++)
        {
            pictures[frame] = ReferencePacket(shape, _sequenceParameterSet, plain, frame);
        }

        _references = H264TestDecoder.MakePackets(pictures);
        _decoder = H264TestDecoder.Create(_sequenceParameterSet, plain);
    }

    /// <inheritdoc/>
    public void Dispose() => _decoder.Dispose();

    /// <summary>Decodes the reference pictures and then a slice of garbage, from a reset decoder.</summary>
    /// <param name="seed">The seed of the garbage.</param>
    /// <exception cref="InvalidDataException">The decoder refused a picture.</exception>
    internal void Decode(int seed) => Decode(seed, null);

    /// <summary>Decodes the reference pictures and then a slice of garbage or of given data, from a reset decoder.</summary>
    /// <param name="seed">The seed of the garbage, which also picks the colour plane, deblocking and first macroblock.</param>
    /// <param name="data">The slice data to decode instead of garbage, or <see langword="null"/>.</param>
    /// <exception cref="InvalidDataException">The decoder refused a picture.</exception>
    internal void Decode(int seed, byte[]? data)
    {
        var isInter = _sliceType is H264TestSlice.PredictedType or H264TestSlice.BidirectionalType;
        var slice = new H264TestSlice
        {
            Type = _sliceType,
            FrameNumber = GarbageFrame,
            OrderLeastSignificantBits = GarbageOrder,
            ActiveReferences = isInter ? ReferencePictures : 0,
            ActiveReferencesList1 = _sliceType == H264TestSlice.BidirectionalType ? ReferencePictures : 0,
            DirectSpatial = _shape.Spatial,
            Weights = _shape.MakeWeights(ReferencePictures),
            Partitioned = _shape.Partitioned,
            ColourPlane = _shape.Format == H264GarbageShape.SeparatePlanes ? seed % PlaneCount : 0,
            DisableDeblocking = seed % DeblockingModes,
            FirstMacroblock = (seed / DeblockingModes) % FirstMacroblocks,
            RawSliceData = data ?? H264GarbageSliceData.Make(seed),
        }.Build(_sequenceParameterSet, _coded);

        _decoder.Reset();
        try
        {
            foreach (var packet in _references)
            {
                _decoder.Decode(packet, _frames);
                H264TestDecoder.Recycle(_decoder, _frames);
            }

            _decoder.Decode(H264TestDecoder.MakePacket([_codedBytes, .. slice], ReferencePictures), _frames);
            _decoder.Flush(_frames);
        }
        finally
        {
            H264TestDecoder.Recycle(_decoder, _frames);
        }
    }

    /// <summary>Makes the NAL units of one reference picture: a slice for each colour plane.</summary>
    /// <param name="shape">The kind of stream.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="plain">The picture parameter set of the reference pictures.</param>
    /// <param name="frame">The frame number.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] ReferencePacket(H264GarbageShape shape, H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet plain, int frame)
    {
        var planes = shape.Format == H264GarbageShape.SeparatePlanes ? PlaneCount : 1;
        var units = new List<byte[]>();
        for (var plane = 0; plane < planes; plane++)
        {
            units.AddRange(
                new H264TestSlice
                {
                    IsInstantaneousDecodingRefresh = frame == 0,
                    FrameNumber = frame,
                    OrderLeastSignificantBits = frame * OrderStep,
                    ColourPlane = plane,
                    LongTermReference = frame == 0 && (shape.Tools & H264GarbageShape.LongTermReferences) != 0,
                    Marking = shape.MakeMarking(frame),
                    Macroblocks = H264FullDecoderTests.Seeds(FirstSeed + frame, sequenceParameterSet.FrameMacroblocks),
                }.Build(sequenceParameterSet, plain));
        }

        return [.. units];
    }
}
