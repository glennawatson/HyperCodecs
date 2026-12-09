// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>
/// Checks VP6 picture decoding with synthetic streams. The same levels written with each coefficient coding must decode
/// to the same picture, which checks the Huffman and range paths against each other and against the shared prediction.
/// </summary>
public sealed class Vp6PictureDecoderTests
{
    /// <summary>The seed of the random levels.</summary>
    private const uint Seed = 6;

    /// <summary>The width of the test clips in macroblocks.</summary>
    private const int Columns = 3;

    /// <summary>The height of the test clips in macroblocks.</summary>
    private const int Rows = 2;

    /// <summary>The sample value of a picture with no coefficients.</summary>
    private const byte MiddleGrey = 128;

    /// <summary>A short horizontal delta, in quarter pixels.</summary>
    private const int ShortDeltaX = 3;

    /// <summary>A short vertical delta.</summary>
    private const int ShortDeltaY = -5;

    /// <summary>A long horizontal delta.</summary>
    private const int LongDeltaX = 21;

    /// <summary>A long vertical delta with high bits set.</summary>
    private const int LongDeltaY = -150;

    /// <summary>A long delta whose bit three is implied.</summary>
    private const int ImpliedBitDelta = 12;

    /// <summary>The coded variance threshold of the automatic filter.</summary>
    private const int Variance = 31;

    /// <summary>The coded vector length limit of the automatic filter.</summary>
    private const int VectorLength = 2;

    /// <summary>The profile bits that include the filter fields.</summary>
    private const int DefaultProfile = 6;

    /// <summary>A version before the bicubic filter set field.</summary>
    private const int OlderVersion = 7;

    /// <summary>A version before the transform choice offset.</summary>
    private const int OldestVersion = 6;

    /// <summary>An even field macroblock probability.</summary>
    private const int HalfProbability = 128;

    /// <summary>Every second macroblock is coded as fields.</summary>
    private const int FieldPattern = 2;

    /// <summary>The largest count of following blocks that skip a token.</summary>
    private const int LargestZeroBlockCount = 73;

    /// <summary>The coded block mode with no vector.</summary>
    private const int NoVectorBlock = 0;

    /// <summary>The coded block mode that reads a delta.</summary>
    private const int DeltaBlock = 1;

    /// <summary>The coded block mode that uses the nearest vector.</summary>
    private const int NearestBlock = 2;

    /// <summary>The coded block mode that uses the near vector.</summary>
    private const int NearBlock = 3;

    /// <summary>The coded vector length limit that allows every test vector.</summary>
    private const int LongestVectorLength = 7;

    /// <summary>The automatic filter mode.</summary>
    private const int AutomaticFilter = 2;

    /// <summary>
    /// Checks a key picture with no coefficients: luma is mid grey, and each chroma plane is flat because its first
    /// coefficient prediction starts from 128 rather than zero.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_KeyWithoutCoefficients_IsFlat()
    {
        const int LumaSamples = Columns * Rows * Vp6Geometry.MacroblockSize * Vp6Geometry.MacroblockSize;
        const int ChromaSamples = LumaSamples / 4;
        var steps = new[] { new Vp6TestPictureStep(new() { Columns = Columns, Rows = Rows }, Empty(Vp6Mode.Intra)) };
        var picture = Vp6TestClips.Decode(Vp6TestClips.Encode(steps, static options => options));
        var lumaVaries = picture.AsSpan(0, LumaSamples).ContainsAnyExcept(MiddleGrey);
        var blueDifferenceVaries = picture.AsSpan(LumaSamples, ChromaSamples).ContainsAnyExcept(picture[LumaSamples]);
        var redDifferenceVaries = picture.AsSpan(LumaSamples + ChromaSamples, ChromaSamples).ContainsAnyExcept(picture[LumaSamples + ChromaSamples]);
        await Assert.That(lumaVaries).IsFalse();
        await Assert.That(blueDifferenceVaries).IsFalse();
        await Assert.That(redDifferenceVaries).IsFalse();
    }

