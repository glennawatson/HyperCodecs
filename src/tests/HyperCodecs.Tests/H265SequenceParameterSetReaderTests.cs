// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks that the H.265 sequence parameter set reader accepts every legal set the tests can write and refuses each damaged or unsupported one.</summary>
public sealed class H265SequenceParameterSetReaderTests
{
    /// <summary>The side of the default picture.</summary>
    private const int Side = 64;

    /// <summary>The size of the coding tree blocks of the default set, as a power of two.</summary>
    private const int DefaultCodingTreeLog2 = 4;

    /// <summary>The number of sub-layers the multi-layer sets have, less one.</summary>
    private const int SubLayers = 2;

    /// <summary>One more than the most short-term sets a set may list.</summary>
    private const int TooManyShortTermSets = 65;

    /// <summary>One more than the most long-term pictures a set may list.</summary>
    private const int TooManyLongTerm = 33;

    /// <summary>A picture side beyond what the reader accepts.</summary>
    private const int HugeSide = 20_000;

    /// <summary>The number of long-term candidates the long-term sets write.</summary>
    private const int Candidates = 3;

    /// <summary>The distance between the two pictures of the explicit set.</summary>
    private const int Distance = 3;

    /// <summary>The bit depth the high bit depth sets say, less eight.</summary>
    private const int DepthMinus8 = 2;

    /// <summary>The offset of the bit depths.</summary>
    private const int DepthBase = 8;

    /// <summary>The luma samples one unit of the conformance window covers in a 4:2:0 picture.</summary>
    private const int CropUnit = 2;

    /// <summary>The number of matrices of each size.</summary>
    private const int MatricesPerSize = 6;

    /// <summary>The 4:4:4 chroma format.</summary>
    private const int FourFourFour = 3;

    /// <summary>The identifier no set may have.</summary>
    private const int BadIdentifier = 27;

    /// <summary>The coding tree block size no set may have, as a power of two.</summary>
    private const int BadCodingTreeLog2 = 7;

    /// <summary>The smallest transform size that is not below the smallest coding size, as a power of two.</summary>
    private const int BadTransformLog2 = 3;

    /// <summary>The pictures of a short-term set that has as many as a set may have.</summary>
    private const int FullSet = 16;

    /// <summary>The number of short-term sets of the set with prediction.</summary>
    private const int PredictedSets = 3;

