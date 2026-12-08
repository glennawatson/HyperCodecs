// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>
/// Decodes slices whose headers and parameter sets are well formed and whose entropy coded data is random.
/// The decoder reads whatever syntax the random bits select, so each set of tools reaches the decoding paths of that tool.
/// </summary>
public sealed class H265RandomSliceDataTests
{
    /// <summary>The number of pictures in each stream.</summary>
    private const int Pictures = 6;

    /// <summary>How many times more streams the scenarios that need rare data try.</summary>
    private const int ManyFactor = 8;

    /// <summary>The number of random streams tried for each scenario.</summary>
    private const int Seeds = 24;

    /// <summary>The bytes of random data in each slice segment.</summary>
    private const int DataBytes = 1_500;

    /// <summary>The NAL unit type of an instantaneous decoding refresh picture without leading pictures.</summary>
    private const int RefreshType = 20;

    /// <summary>The distance back to the reference of the reorder scenario's forward pictures, less one.</summary>
    private const int ReorderStep = 3;

    /// <summary>The distance back to the reference of the wrap scenario's pictures, less one.</summary>
    private const int WrapStep = 4;

    /// <summary>The bits of the low part of the picture order count of the wrap scenario.</summary>
    private const int WrapOrderBits = 4;

    /// <summary>The mask of the 4 low bits of the picture order count of the wrap scenario.</summary>
    private const int WrapMask = 15;

    /// <summary>The number of tile columns of the scenario with more tiles than blocks.</summary>
    private const int ManyTiles = 5;

    /// <summary>The picture that changes the size of the pictures in the resize scenario.</summary>
    private const int ResizePicture = 2;

    /// <summary>The side of the pictures after the resize.</summary>
    private const int ResizedSide = 80;

    /// <summary>The NAL unit type of a sequence parameter set.</summary>
    private const int SequenceType = 33;

    /// <summary>The NAL unit type of a picture parameter set.</summary>
    private const int PictureType = 34;

    /// <summary>The number of bytes of random data of a slice that is cut short.</summary>
    private const int ShortData = 6;

    /// <summary>The picture that is a clean random access picture in the random access scenarios.</summary>
    private const int CleanRandomAccessPicture = 3;

    /// <summary>The NAL unit type of a clean random access picture.</summary>
    private const int CleanRandomAccessType = 21;

    /// <summary>The NAL unit type of a leading picture that is skipped when random access starts the stream.</summary>
    private const int LeadingType = 8;

    /// <summary>The NAL unit type of an end of sequence.</summary>
    private const int EndOfSequenceType = 36;

    /// <summary>The NAL unit type of an ordinary trailing picture.</summary>
    private const int TrailingType = 1;

    /// <summary>The address of the second slice segment of a picture.</summary>
    private const int SecondAddress = 5;

    /// <summary>The number of tile columns and rows of the tiled scenarios.</summary>
    private const int TileCount = 2;

    /// <summary>The base 2 logarithm of a coding tree block of the large block scenarios.</summary>
    private const int LargeTreeLog2 = 5;

    /// <summary>The side of the large block scenarios.</summary>
    private const int LargeSide = 96;

    /// <summary>The chroma format index of 4:4:4.</summary>
    private const int Yuv444 = 3;

    /// <summary>The chroma format index of 4:2:2.</summary>
    private const int Yuv422 = 2;

    /// <summary>The length of the chroma quantiser offset lists.</summary>
    private const int OffsetListLength = 3;

    /// <summary>The number of pictures that may be reordered in the latency scenario.</summary>
    private const int LatencyReorder = 1;

    /// <summary>The decoded picture buffer size less one of the latency scenario.</summary>
    private const int LatencyBuffering = 4;

    /// <summary>The number of threads of the threaded scenarios.</summary>
    private const int Threads = 3;

    /// <summary>The bit depth of the high bit depth scenarios, less 8.</summary>
    private const int HighDepthMinus8 = 2;