    /// <summary>Checks that an inter picture with no vectors and no coefficients repeats the previous picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InterWithoutChanges_RepeatsThePreviousPicture()
    {
        var key = new Vp6TestPictureStep(new() { Columns = Columns, Rows = Rows }, RandomBlocks(Vp6Mode.Intra));
        var repeat = new Vp6TestPictureStep(new() { IsKey = false }, Empty(Vp6Mode.InterNoVector));
        var first = Vp6TestClips.Decode(Vp6TestClips.Encode([key], static options => options));
        var second = Vp6TestClips.Decode(Vp6TestClips.Encode([key, repeat], static options => options));
        await Assert.That(second).IsEquivalentTo(first);
        await Assert.That(first.AsSpan().ContainsAnyExcept(MiddleGrey)).IsTrue();
    }

    /// <summary>Checks that every mode decodes the same whichever way its coefficients are coded.</summary>
    /// <param name="filterMode">The interpolation filter mode: 0 bilinear, 1 bicubic, 2 automatic.</param>
    /// <param name="version">The encoder version.</param>
    /// <param name="profile">The profile bits; zero leaves out the filter fields.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, Vp6TestPictureOptions.NewestVersion, DefaultProfile)]
    [Arguments(1, Vp6TestPictureOptions.NewestVersion, DefaultProfile)]
    [Arguments(AutomaticFilter, Vp6TestPictureOptions.NewestVersion, DefaultProfile)]
    [Arguments(AutomaticFilter, OlderVersion, DefaultProfile)]
    [Arguments(1, OldestVersion, DefaultProfile)]
    [Arguments(0, Vp6TestPictureOptions.NewestVersion, 0)]
    public Task Decode_EveryMode_MatchesAcrossCoefficientCodings(int filterMode, int version, int profile) =>
        AssertCodingsMatch(MixedClip(new() { Columns = Columns, Rows = Rows, FilterMode = filterMode, Variance = Variance, VectorLength = VectorLength, Version = version, Profile = profile }));

    /// <summary>Checks interlaced pictures, with field and frame macroblocks, decode the same whichever way their coefficients are coded.</summary>
    /// <param name="fieldProbability">The field macroblock probability.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(HalfProbability)]
    [Arguments(byte.MaxValue)]
    public async Task Decode_Interlaced_MatchesAcrossCoefficientCodings(int fieldProbability)
    {
        var steps = MixedClip(new() { Columns = Columns, Rows = Rows, IsInterlaced = true, FieldProbability = fieldProbability, FilterMode = 1 });
        foreach (var step in steps)
        {
            for (var index = 0; index < step.Macroblocks.Length; index++)
            {
                step.Macroblocks[index] = step.Macroblocks[index] with { IsField = index % FieldPattern != 0 };
            }
        }

        var interlaced = steps.Select(step => step with { Options = step.Options with { FieldProbability = fieldProbability } }).ToArray();
        await AssertCodingsMatch(interlaced);
    }

