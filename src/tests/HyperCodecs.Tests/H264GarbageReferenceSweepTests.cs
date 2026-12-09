// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Decodes garbage P slices that happen to decode, and then garbage B slices that refer to them, so that the motion of the reference pictures is used for direct prediction.</summary>
public sealed class H264GarbageReferenceSweepTests
{
    /// <summary>The number of garbage patterns tried for each kind of stream.</summary>
    private const int Seeds = 90;

    /// <summary>The number of garbage P pictures that follow the first picture.</summary>
    private const int PredictedPictures = 3;

    /// <summary>The picture order count step between the pictures.</summary>
    private const int OrderStep = 4;

    /// <summary>The seed of the first macroblock of the first picture.</summary>
    private const int FirstSeed = 10;

    /// <summary>The number of disable_deblocking_filter_idc values.</summary>
    private const int DeblockingModes = 3;

    /// <summary>The most reference frames the sequence allows.</summary>
    private const int MaximumReferences = 16;

    /// <summary>The seed spread between the pictures of one stream.</summary>
    private const int PictureSpread = 7919;

    /// <summary>The kinds of stream: interlaced or not, with macroblock pairs or not, predicting direct blocks from neighbours or not, and arithmetic coded or not.</summary>
    private static readonly (bool Interlaced, bool Mbaff, bool Spatial, bool Arithmetic)[] Structures =
    [
        (false, false, false, false),
        (false, false, false, true),
        (true, false, false, false),
        (true, false, false, true),
        (true, true, false, false),
        (true, true, false, true),
        (true, true, true, false),
        (true, true, true, true),
        (true, false, true, true),
    ];

    /// <summary>Gets the index of each kind of stream.</summary>
    /// <returns>The indexes.</returns>
    public static IEnumerable<int> StructureIndexes() => Enumerable.Range(0, Structures.Length);

    /// <summary>Checks that garbage in a progressive stream whose direct prediction works on 4x4 blocks decodes or is refused as invalid.</summary>
    /// <param name="arithmetic">Whether the garbage is arithmetic coded.</param>
    /// <param name="spatial">Whether direct blocks are predicted from neighbours.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task Decode_WithoutEightByEightInference_DecodesOrIsRefusedAsInvalid(bool arithmetic, bool spatial)
    {
        var decoded = 0;
        for (var seed = 0; seed < Seeds; seed++)
        {
            decoded += Run(false, false, spatial, arithmetic, seed, false);
        }

        await Assert.That(decoded).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Checks that garbage never ends in anything but a decoded picture or a refusal as invalid data.</summary>
    /// <param name="index">The index of the kind of stream.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(StructureIndexes))]
    public async Task Decode_BidirectionalGarbageAfterPredictedGarbage_DecodesOrIsRefusedAsInvalid(int index)
    {
        var (interlaced, mbaff, spatial, arithmetic) = Structures[index];
        var decoded = 0;
        for (var seed = 0; seed < Seeds; seed++)
        {
            decoded += Run(interlaced, mbaff, spatial, arithmetic, seed);
        }

        await Assert.That(decoded).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Decodes a first picture, garbage P pictures and a garbage B picture.</summary>
    /// <param name="interlaced">Whether the stream is interlaced.</param>
    /// <param name="mbaff">Whether macroblock pairs may be field or frame coded.</param>
    /// <param name="spatial">Whether direct blocks are predicted from neighbours.</param>
    /// <param name="arithmetic">Whether the garbage is arithmetic coded.</param>
    /// <param name="seed">The seed of the garbage.</param>
    /// <param name="inference">Whether direct prediction works on 8x8 blocks.</param>
    /// <returns>The number of garbage pictures that decoded.</returns>
    private static int Run(bool interlaced, bool mbaff, bool spatial, bool arithmetic, int seed, bool inference = true)
    {
        var sequence = new H264TestSequenceParameterSet
        {
            FrameMacroblocksOnly = !interlaced,
            MacroblockAdaptiveFrameField = mbaff,
            ProfileIndicator = H264TestSequenceParameterSet.HighProfile,
            MaxReferenceFrames = MaximumReferences,
            DirectEightByEightInference = inference,
        };
        var plain = new H264TestPictureParameterSet();
        var coded = new H264TestPictureParameterSet { Identifier = 1, ContextAdaptiveBinaryArithmeticCoding = arithmetic };
        using var decoder = H264TestDecoder.Create(sequence, plain);
        var output = new List<VideoFrame>();
        var first = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = H264FullDecoderTests.Seeds(FirstSeed, sequence.FrameMacroblocks) };
        decoder.Decode(H264TestDecoder.MakePacket(first.Build(sequence, plain), 0), output);
        var decoded = 0;
        for (var picture = 1; picture <= PredictedPictures; picture++)
        {
            decoded += Garbage(decoder, output, coded, sequence, (H264TestSlice.PredictedType, picture, spatial), (seed * PictureSpread) + picture);
        }

        decoded += Garbage(decoder, output, coded, sequence, (H264TestSlice.BidirectionalType, PredictedPictures + 1, spatial), seed);
        return decoded;
    }

    /// <summary>Decodes one garbage picture.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="output">Receives the frames.</param>
    /// <param name="coded">The picture parameter set the garbage uses.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="kind">The slice type, the frame number and whether direct blocks are predicted from neighbours.</param>
    /// <param name="seed">The seed of the garbage.</param>
    /// <returns>1 when the picture decoded, otherwise 0.</returns>
    private static int Garbage(
        H264Decoder decoder,
        List<VideoFrame> output,
        H264TestPictureParameterSet coded,
        H264TestSequenceParameterSet sequence,
        (int Type, int Frame, bool Spatial) kind,
        int seed)
    {
        var slice = new H264TestSlice
        {
            Type = kind.Type,
            FrameNumber = kind.Frame,
            OrderLeastSignificantBits = kind.Frame * OrderStep,
            ActiveReferences = kind.Frame,
            ActiveReferencesList1 = kind.Type == H264TestSlice.BidirectionalType ? kind.Frame : 0,
            DirectSpatial = kind.Spatial,
            DisableDeblocking = seed % DeblockingModes,
            RawSliceData = H264GarbageSliceData.Make(seed),
        }.Build(sequence, coded);
        try
        {
            decoder.Decode(H264TestDecoder.MakePacket([coded.Build(), .. slice], kind.Frame), output);
            return 1;
        }
        catch (InvalidDataException)
        {
            return 0;
        }
    }
}