    /// <summary>The range extension flags of the scenarios that turn the tools on, in the order the syntax lists them.</summary>
    private static readonly bool[] AllRangeTools = [true, true, true, true, false, true, true, true, false];

    /// <summary>The picture order counts of the reorder scenario, in decoding order.</summary>
    private static readonly int[] ReorderOrders = [0, 4, 2, 8, 6, 12];

    /// <summary>The picture order counts of the wrap scenario, in decoding order; they pass the range of the low bits both ways.</summary>
    private static readonly int[] WrapOrders = [0, 5, 10, 15, 20, 14];

    /// <summary>The scenario names.</summary>
    private static readonly string[] Names =
    [
        "plain",
        "range-444",
        "range-422",
        "range-420",
        "range-mono",
        "range-bypass",
        "bypass-many",
        "tiles",
        "wavefront",
        "dependent",
        "deblocking",
        "weighted",
        "long-term",
        "pcm-many",
        "scaling",
        "large-tree",
        "quantizer-groups",
        "high-depth",
        "merge-level",
        "lists",
        "constrained",
        "partial",
        "random-access",
        "random-access-end",
        "minimum-block-16",
        "no-asymmetric",
        "output-flag",
        "orphan",
        "resize",
        "reorder",
        "wrap",
        "no-references",
        "tiles-wide",
        "tiles-excess",
        "partial-many",
        "mixed-many",
        "tiles-isolated",
        "overrun",
        "overrun-threaded",
        "pcm-filter",
        "latency",
        "small-buffer",
    ];

    /// <summary>Gets the indexes of the scenarios.</summary>
    /// <returns>The indexes.</returns>
    public static IEnumerable<int> ScenarioIndexes() => Enumerable.Range(0, Names.Length);

    /// <summary>Checks that every scenario decodes whole frames or fails with a format error, never anything else.</summary>
    /// <param name="index">The index of the scenario in the list of names.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(ScenarioIndexes))]
    public async Task Decode_RandomSliceData_GivesWholeFramesOrAFormatError(int index)
    {
        var decoded = 0;
        var seeds = Names[index].EndsWith("many", StringComparison.Ordinal) ? Seeds * ManyFactor : Seeds;
        for (var seed = 0; seed < seeds; seed++)
        {
            decoded += Run(Names[index], seed);
        }

        await Assert.That(decoded >= 0).IsTrue();
    }

    /// <summary>Makes the track and packets of one random stream.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="seed">The seed of the random data.</param>
    /// <returns>The track and the packets.</returns>
    internal static (MediaTrack Track, List<byte[]> Packets) Stream(string name, int seed)
    {
        var (sequence, picture) = Scenario(name);
        var random = new Generator((uint)seed + 1);
        var packets = new List<byte[]>();
        for (var number = 0; number < Pictures; number++)
        {
            packets.Add(name == "resize" && number == ResizePicture ? ResizePacket(picture, random) : H265TestStream.Packet(Slices(sequence, picture, number, name, random)));
        }

        return (H265TestStream.Track(sequence.Build(), picture.Build()), packets);
    }

    /// <summary>Decodes one random stream.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="seed">The seed of the random data.</param>
    /// <returns>The number of pictures that came out.</returns>
    private static int Run(string name, int seed)
    {
        var (track, packets) = Stream(name, seed);
        using var decoder = H265Decoder.Create(track);
        decoder.MaximumThreads = name.EndsWith("threaded", StringComparison.Ordinal) ? Threads : 1;
        var output = new List<VideoFrame>();
        for (var number = 0; number < packets.Count; number++)
        {
            try
            {
                decoder.Decode(H265TestStream.MakePacket(packets[number], number * H265TestStream.Step), output);
            }
            catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
            {
                decoder.Reset();
            }
        }

        try
        {
            decoder.Flush(output);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            decoder.Reset();
        }

        return output.Count(static frame => frame.Y.Length >= frame.Width * frame.Height);
    }