    /// <summary>
    /// Checks the Huffman counts of following blocks that skip a token: the luma blocks code no first coefficient and the chroma
    /// blocks code nothing, so every count length decodes to the same picture as the range coded levels.
    /// </summary>
    /// <param name="count">The count written whenever the decoder reads one.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(9)]
    [Arguments(10)]
    [Arguments(LargestZeroBlockCount)]
    public async Task Decode_HuffmanZeroBlockCounts_MatchRangeCoding(int count)
    {
        const int ManyColumns = 8;
        const int ManyRows = 4;
        var random = new Vp6TestRandom(Seed);
        var macroblocks = new Vp6TestMacroblock[ManyColumns * ManyRows];
        for (var index = 0; index < macroblocks.Length; index++)
        {
            var macroblock = Vp6TestClips.RandomLevels(random, Vp6Mode.Intra);
            for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
            {
                var levels = macroblock.Levels.AsSpan(block * Vp6TestMacroblock.BlockLevels, Vp6TestMacroblock.BlockLevels);
                levels[0] = 0;
                levels[1] = block < Vp6Geometry.LumaBlocks ? (short)1 : (short)0;
                if (block >= Vp6Geometry.LumaBlocks)
                {
                    levels.Clear();
                }

                macroblock.ZeroBlockRuns[block] = count;
            }

            macroblocks[index] = macroblock with { CodesZeroFirst = index % FieldPattern == 0 };
        }

        var steps = new[] { new Vp6TestPictureStep(new() { Columns = ManyColumns, Rows = ManyRows }, macroblocks) };
        var range = Vp6TestClips.Decode(Vp6TestClips.Encode(steps, static options => options));
        var huffman = Vp6TestClips.Decode(Vp6TestClips.Encode(steps, static options => options with { IsSeparate = true, UsesHuffman = true }));
        await Assert.That(huffman).IsEquivalentTo(range);
    }

