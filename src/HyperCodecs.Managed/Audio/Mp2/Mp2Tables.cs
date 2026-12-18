// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp3;

namespace HyperCodecs.Mp2;

/// <summary>
/// The tables of MPEG audio layers 1 and 2: the allocation tables of ISO/IEC 11172-3 B.2a to B.2d and ISO/IEC 13818-3 B.1, the quantization
/// classes, and the scale factors. None of them changes after it is built.
/// </summary>
internal static class Mp2Tables
{
    /// <summary>The subbands the polyphase filter splits the sound into.</summary>
    internal const int Subbands = 32;

    /// <summary>The time steps in a layer 1 frame.</summary>
    internal const int Layer1Steps = 12;

    /// <summary>The time steps in a layer 2 frame, which has three parts of twelve.</summary>
    internal const int Layer2Steps = 36;

    /// <summary>The subband samples one channel holds, which is the most a frame has.</summary>
    internal const int ChannelSamples = Layer2Steps * Subbands;

    /// <summary>The time steps one group of three samples covers.</summary>
    internal const int GroupSteps = 3;

    /// <summary>The time steps in a part of a layer 2 frame.</summary>
    internal const int PartSteps = 12;

    /// <summary>The parts in a layer 2 frame, each with its own scale factor.</summary>
    internal const int Parts = 3;

    /// <summary>The most channels in a frame.</summary>
    internal const int MostChannels = 2;

    /// <summary>The number of allocation tables.</summary>
    internal const int TableCount = 5;

    /// <summary>The values an allocation can take in a table, which is the most a four bit code holds.</summary>
    internal const int AllocationValues = 16;

    /// <summary>The bits of an allocation code in layer 1.</summary>
    internal const int Layer1AllocationBits = 4;

    /// <summary>The bits of a scale factor.</summary>
    internal const int ScalefactorBits = 6;

    /// <summary>The bits of the scale factor selection code of layer 2.</summary>
    internal const int SelectionBits = 2;

    /// <summary>The allocation code of layer 1 that is not allowed.</summary>
    internal const int Layer1InvalidAllocation = 15;

    /// <summary>The first subband of the shared region in joint stereo, for every step of the mode extension.</summary>
    internal const int BoundStep = 4;

    /// <summary>The number of scale factor indexes, which a six bit code holds. The standard does not use index 63 but encoders have written it.</summary>
    internal const int ScalefactorCount = 64;

    /// <summary>The scale factors, 2 to the power of 1 less a third of the index.</summary>
    internal static readonly ReadOnlyMemory<float> Scalefactors = BuildScalefactors();

    /// <summary>The bits of the allocation code of each subband in each table, 32 for each table.</summary>
    internal static readonly ReadOnlyMemory<byte> AllocationBits = BuildAllocation(true);

    /// <summary>The quantization class of each allocation code, 16 for each subband of each table.</summary>
    internal static readonly ReadOnlyMemory<byte> AllocationClasses = BuildAllocation(false);

    /// <summary>The factor of each quantization class that turns a whole number code into a fraction: two over the number of steps.</summary>
    internal static readonly ReadOnlyMemory<float> LevelScales = BuildLevelScales();

    /// <summary>The kilobits a second for each channel from which the wide tables are used.</summary>
    private const int HighChannelRate = 56;

    /// <summary>The kilobits a second for each channel up to which the low rate tables are used.</summary>
    private const int LowChannelRate = 48;

    /// <summary>The kilobits a second for each channel from which the 30 subband table is used, except at 48 kHz.</summary>
    private const int WideChannelRate = 96;

    /// <summary>The kilobits a second for each channel up to which the 27 subband table is used.</summary>
    private const int MiddleChannelRateLimit = 80;

    /// <summary>The sample rate whose tables are chosen differently.</summary>
    private const int Rate48000 = 48_000;

    /// <summary>The sample rate of the narrowest table.</summary>
    private const int Rate32000 = 32_000;

    /// <summary>The wide table with 27 subbands.</summary>
    private const int TableB2a = 0;

    /// <summary>The wide table with 30 subbands.</summary>
    private const int TableB2b = 1;