    /// <summary>Checks the fields of a plain set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DefaultSet_GivesItsFields()
    {
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet().Build());
        await Assert.That(set.Width).IsEqualTo(Side);
        await Assert.That(set.Height).IsEqualTo(Side);
        await Assert.That(set.Blocks.CodingTreeBlockLog2).IsEqualTo(DefaultCodingTreeLog2);
        await Assert.That(set.Scaling is null).IsTrue();
        await Assert.That(set.ShortTermSets.Count).IsEqualTo(0);
        await Assert.That(set.LongTerm.Present).IsFalse();
    }

    /// <summary>Checks sets with sub-layers, which write profile information, buffer limits and usability timing for each.</summary>
    /// <param name="all">Whether every sub-layer writes its buffer limits.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_SubLayers_SkipsTheirProfileInformation(bool all)
    {
        var set = new H265TestSequenceParameterSet
        {
            MaximumSubLayersMinus1 = SubLayers,
            SubLayerProfile = [true, false],
            SubLayerLevel = [false, true],
            OrderingForAllLayers = all,
            Usability = new() { Timing = true, Decoder = true, NetworkBuffering = true, MaximumSubLayersMinus1 = SubLayers },
            Extension = true,
            RangeExtension = true,
            RangeFlags = [true, false, false, false, false, false, false, false, false],
        };
        var read = H265SequenceParameterSetReader.Read(set.Build());
        await Assert.That(read.Width).IsEqualTo(Side);
        await Assert.That(read.Range.TransformSkipRotation).IsTrue();
    }

    /// <summary>Checks that a conformance window is turned into luma samples.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ConformanceWindow_CropsEverySide()
    {
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet { Crop = true }.Build());
        await Assert.That(set.Crop.Left).IsEqualTo(CropUnit);
        await Assert.That(set.Crop.Bottom).IsEqualTo(CropUnit);
    }

    /// <summary>Checks that the colour planes of a 4:4:4 set can be coded separately and that bit depths are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FourFourFour_ReadsSeparatePlanesAndDepths()
    {
        var written = new H265TestSequenceParameterSet { ChromaFormat = FourFourFour, SeparatePlanes = true, LumaDepthMinus8 = DepthMinus8, ChromaDepthMinus8 = DepthMinus8 };
        var set = H265SequenceParameterSetReader.Read(written.Build());
        await Assert.That(set.SeparatePlanes).IsTrue();
        await Assert.That(set.BitDepthLuma).IsEqualTo(DepthMinus8 + DepthBase);
    }

    /// <summary>Checks the scaling lists of a set: the default lists, lists in full, and lists that copy others.</summary>
    /// <param name="mode">0 for default lists, 1 for lists in full, 2 for lists that copy others.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Read_ScalingLists_AreDecoded(int mode)
    {
        var lists = mode switch
        {
            0 => null,
            1 => new H265TestScalingLists(),
            _ => new H265TestScalingLists { Prediction = { [1] = 0, [2] = 1, [MatricesPerSize + 1] = 1, [(Candidates * MatricesPerSize) + Candidates] = 1 } },
        };
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet { ScalingEnabled = true, Scaling = lists }.Build());
        await Assert.That(set.Scaling is null).IsFalse();
    }

    /// <summary>Checks that a scaling list that copies a list before the first is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ScalingListCopyingNothing_ThrowsInvalidData()
    {
        var set = new H265TestSequenceParameterSet { ScalingEnabled = true, Scaling = new() { Prediction = { [0] = 1 } } };
        await Assert.That(() => H265SequenceParameterSetReader.Read(set.Build())).Throws<InvalidDataException>();
    }

    /// <summary>Checks short-term sets that are coded directly and predicted from earlier ones.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ShortTermSets_ReadsExplicitAndPredictedSets()
    {
        var explicitSet = new H265TestReferencePictureSet { EarlierStepsMinus1 = [0, Distance], EarlierUsed = [true, false], LaterStepsMinus1 = [0], LaterUsed = [true] };
        var predicted = new H265TestReferencePictureSet { Predicted = true, Used = [true, false, true, true], UseDelta = [false, true, false, false] };
        var negative = new H265TestReferencePictureSet { Predicted = true, NegativeSign = true, Used = [true, true, true, true], UseDelta = [false, false, false, false] };
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet { ShortTermSets = [explicitSet, predicted, negative] }.Build());
        await Assert.That(set.ShortTermSets.Count).IsEqualTo(PredictedSets);
        await Assert.That(set.ShortTermSets[0].Count).IsEqualTo(PredictedSets);
    }

    /// <summary>Checks that a set predicted from a full set, which would be larger than a set can be, is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PredictedSetBeyondTheLimit_ThrowsInvalidData()
    {
        var full = new H265TestReferencePictureSet { EarlierStepsMinus1 = new int[FullSet], EarlierUsed = [.. Enumerable.Repeat(true, FullSet)] };
        var predicted = new H265TestReferencePictureSet { Predicted = true, NegativeSign = true, Used = [.. Enumerable.Repeat(true, FullSet + 1)], UseDelta = new bool[FullSet + 1] };
        var set = new H265TestSequenceParameterSet { ShortTermSets = [full, predicted] };
        await Assert.That(() => H265SequenceParameterSetReader.Read(set.Build())).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a set that lists too many short-term sets is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TooManyShortTermSets_ThrowsInvalidData()
    {
        var tooMany = new H265TestSequenceParameterSet { ShortTermSets = [.. Enumerable.Range(0, TooManyShortTermSets).Select(static _ => new H265TestReferencePictureSet())] };
        await Assert.That(() => H265SequenceParameterSetReader.Read(tooMany.Build())).Throws<InvalidDataException>();
    }

    /// <summary>Checks long-term pictures and that too many are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LongTermPictures_AreListed()
    {
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet { LongTerm = true, LongTermCandidates = Candidates }.Build());
        await Assert.That(set.LongTerm.PictureOrderCountLeastSignificantBits.Length).IsEqualTo(Candidates);
        var tooMany = new H265TestSequenceParameterSet { LongTerm = true, LongTermCandidates = TooManyLongTerm };
        await Assert.That(() => H265SequenceParameterSetReader.Read(tooMany.Build())).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the multilayer extension is skipped and that the 3D and screen content extensions are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Extensions_AcceptRangeAndMultilayerOnly()
    {
        var multilayer = new H265TestSequenceParameterSet { Extension = true, MultilayerExtension = true };
        await Assert.That(H265SequenceParameterSetReader.Read(multilayer.Build()).Width).IsEqualTo(Side);
        var plain = new H265TestSequenceParameterSet { Extension = true };
        await Assert.That(H265SequenceParameterSetReader.Read(plain.Build()).Range.TransformSkipRotation).IsFalse();
        var threeDimensional = new H265TestSequenceParameterSet { Extension = true, Extension3d = true };
        await Assert.That(() => H265SequenceParameterSetReader.Read(threeDimensional.Build())).Throws<NotSupportedException>();
        var screen = new H265TestSequenceParameterSet { Extension = true, ScreenContentExtension = true };
        await Assert.That(() => H265SequenceParameterSetReader.Read(screen.Build())).Throws<NotSupportedException>();
    }

    /// <summary>Checks that values out of range, and a payload that stops early, are refused.</summary>
    /// <param name="problem">The problem to write.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("width")]
    [Arguments("identifier")]
    [Arguments("chroma")]
    [Arguments("blocks")]
    [Arguments("transform")]
    [Arguments("order")]
    [Arguments("short")]
    public async Task Read_DamagedSets_ThrowInvalidData(string problem)
    {
        var set = new H265TestSequenceParameterSet
        {
            Width = problem == "width" ? HugeSide : Side,
            Identifier = problem == "identifier" ? BadIdentifier : 0,
            ChromaFormat = problem == "chroma" ? FourFourFour + 1 : 1,
            CodingTreeLog2 = problem == "blocks" ? BadCodingTreeLog2 : DefaultCodingTreeLog2,
            MinimumTransformLog2 = problem == "transform" ? BadTransformLog2 : CropUnit,
            OrderBits = problem == "order" ? HugeSide : DepthBase,
        };
        var bytes = set.Build();
        var payload = problem == "short" ? bytes[..(bytes.Length / CropUnit)] : bytes;
        await Assert.That(() => H265SequenceParameterSetReader.Read(payload)).Throws<InvalidDataException>();
    }
}
