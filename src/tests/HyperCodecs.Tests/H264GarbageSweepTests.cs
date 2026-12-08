// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Decodes slices of many different garbage patterns and checks that each one either decodes or is refused as invalid data, in both engines and both entropy coders.</summary>
public sealed class H264GarbageSweepTests
{
    /// <summary>The number of garbage patterns tried for each kind of stream.</summary>
    private const int Seeds = 160;

    /// <summary>The number of garbage patterns tried for each colour format and kind of stream.</summary>
    private const int FormatSeeds = 40;

    /// <summary>The number of garbage patterns tried for each combination of coding tools and kind of stream.</summary>
    private const int ToolSeeds = 20;

    /// <summary>The kinds of stream: interlaced or not, with macroblock pairs or not, predicting direct blocks from neighbours or not.</summary>
    private static readonly (bool Interlaced, bool Mbaff, bool Spatial)[] Structures =
    [
        (false, false, true),
        (false, false, false),
        (true, false, true),
        (true, false, false),
        (true, true, true),
        (true, true, false),
    ];

    /// <summary>The slice types: P, B, I and SI.</summary>
    private static readonly int[] SliceTypes = [H264TestSlice.PredictedType, H264TestSlice.BidirectionalType, H264TestSlice.IntraType, H264TestSlice.SwitchingIntraType];

    /// <summary>Gets the index of each kind of stream.</summary>
    /// <returns>The indexes.</returns>
    public static IEnumerable<int> StructureIndexes() => Enumerable.Range(0, Structures.Length);

    /// <summary>Gets each combination of coding tools.</summary>
    /// <returns>The combinations.</returns>
    public static IEnumerable<int> ToolIndexes() => Enumerable.Range(0, H264GarbageShape.ToolCount);

    /// <summary>Gets the index of each colour format.</summary>
    /// <returns>The indexes.</returns>
    public static IEnumerable<int> FormatIndexes() => Enumerable.Range(0, H264GarbageShape.FormatCount);

    /// <summary>Checks that garbage never ends in anything but a decoded picture or a refusal as invalid data.</summary>
    /// <param name="index">The index of the kind of stream.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(StructureIndexes))]
    public async Task Decode_Garbage_DecodesOrIsRefusedAsInvalid(int index)
    {
        var (interlaced, mbaff, spatial) = Structures[index];
        var decoded = 0;
        foreach (var sliceType in SliceTypes)
        {
            foreach (var arithmetic in new[] { false, true })
            {
                for (var seed = 0; seed < Seeds; seed++)
                {
                    decoded += Try(new(interlaced, mbaff, spatial, false, 0), sliceType, arithmetic, seed);
                }
            }
        }

        await Assert.That(decoded).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Checks that garbage in the three partitions of a slice never ends in anything but a decoded picture or a refusal as invalid data.</summary>
    /// <param name="index">The index of the kind of stream.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(StructureIndexes))]
    public async Task Decode_PartitionedGarbage_DecodesOrIsRefusedAsInvalid(int index)
    {
        var (interlaced, mbaff, spatial) = Structures[index];
        var decoded = 0;
        foreach (var sliceType in SliceTypes)
        {
            for (var seed = 0; seed < Seeds; seed++)
            {
                decoded += Try(new(interlaced, mbaff, spatial, true, 0), sliceType, false, seed);
            }
        }

        await Assert.That(decoded).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Checks that garbage in every colour format never ends in anything but a decoded picture or a refusal as invalid data.</summary>
    /// <param name="format">The colour format.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(FormatIndexes))]
    public async Task Decode_GarbageInEveryColourFormat_DecodesOrIsRefusedAsInvalid(int format)
    {
        var decoded = 0;
        foreach (var (interlaced, mbaff, spatial) in Structures)
        {
            foreach (var sliceType in SliceTypes)
            {
                foreach (var arithmetic in new[] { false, true })
                {
                    for (var seed = 0; seed < FormatSeeds; seed++)
                    {
                        decoded += Try(new(interlaced, mbaff, spatial, false, format), sliceType, arithmetic, seed);
                    }
                }
            }
        }

        await Assert.That(decoded).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Checks that garbage never ends in anything but a decoded picture or a refusal as invalid data, whatever mix of weights and long-term references the stream has.</summary>
    /// <param name="tools">The coding tools.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(ToolIndexes))]
    public async Task Decode_GarbageWithCodingTools_DecodesOrIsRefusedAsInvalid(int tools)
    {
        var decoded = 0;
        foreach (var (interlaced, mbaff, spatial) in Structures)
        {
            foreach (var sliceType in SliceTypes)
            {
                foreach (var arithmetic in new[] { false, true })
                {
                    for (var seed = 0; seed < ToolSeeds; seed++)
                    {
                        decoded += Try(new(interlaced, mbaff, spatial, false, 0, tools), sliceType, arithmetic, seed);
                    }
                }
            }
        }

        await Assert.That(decoded).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Decodes one garbage slice.</summary>
    /// <param name="shape">The kind of stream.</param>
    /// <param name="sliceType">The slice type.</param>
    /// <param name="arithmetic">Whether the slice data is arithmetic coded.</param>
    /// <param name="seed">The seed of the garbage.</param>
    /// <returns>1 when the slice decoded, otherwise 0.</returns>
    private static int Try(H264GarbageShape shape, int sliceType, bool arithmetic, int seed)
    {
        try
        {
            H264GarbageSliceTests.Decode(shape, sliceType, arithmetic, seed);
            return 1;
        }
        catch (InvalidDataException)
        {
            return 0;
        }
    }
}