    /// <summary>The low rate table with 8 subbands.</summary>
    private const int TableB2c = 2;

    /// <summary>The low rate table with 12 subbands.</summary>
    private const int TableB2d = 3;

    /// <summary>The table of the low sampling frequencies of MPEG 2.</summary>
    private const int TableLowSampleRate = 4;

    /// <summary>The classes of 3, 5 and 9 steps, as a mask of class numbers.</summary>
    private const int GroupedClassMask = 0x000B;

    /// <summary>The bits a kilobit holds.</summary>
    private const int Kilo = 1_000;

    /// <summary>The factor of the length of a layer 2 frame in bytes: 1152 samples over 8 bits.</summary>
    private const int Layer2LengthFactor = 144;

    /// <summary>Two, the base of the scale factors and the numerator of a level.</summary>
    private const double Two = 2;

    /// <summary>Three, the steps of a scale factor in each octave.</summary>
    private const double ScalefactorStepsPerOctave = 3;

    /// <summary>The bits of the widest allocation code.</summary>
    private const int FourBitAllocation = 4;

    /// <summary>The bits of a middle allocation code.</summary>
    private const int ThreeBitAllocation = 3;

    /// <summary>The bits of the narrowest allocation code.</summary>
    private const int TwoBitAllocation = 2;

    /// <summary>Gets the number of steps of the quantizer of each quantization class.</summary>
    internal static ReadOnlySpan<ushort> ClassSteps =>
    [
        0x0003, 0x0005, 0x0007, 0x0009, 0x000F, 0x001F, 0x003F, 0x007F, 0x00FF, 0x01FF, 0x03FF, 0x07FF, 0x0FFF, 0x1FFF, 0x3FFF, 0x7FFF, 0xFFFF,
    ];

    /// <summary>Gets the bits that code one sample, or three grouped samples, of each quantization class.</summary>
    internal static ReadOnlySpan<byte> ClassBits =>
        [0x05, 0x07, 0x03, 0x0A, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10];

    /// <summary>Gets the quantization class of a layer 1 sample for each count of bits, 2 to 15.</summary>
    internal static ReadOnlySpan<byte> Layer1Classes =>
        [0x00, 0x00, 0x00, 0x02, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];

    /// <summary>Gets the subbands each allocation table codes: ISO/IEC 11172-3 B.2a to B.2d, then ISO/IEC 13818-3 B.1.</summary>
    internal static ReadOnlySpan<byte> SubbandLimits => [0x1B, 0x1E, 0x08, 0x0C, 0x1E];

    /// <summary>Gets the quantization classes of the wide tables for a four bit code of the lowest subbands.</summary>
    private static ReadOnlySpan<byte> LowestWideProfile =>
        [0x00, 0x02, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10];

    /// <summary>Gets the quantization classes of the wide tables for a four bit code of the middle subbands.</summary>
    private static ReadOnlySpan<byte> MiddleWideProfile =>
        [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x10];

    /// <summary>Gets the quantization classes of a three bit code that reaches class 16.</summary>
    private static ReadOnlySpan<byte> HighThreeBitProfile => [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x10];

    /// <summary>Gets the quantization classes of a two bit code that reaches class 16.</summary>
    private static ReadOnlySpan<byte> HighTwoBitProfile => [0x00, 0x01, 0x10];

    /// <summary>Gets the quantization classes of the four bit code of the low rate tables.</summary>
    private static ReadOnlySpan<byte> NarrowFourBitProfile =>
        [0x00, 0x01, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];

    /// <summary>Gets the quantization classes of the three bit code of the low rate tables.</summary>
    private static ReadOnlySpan<byte> NarrowThreeBitProfile => [0x00, 0x01, 0x03, 0x04, 0x05, 0x06, 0x07];

    /// <summary>Gets the quantization classes of the four bit code of the MPEG 2 table.</summary>
    private static ReadOnlySpan<byte> LowRateFourBitProfile =>
        [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E];

    /// <summary>Gets the quantization classes of the two bit code of the MPEG 2 table.</summary>
    private static ReadOnlySpan<byte> LowRateTwoBitProfile => [0x00, 0x01, 0x03];

