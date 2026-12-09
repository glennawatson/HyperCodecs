// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp2;
using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Checks the layer 1 and 2 tables: which allocation table each rate picks, and every row of every allocation table.</summary>
public sealed class Mp2TablesTests
{
    /// <summary>The subbands in a table's storage.</summary>
    private const int Subbands = 32;

    /// <summary>The values an allocation code can take in a table row.</summary>
    private const int AllocationValues = 16;

    /// <summary>The tolerance of the comparison of a table value with its formula.</summary>
    private const double Tolerance = 1E-6;

    /// <summary>The scale factor of index 1: the cube root of 4.</summary>
    private const double CubeRootOfFour = 1.5874010519682;

    /// <summary>The power of two the last scale factor is.</summary>
    private const int LastScalefactorExponent = -20;

    /// <summary>Two, the first scale factor.</summary>
    private const double Two = 2;

    /// <summary>The layer the frames of these tests are.</summary>
    private const int LayerTwo = 2;

    /// <summary>The bit rate code of 128 kilobits a second in layer 2 of MPEG 1.</summary>
    private const int Code128 = 8;

    /// <summary>The bit rate code of 384 kilobits a second in layer 2 of MPEG 1.</summary>
    private const int Code384 = 14;

    /// <summary>The kilobits a second of the frames of the kilobits test.</summary>
    private const int Kilobits128 = 128;

    /// <summary>The bytes of a padded frame of 128 kilobits a second at 44.1 kHz.</summary>
    private const int PaddedFrameLength = 418;

    /// <summary>The bytes of the same frame without padding.</summary>
    private const int UnpaddedFrameLength = 417;

    /// <summary>The bytes of one group in a row description.</summary>
    private const int RowGroupLength = 3;

    /// <summary>The mode extensions of joint stereo.</summary>
    private const int Extensions = 4;

    /// <summary>The subbands each step of the mode extension adds to the first shared subband.</summary>
    private const int BoundStep = 4;

    /// <summary>A subband limit below every bound, which the bound is cut to.</summary>
    private const int NarrowLimit = 2;

    /// <summary>The channel mode of joint stereo.</summary>
    private const int Joint = 1;

    /// <summary>The steps of the quantizers in the lowest subbands of the wide tables, for the allocation codes 1 to 15.</summary>
    private static readonly ushort[] LowestWideSteps =
        [0x0003, 0x0007, 0x000F, 0x001F, 0x003F, 0x007F, 0x00FF, 0x01FF, 0x03FF, 0x07FF, 0x0FFF, 0x1FFF, 0x3FFF, 0x7FFF, 0xFFFF];

    /// <summary>The steps of the quantizers in the middle subbands of the wide tables.</summary>
    private static readonly ushort[] MiddleWideSteps =
        [0x0003, 0x0005, 0x0007, 0x0009, 0x000F, 0x001F, 0x003F, 0x007F, 0x00FF, 0x01FF, 0x03FF, 0x07FF, 0x0FFF, 0x1FFF, 0xFFFF];

    /// <summary>The steps of the quantizers of a three bit allocation in the wide tables.</summary>
    private static readonly ushort[] HighThreeBitSteps = [0x0003, 0x0005, 0x0007, 0x0009, 0x000F, 0x001F, 0xFFFF];

    /// <summary>The steps of the quantizers of a two bit allocation in the wide tables.</summary>
    private static readonly ushort[] HighTwoBitSteps = [0x0003, 0x0005, 0xFFFF];

    /// <summary>The steps of the quantizers of a four bit allocation in the low rate tables.</summary>
    private static readonly ushort[] NarrowFourBitSteps =
        [0x0003, 0x0005, 0x0009, 0x000F, 0x001F, 0x003F, 0x007F, 0x00FF, 0x01FF, 0x03FF, 0x07FF, 0x0FFF, 0x1FFF, 0x3FFF, 0x7FFF];

    /// <summary>The steps of the quantizers of a three bit allocation in the low rate tables.</summary>
    private static readonly ushort[] NarrowThreeBitSteps = [0x0003, 0x0005, 0x0009, 0x000F, 0x001F, 0x003F, 0x007F];

    /// <summary>The steps of the quantizers of a four bit allocation in the MPEG 2 table.</summary>
    private static readonly ushort[] LowRateFourBitSteps =
        [0x0003, 0x0005, 0x0007, 0x0009, 0x000F, 0x001F, 0x003F, 0x007F, 0x00FF, 0x01FF, 0x03FF, 0x07FF, 0x0FFF, 0x1FFF, 0x3FFF];