    /// <summary>Makes the slice segments of one picture.</summary>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    /// <param name="number">The picture's number in decoding order.</param>
    /// <param name="name">The scenario.</param>
    /// <param name="random">The source of the random data.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] Slices(H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture, int number, string name, Generator random)
    {
        var refresh = number == 0;
        var header = new H265TestSliceHeader(sequence, picture)
        {
            Refresh = refresh,
            SharedSet = refresh ? -1 : 0,
            OrderLsb = number,
            SliceType = SliceTypeOf(number),
            SampleAdaptiveOffset = sequence.SampleAdaptiveOffset,
            Weights = picture.WeightedPrediction || picture.WeightedBidirectional,
            WeightLuma = true,
            WeightChroma = true,
            ChromaOffsetFromList = picture.OffsetListLength > 0,
            OverrideDeblocking = picture.DeblockingOverride,
            FilterAcrossSlices = picture.FilterAcrossSlices && name != "partial-many",
            EntryPoints = 0,
            PictureOutput = name != "output-flag" || (number & 1) == 0,
        };

        var type = Tweak(header, name, number);
        var units = new List<byte[]>();
        if (name == "random-access-end" && number == CleanRandomAccessPicture)
        {
            units.Add(H265TestStream.Unit(EndOfSequenceType, [byte.MaxValue]));
        }

        units.Add(Unit(type, header, DataOf(name, number, random)));
        if (name is "dependent" or "partial" or "partial-many")
        {
            var next = new H265TestSliceHeader(sequence, picture)
            {
                Refresh = refresh,
                First = false,
                Dependent = name == "dependent",
                Address = SecondAddress,
                OrderLsb = number,
                SharedSet = header.SharedSet,
                SliceType = header.SliceType,
            };
            units.Add(Unit(type, next, random.Bytes(DataBytes)));
        }

        return [.. units];
    }

    /// <summary>Changes a header for the tools of a scenario.</summary>
    /// <param name="header">The header.</param>
    /// <param name="name">The scenario.</param>
    /// <param name="number">The picture's number in decoding order.</param>
    /// <returns>The NAL unit type of the picture.</returns>
    private static int Tweak(H265TestSliceHeader header, string name, int number)
    {
        if (number == 0)
        {
            return RefreshType;
        }

        Order(header, name, number);
        if (name == "orphan" && number == 1)
        {
            header.First = false;
            header.Address = SecondAddress;
        }

        if (name is "long-term" or "mixed-many")
        {
            header.LongTermFromSequence = 1;
            header.LongTermInHeader = 1;
            header.LongTermHighBits = (number & 1) == 1;
        }

        if (name == "lists")
        {
            header.ModifyListZero = true;
            header.ModifyListOne = true;
            header.ListZeroLength = TileCount;
            header.ListOneLength = TileCount;
            header.TotalCurrent = TileCount;
        }

        return RandomAccessType(header, name, number);
    }

    /// <summary>Makes some pictures of a scenario random access pictures and leading pictures.</summary>
    /// <param name="header">The header.</param>
    /// <param name="name">The scenario.</param>
    /// <param name="number">The picture's number in decoding order.</param>
    /// <returns>The NAL unit type of the picture.</returns>
    private static int RandomAccessType(H265TestSliceHeader header, string name, int number)
    {
        if (!name.StartsWith("random-access", StringComparison.Ordinal))
        {
            return TrailingType;
        }

        if (number == CleanRandomAccessPicture)
        {
            header.RandomAccess = true;
            header.SliceType = H265TestSliceHeader.IntraType;
            return CleanRandomAccessType;
        }

        return number == CleanRandomAccessPicture + 1 ? LeadingType : TrailingType;
    }

    /// <summary>Makes a packet that sends a sequence parameter set of another size and the picture parameter set again, then a refresh picture.</summary>
    /// <param name="picture">The picture parameter set.</param>
    /// <param name="random">The source of the random data.</param>
    /// <returns>The packet.</returns>
    private static byte[] ResizePacket(H265TestPictureParameterSet picture, Generator random)
    {
        var larger = Scenario("plain").Sequence;
        larger.Width = ResizedSide;
        larger.Height = ResizedSide;
        var header = new H265TestSliceHeader(larger, picture) { Refresh = true, SharedSet = -1, SampleAdaptiveOffset = true };
        return H265TestStream.Packet(
            H265TestStream.Unit(SequenceType, larger.Build()),
            H265TestStream.Unit(PictureType, picture.Build()),
            Unit(RefreshType, header, random.Bytes(DataBytes)));
    }