    /// <summary>Picks the allocation table of a layer 2 frame.</summary>
    /// <param name="bitRateKilobits">The kilobits a second of the whole frame.</param>
    /// <param name="channels">The channels in the frame.</param>
    /// <param name="sampleRate">The samples a second.</param>
    /// <param name="isLowSampleRate">Whether the frame is MPEG 2 or 2.5, which has its own table.</param>
    /// <returns>The table, 0 to 4.</returns>
    internal static int SelectTable(int bitRateKilobits, int channels, int sampleRate, bool isLowSampleRate)
    {
        if (isLowSampleRate)
        {
            return TableLowSampleRate;
        }

        var channelRate = bitRateKilobits / channels;
        if ((sampleRate == Rate48000 && channelRate >= HighChannelRate) || channelRate is >= HighChannelRate and <= MiddleChannelRateLimit)
        {
            return TableB2a;
        }

        if (sampleRate != Rate48000 && channelRate >= WideChannelRate)
        {
            return TableB2b;
        }

        return sampleRate != Rate32000 && channelRate <= LowChannelRate ? TableB2c : TableB2d;
    }

    /// <summary>Gets the kilobits a second of a frame. A free format frame has no bit rate in its header, so it is worked out from the frame's length and rounded up.</summary>
    /// <param name="header">The frame header.</param>
    /// <param name="frameLength">The bytes in the frame.</param>
    /// <returns>The kilobits a second.</returns>
    internal static int Kilobits(in Mp3FrameHeader header, int frameLength)
    {
        if (!header.IsFreeFormat)
        {
            return header.BitRate / Kilo;
        }

        var unpaddedBytes = frameLength - (header.HasPadding ? header.PaddingBytes : 0);
        const long unit = (long)Layer2LengthFactor * Kilo;
        return (int)((((long)unpaddedBytes * header.SampleRate) + unit - 1) / unit);
    }

    /// <summary>Gets the first subband whose samples the two channels share.</summary>
    /// <param name="header">The frame header.</param>
    /// <param name="subbandLimit">The number of subbands the frame codes.</param>
    /// <returns>The subband: the limit unless the frame is joint stereo, where the mode extension gives 4, 8, 12 or 16.</returns>
    internal static int BoundOf(in Mp3FrameHeader header, int subbandLimit) =>
        header.ChannelMode == Mp3FrameHeader.JointStereoMode ? Math.Min((header.ModeExtension + 1) * BoundStep, subbandLimit) : subbandLimit;

    /// <summary>Tells whether the three samples of a quantization class are coded together in one code.</summary>
    /// <param name="quantizationClass">The class.</param>
    /// <returns>Whether the class is grouped: the classes of 3, 5 and 9 steps.</returns>
    internal static bool IsGrouped(int quantizationClass) => ((GroupedClassMask >> quantizationClass) & 1) != 0;

    /// <summary>Builds the scale factors.</summary>
    /// <returns>The scale factors, with a zero where the index is not allowed.</returns>
    private static float[] BuildScalefactors()
    {
        var factors = new float[ScalefactorCount];
        for (var index = 0; index < factors.Length; index++)
        {
            factors[index] = (float)Math.Pow(Two, 1 - (index / ScalefactorStepsPerOctave));
        }

        return factors;
    }

    /// <summary>Builds the factors that turn the whole number codes of each class into fractions.</summary>
    /// <returns>The factors.</returns>
    private static float[] BuildLevelScales()
    {
        var steps = ClassSteps;
        var scales = new float[steps.Length];
        for (var index = 0; index < scales.Length; index++)
        {
            scales[index] = (float)(Two / steps[index]);
        }

        return scales;
    }

    /// <summary>Builds one of the two allocation tables.</summary>
    /// <param name="bitsOnly">Whether to build the bits of each subband's allocation code rather than the classes.</param>
    /// <returns>The table.</returns>
    private static byte[] BuildAllocation(bool bitsOnly)
    {
        var rowWidth = bitsOnly ? 1 : AllocationValues;
        var table = new byte[TableCount * Subbands * rowWidth];
        var writer = new AllocationWriter(table, rowWidth, bitsOnly);
        FillWide(ref writer, TableB2a);
        FillWide(ref writer, TableB2b);
        FillNarrow(ref writer, TableB2c);
        FillNarrow(ref writer, TableB2d);
        FillLowRate(ref writer);
        return table;
    }