    /// <summary>The steps of the quantizers of a two bit allocation in the MPEG 2 table.</summary>
    private static readonly ushort[] LowRateTwoBitSteps = [0x0003, 0x0005, 0x0009];

    /// <summary>The quantizer steps of each kind of row, in the order the row descriptions number them.</summary>
    private static readonly ushort[][] RowSteps =
    [
        LowestWideSteps, MiddleWideSteps, HighThreeBitSteps, HighTwoBitSteps, NarrowFourBitSteps, NarrowThreeBitSteps, LowRateFourBitSteps, LowRateTwoBitSteps,
    ];

    /// <summary>The rows of the wide tables as groups of: how many rows, the bits of their allocation code, and their kind of row.</summary>
    private static readonly byte[] WideRows = [0x03, 0x04, 0x00, 0x08, 0x04, 0x01, 0x0C, 0x03, 0x02, 0x07, 0x02, 0x03];

    /// <summary>The rows of the low rate tables as groups of: how many rows, the bits of their allocation code, and their kind of row.</summary>
    private static readonly byte[] NarrowRows = [0x02, 0x04, 0x04, 0x0A, 0x03, 0x05];

    /// <summary>The rows of the MPEG 2 table as groups of: how many rows, the bits of their allocation code, and their kind of row.</summary>
    private static readonly byte[] LowRateRows = [0x04, 0x04, 0x06, 0x07, 0x03, 0x05, 0x13, 0x02, 0x07];

    /// <summary>The row descriptions of each table.</summary>
    private static readonly byte[][] TableRows = [WideRows, WideRows, NarrowRows, NarrowRows, LowRateRows];

    /// <summary>Checks which allocation table a frame uses.</summary>
    /// <param name="kilobits">The kilobits a second of the frame.</param>
    /// <param name="channels">The channels.</param>
    /// <param name="sampleRate">The samples a second.</param>
    /// <param name="isLowSampleRate">Whether the frame is MPEG 2.</param>
    /// <param name="table">The expected table.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(128, 2, 44_100, false, 0)]
    [Arguments(112, 2, 44_100, false, 0)]
    [Arguments(160, 2, 44_100, false, 0)]
    [Arguments(192, 2, 44_100, false, 1)]
    [Arguments(384, 2, 44_100, false, 1)]
    [Arguments(192, 2, 48_000, false, 0)]
    [Arguments(384, 2, 48_000, false, 0)]
    [Arguments(160, 1, 48_000, false, 0)]
    [Arguments(96, 1, 44_100, false, 1)]
    [Arguments(64, 2, 44_100, false, 2)]
    [Arguments(96, 2, 44_100, false, 2)]
    [Arguments(32, 1, 48_000, false, 2)]
    [Arguments(96, 2, 32_000, false, 3)]
    [Arguments(48, 1, 32_000, false, 3)]
    [Arguments(160, 2, 24_000, true, 4)]
    [Arguments(8, 1, 16_000, true, 4)]
    public async Task SelectTable_ByRate_PicksTheStandardsTable(int kilobits, int channels, int sampleRate, bool isLowSampleRate, int table) =>
        await Assert.That(Mp2Tables.SelectTable(kilobits, channels, sampleRate, isLowSampleRate)).IsEqualTo(table);

    /// <summary>Checks the subbands and allocation bits of every row of every allocation table against the standard's tables.</summary>
    /// <param name="table">The table: 0 to 3 are B.2a to B.2d of ISO/IEC 11172-3, and 4 is B.1 of ISO/IEC 13818-3.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task AllocationTable_EachRow_HasTheStandardsBitsAndQuantizers(int table)
    {
        var rows = ExpectedRows(table);
        await Assert.That(Mp2Tables.SubbandLimits[table]).IsEqualTo(rows.Count);

        var bits = Mp2Tables.AllocationBits.ToArray();
        var classes = Mp2Tables.AllocationClasses.ToArray();
        for (var subband = 0; subband < rows.Count; subband++)
        {
            var row = rows[subband];
            await Assert.That((int)bits[(table * Subbands) + subband]).IsEqualTo(row.AllocationBits);
            for (var allocation = 1; allocation <= row.Steps.Length; allocation++)
            {
                var quantizationClass = classes[(((table * Subbands) + subband) * AllocationValues) + allocation];
                await Assert.That(Mp2Tables.ClassSteps[quantizationClass]).IsEqualTo(row.Steps[allocation - 1]);
            }
        }
    }