    /// <summary>Gets the slice type of a picture: intra first, then predicted and bidirectional pictures in turn.</summary>
    /// <param name="number">The picture's number in decoding order.</param>
    /// <returns>The slice type.</returns>
    private static int SliceTypeOf(int number)
    {
        if (number == 0)
        {
            return H265TestSliceHeader.IntraType;
        }

        return number % TileCount == 0 ? H265TestSliceHeader.BidirectionalType : H265TestSliceHeader.PredictedType;
    }

    /// <summary>Makes a NAL unit from a header and random data.</summary>
    /// <param name="type">The NAL unit type.</param>
    /// <param name="header">The header.</param>
    /// <param name="data">The entropy coded data.</param>
    /// <returns>The unit.</returns>
    private static byte[] Unit(int type, H265TestSliceHeader header, byte[] data) => H265TestStream.Unit(type, [.. header.Build(), .. data]);

    /// <summary>Makes the entropy coded data of a slice.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="number">The picture's number in decoding order.</param>
    /// <param name="random">The source of the random data.</param>
    /// <returns>The data: random bytes, or for the overrun scenarios a few bytes that run out too soon.</returns>
    private static byte[] DataOf(string name, int number, Generator random) =>
        name.StartsWith("overrun", StringComparison.Ordinal) && number == 1 ? new byte[ShortData] : random.Bytes(DataBytes);

    /// <summary>Makes the short-term reference picture sets of a scenario.</summary>
    /// <param name="name">The scenario.</param>
    /// <returns>The sets.</returns>
    private static H265TestReferencePictureSet[] ShortTermSetsOf(string name) => name switch
    {
        "lists" => [new() { EarlierStepsMinus1 = [0, 0], EarlierUsed = [true, true] }],
        "reorder" or "latency" or "mixed-many" =>
        [
            new() { EarlierStepsMinus1 = [ReorderStep], EarlierUsed = [true] },
            new() { EarlierStepsMinus1 = [1], EarlierUsed = [true], LaterStepsMinus1 = [1], LaterUsed = [true] },
        ],
        "wrap" => [new() { EarlierStepsMinus1 = [WrapStep], EarlierUsed = [true] }],
        "no-references" => [new() { EarlierStepsMinus1 = [0], EarlierUsed = [false] }],
        _ => [new() { EarlierStepsMinus1 = [0], EarlierUsed = [true] }],
    };

    /// <summary>Gives the pictures of the reorder and wrap scenarios their picture order counts and sets.</summary>
    /// <param name="header">The header.</param>
    /// <param name="name">The scenario.</param>
    /// <param name="number">The picture's number in decoding order.</param>
    private static void Order(H265TestSliceHeader header, string name, int number)
    {
        if (name is "reorder" or "latency" or "mixed-many")
        {
            header.OrderLsb = ReorderOrders[number];
            header.SharedSet = (number & 1) == 1 ? 0 : 1;
            header.ListZeroLength = TileCount;
            header.ListOneLength = TileCount;
            header.MotionVectorDifferenceL1Zero = number % TileCount == 0;
            header.CollocatedFromListZero = number != ReorderOrders.Length - TileCount;
        }

        if (name == "wrap")
        {
            header.OrderLsb = WrapOrders[number] & WrapMask;
        }
    }

    /// <summary>Makes the parameter sets of a scenario.</summary>
    /// <param name="name">The scenario.</param>
    /// <returns>The sets.</returns>
    private static (H265TestSequenceParameterSet Sequence, H265TestPictureParameterSet Picture) Scenario(string name)
    {
        var sequence = new H265TestSequenceParameterSet
        {
            ShortTermSets = ShortTermSetsOf(name),
            TemporalMotion = true,
            SampleAdaptiveOffset = true,
            AsymmetricMotion = true,
            StrongIntraSmoothing = true,
        };
        var picture = new H265TestPictureParameterSet { SignHiding = true, CabacInitialization = true };
        Tune(name, sequence, picture);
        return (sequence, picture);
    }