    /// <summary>Checks that a range coded coefficient partition that runs out long before the picture ends is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedRangePartition_Throws()
    {
        const int Size = 4;
        var macroblocks = new Vp6TestMacroblock[Size * Size];
        var random = new Vp6TestRandom(Seed);
        for (var index = 0; index < macroblocks.Length; index++)
        {
            macroblocks[index] = Vp6TestClips.RandomLevels(random, Vp6Mode.Intra);
        }

        var picture = new Vp6TestPictureWriter().Write(new() { Columns = Size, Rows = Size, IsSeparate = true }, macroblocks);
        var length = PartitionStart(picture) + 1;
        await Assert.That(() => Vp6PictureDecoder.Decode(picture.AsSpan(0, length), new(false), CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>
    /// Checks that an inter picture after a key picture that failed part way is rejected: the failed picture set the size and
    /// version but left no picture to predict from.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InterAfterFailedKey_Throws()
    {
        var steps = new[]
        {
            new Vp6TestPictureStep(new() { Columns = Columns, Rows = Rows, IsSeparate = true, UsesHuffman = true }, RandomBlocks(Vp6Mode.Intra)),
            new Vp6TestPictureStep(new() { IsKey = false }, Empty(Vp6Mode.InterNoVector)),
        };
        var pictures = Vp6TestClips.Encode(steps, static options => options);
        var stream = new Vp6Stream(false);
        var key = pictures[0];
        await Assert.That(() => Vp6PictureDecoder.Decode(key.AsSpan(0, PartitionStart(key)), stream, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(() => Vp6PictureDecoder.Decode(pictures[1], stream, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an empty Huffman coefficient partition is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_EmptyHuffmanPartition_Throws()
    {
        var picture = new Vp6TestPictureWriter().Write(new() { IsSeparate = true, UsesHuffman = true }, new Vp6TestMacroblock(Vp6Mode.Intra));
        var length = PartitionStart(picture);
        await Assert.That(() => Vp6PictureDecoder.Decode(picture.AsSpan(0, length), new(false), CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a key picture of another size resizes the stream, and that later inter pictures use the new size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_KeyOfAnotherSize_Resizes()
    {
        var steps = new[]
        {
            new Vp6TestPictureStep(new() { Columns = Columns, Rows = Rows }, RandomBlocks(Vp6Mode.Intra)),
            new Vp6TestPictureStep(new() { IsKey = false }, Empty(Vp6Mode.InterNoVector)),
            new Vp6TestPictureStep(new(), [new(Vp6Mode.Intra)]),
            new Vp6TestPictureStep(new() { IsKey = false }, [new(Vp6Mode.InterNoVector)]),
            new Vp6TestPictureStep(new() { Rows = Rows }, [new(Vp6Mode.Intra), new(Vp6Mode.Intra)]),
        };
        var picture = Vp6TestClips.Decode(Vp6TestClips.Encode(steps, static options => options));
        const int MacroblockSamples = Vp6Geometry.BlocksPerMacroblock * Vp6Geometry.BlockSize * Vp6Geometry.BlockSize;
        await Assert.That(picture.Length).IsEqualTo(MacroblockSamples * Rows);
    }

    /// <summary>
    /// Checks that the automatic filter predicts a flat picture with a fractional vector as flat: the block's variance is below
    /// the threshold, so the bilinear filter is chosen.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AutomaticFilterOnFlatPicture_StaysFlat()
    {
        var key = new Vp6TestPictureOptions { Columns = Columns, Rows = Rows, FilterMode = AutomaticFilter, Variance = Variance, VectorLength = VectorLength };
        var moved = Empty(Vp6Mode.InterNoVector);
        moved[0] = new(Vp6Mode.InterDelta) { DeltaX = ShortDeltaX, DeltaY = ShortDeltaY };
        var steps = new[] { new Vp6TestPictureStep(key, Empty(Vp6Mode.Intra)), new Vp6TestPictureStep(new() { IsKey = false }, moved) };
        var first = Vp6TestClips.Decode(Vp6TestClips.Encode([steps[0]], static options => options));
        var second = Vp6TestClips.Decode(Vp6TestClips.Encode(steps, static options => options));
        await Assert.That(second).IsEquivalentTo(first);
    }

    /// <summary>Checks that four equal block vectors predict like one macroblock vector.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FourEqualBlockVectors_MatchOneVector()
    {
        var key = new Vp6TestPictureStep(new() { Columns = Columns, Rows = Rows }, RandomBlocks(Vp6Mode.Intra));
        var delta = new Vp6TestBlockVector(1, ShortDeltaX, ShortDeltaY);
        var four = Empty(Vp6Mode.InterNoVector);
        four[0] = new(Vp6Mode.InterFourVectors) { BlockVectors = [delta, delta, delta, delta] };
        var one = Empty(Vp6Mode.InterNoVector);
        one[0] = new(Vp6Mode.InterDelta) { DeltaX = ShortDeltaX, DeltaY = ShortDeltaY };
        var inter = new Vp6TestPictureOptions { IsKey = false };
        var fromFour = Vp6TestClips.Decode(Vp6TestClips.Encode([key, new(inter, four)], static options => options));
        var fromOne = Vp6TestClips.Decode(Vp6TestClips.Encode([key, new(inter, one)], static options => options));
        await Assert.That(fromFour).IsEquivalentTo(fromOne);
    }

    /// <summary>Checks that a clip decodes the same with its coefficients in the mode partition, in a second partition, and Huffman coded.</summary>
    /// <param name="steps">The pictures.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertCodingsMatch(Vp6TestPictureStep[] steps)
    {
        var single = Vp6TestClips.Decode(Vp6TestClips.Encode(steps, static options => options));
        var separate = Vp6TestClips.Decode(Vp6TestClips.Encode(steps, static options => options with { IsSeparate = true }));
        var huffman = Vp6TestClips.Decode(Vp6TestClips.Encode(steps, static options => options with { IsSeparate = true, UsesHuffman = true }));
        await Assert.That(separate).IsEquivalentTo(single);
        await Assert.That(huffman).IsEquivalentTo(single);
    }

    /// <summary>Reads where a key picture's coefficient partition starts.</summary>
    /// <param name="picture">The key picture, which has the two-partition flag.</param>
    /// <returns>The offset.</returns>
    private static int PartitionStart(byte[] picture) => System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(picture.AsSpan(sizeof(ushort)));

    /// <summary>Makes macroblocks that code nothing.</summary>
    /// <param name="mode">The mode of every macroblock.</param>
    /// <returns>The macroblocks.</returns>
    private static Vp6TestMacroblock[] Empty(Vp6Mode mode)
    {
        var macroblocks = new Vp6TestMacroblock[Columns * Rows];
        for (var index = 0; index < macroblocks.Length; index++)
        {
            macroblocks[index] = new(mode);
        }

        return macroblocks;
    }

    /// <summary>Makes macroblocks with random levels.</summary>
    /// <param name="mode">The mode of every macroblock.</param>
    /// <returns>The macroblocks.</returns>
    private static Vp6TestMacroblock[] RandomBlocks(Vp6Mode mode)
    {
        var random = new Vp6TestRandom(Seed);
        var macroblocks = new Vp6TestMacroblock[Columns * Rows];
        for (var index = 0; index < macroblocks.Length; index++)
        {
            macroblocks[index] = Vp6TestClips.RandomLevels(random, mode);
        }

        return macroblocks;
    }

    /// <summary>
    /// Makes a clip that uses every mode, a golden picture refresh, short, long and implied-bit vector deltas, and updates to
    /// every probability model.
    /// </summary>
    /// <param name="key">The key picture's options.</param>
    /// <returns>The pictures.</returns>
    private static Vp6TestPictureStep[] MixedClip(Vp6TestPictureOptions key)
    {
        var random = new Vp6TestRandom(Seed);
        Vp6TestMacroblock[] previousModes =
        [
            Vp6TestClips.RandomLevels(random, Vp6Mode.InterDelta) with { DeltaX = ShortDeltaX, DeltaY = ShortDeltaY },
            Vp6TestClips.RandomLevels(random, Vp6Mode.InterNearest),
            Vp6TestClips.RandomLevels(random, Vp6Mode.InterDelta) with { DeltaX = LongDeltaX, DeltaY = LongDeltaY },
            Vp6TestClips.RandomLevels(random, Vp6Mode.InterNear),
            Vp6TestClips.RandomLevels(random, Vp6Mode.InterFourVectors) with
            {
                BlockVectors = [new(NoVectorBlock, 0, 0), new(DeltaBlock, ImpliedBitDelta, -ImpliedBitDelta), new(NearestBlock, 0, 0), new(NearBlock, 0, 0)],
            },
            Vp6TestClips.RandomLevels(random, Vp6Mode.Intra),
        ];
        Vp6TestMacroblock[] goldenModes =
        [
            Vp6TestClips.RandomLevels(random, Vp6Mode.GoldenDelta) with { DeltaX = -LongDeltaX, DeltaY = ShortDeltaY },
            Vp6TestClips.RandomLevels(random, Vp6Mode.GoldenNearest),
            Vp6TestClips.RandomLevels(random, Vp6Mode.GoldenDelta) with { DeltaX = ShortDeltaY, DeltaY = LongDeltaX },
            Vp6TestClips.RandomLevels(random, Vp6Mode.GoldenNear),
            Vp6TestClips.RandomLevels(random, Vp6Mode.GoldenNoVector),
            Vp6TestClips.RandomLevels(random, Vp6Mode.InterNoVector),
        ];
        return
        [
            new(key with { CoefficientUpdates = Vp6TestModelUpdates.AlternateCoefficients }, RandomBlocks(Vp6Mode.Intra)),
            new(
                new()
                {
                    IsKey = false,
                    RefreshesGolden = true,
                    ModeUpdates = Vp6TestModelUpdates.PredefinedAndChangedModes,
                    VectorUpdates = Vp6TestModelUpdates.AllVectors,
                    CoefficientUpdates = Vp6TestModelUpdates.AllCoefficients,
                },
                previousModes),
            new(new() { IsKey = false, UpdatesFilter = true, FilterMode = AutomaticFilter, VectorLength = LongestVectorLength }, Empty(Vp6Mode.InterNoVector)),
            new(new() { IsKey = false, UsesLoopFilter = true, CoefficientUpdates = Vp6TestModelUpdates.AlternateCoefficients }, goldenModes),
        ];
    }
}