    /// <summary>Fills a table of the wide family: 4 and 4 and 4 bit rows, then 3 bit rows, then 2 bit rows.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="table">The table, 0 or 1.</param>
    private static void FillWide(ref AllocationWriter writer, int table)
    {
        const int lowestRows = 3;
        const int middleRows = 8;
        const int threeBitRows = 12;
        const int twoBitRows = 7;
        writer.Start(table);
        writer.Rows(lowestRows, FourBitAllocation, LowestWideProfile);
        writer.Rows(middleRows, FourBitAllocation, MiddleWideProfile);
        writer.Rows(threeBitRows, ThreeBitAllocation, HighThreeBitProfile);
        writer.Rows(twoBitRows, TwoBitAllocation, HighTwoBitProfile);
    }

    /// <summary>Fills a table of the low rate family: two four bit rows and then three bit rows, with 2 bit rows for table 3's tail.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="table">The table, 2 or 3.</param>
    private static void FillNarrow(ref AllocationWriter writer, int table)
    {
        const int fourBitRows = 2;
        const int shortThreeBitRows = 6;
        const int longThreeBitRows = 10;
        writer.Start(table);
        writer.Rows(fourBitRows, FourBitAllocation, NarrowFourBitProfile);
        writer.Rows(table == TableB2c ? shortThreeBitRows : longThreeBitRows, ThreeBitAllocation, NarrowThreeBitProfile);
    }

    /// <summary>Fills the table of the low sampling frequencies.</summary>
    /// <param name="writer">The writer.</param>
    private static void FillLowRate(ref AllocationWriter writer)
    {
        const int fourBitRows = 4;
        const int threeBitRows = 7;
        const int twoBitRows = 19;
        writer.Start(TableLowSampleRate);
        writer.Rows(fourBitRows, FourBitAllocation, LowRateFourBitProfile);
        writer.Rows(threeBitRows, ThreeBitAllocation, NarrowThreeBitProfile);
        writer.Rows(twoBitRows, TwoBitAllocation, LowRateTwoBitProfile);
    }

    /// <summary>Writes the rows of an allocation table one group at a time.</summary>
    private ref struct AllocationWriter
    {
        /// <summary>The table being built.</summary>
        private readonly Span<byte> _table;

        /// <summary>The bytes of one subband's row.</summary>
        private readonly int _rowWidth;

        /// <summary>Whether only the allocation bits are written.</summary>
        private readonly bool _bitsOnly;

        /// <summary>The index of the next row.</summary>
        private int _row;

        /// <summary>Initializes a new instance of the <see cref="AllocationWriter"/> struct.</summary>
        /// <param name="table">The table to fill.</param>
        /// <param name="rowWidth">The bytes of a row.</param>
        /// <param name="bitsOnly">Whether only the allocation bits are written.</param>
        internal AllocationWriter(Span<byte> table, int rowWidth, bool bitsOnly)
        {
            _table = table;
            _rowWidth = rowWidth;
            _bitsOnly = bitsOnly;
            _row = 0;
        }

        /// <summary>Moves to the first subband of a table.</summary>
        /// <param name="table">The table.</param>
        internal void Start(int table) => _row = table * Subbands;

        /// <summary>Writes a group of rows that share a profile.</summary>
        /// <param name="count">The rows.</param>
        /// <param name="allocationBits">The bits of the allocation code of the rows.</param>
        /// <param name="profile">The classes of the allocation codes 1 and up.</param>
        internal void Rows(int count, int allocationBits, ReadOnlySpan<byte> profile)
        {
            for (var index = 0; index < count; index++)
            {
                var row = _table.Slice(_row * _rowWidth, _rowWidth);
                if (_bitsOnly)
                {
                    row[0] = (byte)allocationBits;
                }
                else
                {
                    profile.CopyTo(row[1..]);
                }

                _row++;
            }
        }
    }
}