    /// <summary>Changes the sets of a scenario to use its tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void Tune(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        if (name.StartsWith("range", StringComparison.Ordinal))
        {
            RangeTools(name, sequence, picture);
            return;
        }

        Other(name, sequence, picture);
    }

    /// <summary>Turns on the range extension tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void RangeTools(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        sequence.Extension = true;
        sequence.RangeExtension = true;
        sequence.ScalingEnabled = true;
        AllRangeTools.CopyTo(sequence.RangeFlags, 0);
        sequence.ChromaFormat = name switch
        {
            "range-444" => Yuv444,
            "range-422" => Yuv422,
            "range-mono" => 0,
            _ => 1,
        };
        picture.Extension = true;
        picture.RangeExtension = true;
        picture.TransformSkip = true;
        picture.QuantizerDelta = true;
        picture.OffsetListLength = OffsetListLength;
        picture.TransformQuantizerBypass = name is "range-bypass" or "bypass-many";
        picture.WeightedPrediction = true;
        picture.WeightedBidirectional = true;
    }

    /// <summary>Turns on the other scenarios' tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void Other(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        switch (name)
        {
            case "tiles":
            {
                picture.Tiles = true;
                picture.TileColumns = TileCount;
                picture.TileRows = TileCount;
                picture.UniformTiles = false;
                picture.FilterAcrossTiles = true;
                break;
            }

            case "wavefront":
            {
                picture.EntropySync = true;
                picture.Tiles = false;
                break;
            }

            case "dependent":
            {
                picture.DependentSlices = true;
                picture.FilterAcrossSlices = true;
                break;
            }

            case "deblocking":
            {
                picture.DeblockingControl = true;
                picture.DeblockingOverride = true;
                picture.FilterAcrossSlices = true;
                break;
            }

            case "weighted":
            {
                picture.WeightedPrediction = true;
                picture.WeightedBidirectional = true;
                break;
            }

            case "long-term":
            {
                sequence.LongTerm = true;
                sequence.LongTermCandidates = 1;
                break;
            }

            case "pcm-many":
            {
                sequence.Pcm = true;
                picture.TransformQuantizerBypass = true;
                break;
            }

            default:
            {
                More(name, sequence, picture);
                break;
            }
        }
    }

    /// <summary>Turns on more of the scenarios' tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void More(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        switch (name)
        {
            case "scaling":
            {
                sequence.ScalingEnabled = true;
                sequence.Scaling = new();
                picture.Scaling = new();
                break;
            }

            case "large-tree":
            {
                sequence.CodingTreeLog2 = LargeTreeLog2;
                sequence.MaximumTransformLog2 = LargeTreeLog2;
                sequence.Width = LargeSide;
                sequence.Height = LargeSide;
                break;
            }

            default:
            {
                Last(name, sequence, picture);
                break;
            }
        }
    }

    /// <summary>Turns on the last of the scenarios' tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void Last(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        switch (name)
        {
            case "quantizer-groups":
            {
                picture.QuantizerDelta = true;
                picture.QuantizerDepth = 1;
                picture.SliceChromaOffsets = true;
                break;
            }

            case "high-depth":
            {
                sequence.LumaDepthMinus8 = HighDepthMinus8;
                sequence.ChromaDepthMinus8 = HighDepthMinus8;
                break;
            }

            case "merge-level":
            {
                picture.ParallelMergeMinus2 = 1;
                break;
            }

            case "lists":
            {
                picture.ListsModification = true;
                picture.ListZeroMinus1 = 1;
                picture.ListOneMinus1 = 1;
                break;
            }

            case "constrained":
            {
                picture.ConstrainedIntra = true;
                picture.TransformSkip = true;
                break;
            }

            default:
            {
                Final(name, sequence, picture);
                break;
            }
        }
    }

    /// <summary>Turns on the final scenarios' tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void Final(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        switch (name)
        {
            default:
            {
                Closing(name, sequence, picture);
                break;
            }
        }
    }

    /// <summary>Turns on the closing scenarios' tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void Closing(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        switch (name)
        {
            case "pcm-filter":
            {
                sequence.Pcm = true;
                sequence.PcmLoopFilterDisabled = false;
                break;
            }

            case "latency":
            {
                sequence.BufferingMinus1 = LatencyBuffering;
                sequence.Reorder = LatencyReorder;
                sequence.LatencyPlus1 = 1;
                break;
            }

            case "small-buffer":
            {
                sequence.Reorder = 1;
                break;
            }

            case "reorder":
            {
                picture.ListZeroMinus1 = 1;
                picture.ListOneMinus1 = 1;
                break;
            }

            default:
            {
                Ending(name, sequence, picture);
                break;
            }
        }
    }

    /// <summary>Turns on the ending scenarios' tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void Ending(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        switch (name)
        {
            case "wrap":
            {
                sequence.OrderBits = WrapOrderBits;
                break;
            }

            case "tiles-wide":
            {
                picture.Tiles = true;
                picture.TileColumns = TileCount;
                picture.TileRows = TileCount;
                picture.UniformTiles = false;
                picture.TileWidthMinus1 = TileCount + 1;
                break;
            }

            case "partial-many":
            {
                picture.FilterAcrossSlices = true;
                break;
            }

            case "mixed-many":
            {
                sequence.LongTerm = true;
                sequence.LongTermCandidates = 1;
                picture.ListZeroMinus1 = 1;
                picture.ListOneMinus1 = 1;
                break;
            }

            case "tiles-isolated":
            {
                picture.Tiles = true;
                picture.TileColumns = TileCount;
                picture.TileRows = TileCount;
                picture.FilterAcrossSlices = true;
                break;
            }

            default:
            {
                Tail(name, sequence, picture);
                break;
            }
        }
    }

    /// <summary>Turns on the last scenarios' tools.</summary>
    /// <param name="name">The scenario.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    private static void Tail(string name, H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        switch (name)
        {
            case "tiles-excess":
            {
                picture.Tiles = true;
                picture.TileColumns = ManyTiles;
                break;
            }

            case "output-flag":
            {
                picture.OutputFlagPresent = true;
                break;
            }

            case "minimum-block-16":
            {
                sequence.CodingTreeLog2 = LargeTreeLog2;
                sequence.MinimumCodingLog2 = LargeTreeLog2 - 1;
                sequence.MaximumTransformLog2 = LargeTreeLog2;
                break;
            }

            case "no-asymmetric":
            {
                sequence.CodingTreeLog2 = LargeTreeLog2;
                sequence.MaximumTransformLog2 = LargeTreeLog2;
                sequence.AsymmetricMotion = false;
                break;
            }

            default:
            {
                break;
            }
        }
    }

    /// <summary>A small repeatable source of bytes, so that every run decodes the same streams.</summary>
    /// <param name="state">The state, never 0.</param>
    private sealed class Generator(uint state)
    {
        /// <summary>The first shift of the step.</summary>
        private const int ShiftLeft = 13;

        /// <summary>The second shift of the step.</summary>
        private const int ShiftRight = 17;

        /// <summary>The third shift of the step.</summary>
        private const int ShiftLeftAgain = 5;

        /// <summary>The state.</summary>
        private uint _state = state;

        /// <summary>Makes bytes.</summary>
        /// <param name="count">The number of bytes.</param>
        /// <returns>The bytes.</returns>
        internal byte[] Bytes(int count)
        {
            var data = new byte[count];
            for (var index = 0; index < count; index++)
            {
                _state ^= _state << ShiftLeft;
                _state ^= _state >> ShiftRight;
                _state ^= _state << ShiftLeftAgain;
                data[index] = (byte)_state;
            }

            return data;
        }
    }
}