    /// <summary>Checks the bits of each quantization class: grouped classes pack three samples, the others code each sample on its own.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuantizationClasses_HaveTheBitsTheirStepsNeed()
    {
        for (var quantizationClass = 0; quantizationClass < Mp2Tables.ClassSteps.Length; quantizationClass++)
        {
            var steps = (int)Mp2Tables.ClassSteps[quantizationClass];
            var bits = (int)Mp2Tables.ClassBits[quantizationClass];
            var codes = Mp2Tables.IsGrouped(quantizationClass) ? steps * steps * steps : steps;

            await Assert.That(codes).IsLessThanOrEqualTo(1 << bits);
            await Assert.That(codes).IsGreaterThan(1 << (bits - 1));
        }
    }

    /// <summary>Checks the scale factors against their formula, which gives 2 for index 0 and halves every three indexes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Scalefactors_FollowTheFormula()
    {
        var factors = Mp2Tables.Scalefactors.ToArray();

        await Assert.That(factors.Length).IsEqualTo(Mp2Tables.ScalefactorCount);
        await Assert.That((double)factors[0]).IsEqualTo(Two).Within(Tolerance);
        await Assert.That((double)factors[Mp2Tables.Parts]).IsEqualTo(1D).Within(Tolerance);
        await Assert.That((double)factors[1]).IsEqualTo(CubeRootOfFour).Within(Tolerance);
        await Assert.That((double)factors[Mp2Tables.ScalefactorCount - 1]).IsEqualTo(Math.Pow(Two, LastScalefactorExponent)).Within(Tolerance);
    }

    /// <summary>Checks the kilobits of a frame: the header's rate, or for free format the length rounded up.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Kilobits_FixedAndFreeFormat()
    {
        var fixedRate = Mp2TestFrames.Build(new(LayerTwo, MpegVersion.Mpeg1, 0, Code128, 0, 0, false, false, 0, 1));
        var free = Mp2TestFrames.Build(new(LayerTwo, MpegVersion.Mpeg1, 0, 0, 0, 0, false, true, 0, 1), UnpaddedFrameLength);
        _ = Mp3FrameHeader.TryParse(fixedRate, out var fixedHeader);
        _ = Mp3FrameHeader.TryParseFreeFormat(free, out var freeHeader);

        await Assert.That(free.Length).IsEqualTo(PaddedFrameLength);
        await Assert.That(Mp2Tables.Kilobits(fixedHeader, fixedRate.Length)).IsEqualTo(Kilobits128);
        await Assert.That(Mp2Tables.Kilobits(freeHeader, free.Length)).IsEqualTo(Kilobits128);
    }

    /// <summary>Checks the first shared subband of joint stereo, and that other modes share none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BoundOf_JointStereoStepsByFour_OtherModesShareNothing()
    {
        for (var extension = 0; extension < Extensions; extension++)
        {
            _ = Mp3FrameHeader.TryParse(Mp2TestFrames.Build(new(LayerTwo, MpegVersion.Mpeg1, 0, Code384, Joint, extension, false, false, 0, 1)), out var joint);
            await Assert.That(Mp2Tables.BoundOf(joint, Subbands)).IsEqualTo((extension + 1) * BoundStep);
            await Assert.That(Mp2Tables.BoundOf(joint, NarrowLimit)).IsEqualTo(NarrowLimit);
        }

        _ = Mp3FrameHeader.TryParse(Mp2TestFrames.Build(new(LayerTwo, MpegVersion.Mpeg1, 0, Code384, 0, Extensions - 1, false, false, 0, 1)), out var stereo);
        await Assert.That(Mp2Tables.BoundOf(stereo, Subbands)).IsEqualTo(Subbands);
    }

    /// <summary>Lists the rows a table has: how many bits its allocation code takes and the quantizer steps each code gives.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The rows, one for each subband the table codes.</returns>
    private static List<ExpectedRow> ExpectedRows(int table)
    {
        var rows = new List<ExpectedRow>();
        var description = TableRows[table];
        for (var group = 0; group < description.Length; group += RowGroupLength)
        {
            for (var row = 0; row < description[group]; row++)
            {
                rows.Add(new(description[group + 1], RowSteps[description[group + RowGroupLength - 1]]));
            }
        }

        return rows.GetRange(0, Mp2Tables.SubbandLimits[table]);
    }

    /// <summary>What one subband's row of an allocation table holds.</summary>
    /// <param name="AllocationBits">The bits of the allocation code.</param>
    /// <param name="Steps">The quantizer steps of the allocation codes 1 and up.</param>
    private sealed record ExpectedRow(int AllocationBits, ushort[] Steps);
}
