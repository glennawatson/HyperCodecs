// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Decodes a slice of garbage as a field of an interlaced stream with short-term and long-term reference fields and list modification commands.</summary>
public sealed class H264GarbageFieldSweepTests
{
    /// <summary>The number of garbage patterns tried for each kind of slice.</summary>
    private const int Seeds = 400;

    /// <summary>The number of fields in a frame.</summary>
    private const int FieldsPerFrame = 2;

    /// <summary>The number of reference frames, each coded as two fields.</summary>
    private const int ReferenceFrames = 3;

    /// <summary>The picture order count step between frames.</summary>
    private const int OrderStep = 4;

    /// <summary>The seed of the first macroblock of the first field.</summary>
    private const int FirstSeed = 10;

    /// <summary>The most reference frames the sequence allows.</summary>
    private const int MaximumReferences = 16;

    /// <summary>The number of different counts of active references.</summary>
    private const int ReferenceCounts = 4;

    /// <summary>The kind of list modification that subtracts from the picture number.</summary>
    private const int SubtractKind = 1;

    /// <summary>The kind of list modification that adds to the picture number.</summary>
    private const int AddKind = 2;

    /// <summary>The kind of list modification that names a long-term picture.</summary>
    private const int LongKind = 3;

    /// <summary>The number of kinds of list modification.</summary>
    private const int ModificationKinds = 5;

    /// <summary>The number of different numbers a list modification names.</summary>
    private const int NamedNumbers = 6;

    /// <summary>The number of ways the marking of a field is chosen.</summary>
    private const int MarkingKinds = 3;

    /// <summary>The kinds of slice: P or B, then entropy coder.</summary>
    private static readonly (int Type, bool Arithmetic)[] Kinds =
    [
        (H264TestSlice.PredictedType, false),
        (H264TestSlice.PredictedType, true),
        (H264TestSlice.BidirectionalType, false),
        (H264TestSlice.BidirectionalType, true),
    ];

    /// <summary>Gets the index of each kind of slice.</summary>
    /// <returns>The indexes.</returns>
    public static IEnumerable<int> KindIndexes() => Enumerable.Range(0, Kinds.Length);

    /// <summary>Checks that garbage never ends in anything but a decoded field or a refusal as invalid data.</summary>
    /// <param name="index">The index of the kind of slice.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(KindIndexes))]
    public async Task Decode_GarbageFields_DecodesOrIsRefusedAsInvalid(int index)
    {
        var (type, arithmetic) = Kinds[index];
        var decoded = 0;
        for (var seed = 0; seed < Seeds; seed++)
        {
            decoded += Try(type, arithmetic, seed);
        }

        await Assert.That(decoded).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Makes the list modification commands of a seed.</summary>
    /// <param name="seed">The seed.</param>
    /// <returns>The commands, from none to two.</returns>
    private static H264TestCommand[] Modifications(int seed)
    {
        var first = seed % ModificationKinds;
        var number = (seed / ModificationKinds) % NamedNumbers;
        return first switch
        {
            0 => [],
            SubtractKind => [H264TestCommand.SubtractShortTerm(number)],
            AddKind => [H264TestCommand.AddShortTerm(number)],
            LongKind => [H264TestCommand.ByLongTermNumber(number)],
            _ => [H264TestCommand.SubtractShortTerm(number), H264TestCommand.ByLongTermNumber(number >> 1)],
        };
    }

    /// <summary>Makes the marking commands of a reference field of a seed.</summary>
    /// <param name="frame">The frame number.</param>
    /// <param name="bottom">Whether the field is a bottom field.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The commands.</returns>
    private static H264TestCommand[] Marking(int frame, bool bottom, int seed)
    {
        var index = frame - 1;
        return ((seed + frame) % MarkingKinds, bottom) switch
        {
            (1, false) => [H264TestCommand.SetLongTermIndexCount(frame + 1), H264TestCommand.CurrentToLongTerm(index)],
            (1, true) => [H264TestCommand.CurrentToLongTerm(index)],
            (AddKind, true) => [H264TestCommand.SetLongTermIndexCount(frame + 1), H264TestCommand.ShortToLongTerm(0, index), H264TestCommand.CurrentToLongTerm(index)],
            _ => [],
        };
    }

    /// <summary>Makes the NAL units of a field of macroblocks that are not garbage.</summary>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="frame">The frame number.</param>
    /// <param name="bottom">Whether the field is a bottom field.</param>
    /// <param name="seed">The seed of the marking.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] ReferenceField(H264TestSequenceParameterSet sequence, H264TestPictureParameterSet pictureParameterSet, int frame, bool bottom, int seed) => new H264TestSlice
    {
        IsInstantaneousDecodingRefresh = frame == 0 && !bottom,
        FieldPicture = true,
        BottomField = bottom,
        FrameNumber = frame,
        OrderLeastSignificantBits = (frame * OrderStep) + (bottom ? 1 : 0),
        Marking = frame == 0 ? [] : Marking(frame, bottom, seed),
        Macroblocks = H264FullDecoderTests.Seeds(FirstSeed + frame, sequence.FrameMacroblocks / FieldsPerFrame),
    }.Build(sequence, pictureParameterSet);

    /// <summary>Decodes reference fields and then one field of garbage.</summary>
    /// <param name="type">The slice type of the garbage.</param>
    /// <param name="arithmetic">Whether the garbage is arithmetic coded.</param>
    /// <param name="seed">The seed of the garbage.</param>
    /// <returns>1 when the field decoded, otherwise 0.</returns>
    private static int Try(int type, bool arithmetic, int seed)
    {
        var sequence = new H264TestSequenceParameterSet { FrameMacroblocksOnly = false, ProfileIndicator = H264TestSequenceParameterSet.HighProfile, MaxReferenceFrames = MaximumReferences };
        var plain = new H264TestPictureParameterSet();
        var coded = new H264TestPictureParameterSet { Identifier = 1, ContextAdaptiveBinaryArithmeticCoding = arithmetic };
        var packets = new List<byte[][]>();
        for (var frame = 0; frame < ReferenceFrames; frame++)
        {
            packets.Add(ReferenceField(sequence, plain, frame, false, seed));
            packets.Add(ReferenceField(sequence, plain, frame, true, seed));
        }

        var modifications = Modifications(seed);
        var slice = new H264TestSlice
        {
            Type = type,
            FieldPicture = true,
            BottomField = (seed & 1) != 0,
            FrameNumber = ReferenceFrames,
            OrderLeastSignificantBits = (ReferenceFrames * OrderStep) + (seed & 1),
            ActiveReferences = 1 + (seed % ReferenceCounts),
            ActiveReferencesList1 = type == H264TestSlice.BidirectionalType ? 1 + ((seed / ReferenceCounts) % ReferenceCounts) : 0,
            Modifications = modifications,
            ModificationsList1 = modifications,
            DirectSpatial = (seed & ReferenceCounts) != 0,
            RawSliceData = H264GarbageSliceData.Make(seed),
        }.Build(sequence, coded);
        packets.Add([coded.Build(), .. slice]);
        try
        {
            _ = H264TestDecoder.Decode(sequence, plain, [.. packets]);
            return 1;
        }
        catch (InvalidDataException)
        {
            return 0;
        }
    }
}
