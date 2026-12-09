// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks that the H.265 picture parameter set reader accepts every legal set the tests can write and refuses each damaged or unsupported one.</summary>
public sealed class H265PictureParameterSetReaderTests
{
    /// <summary>The number of tile columns of the tiled sets.</summary>
    private const int Columns = 3;

    /// <summary>The number of tile rows of the tiled sets.</summary>
    private const int Rows = 2;

    /// <summary>One more than the most tile columns a set may have.</summary>
    private const int TooManyTiles = 21;

    /// <summary>The length of the chroma quantiser offset list of the sets that have one.</summary>
    private const int ListLength = 3;

    /// <summary>One more than the longest chroma quantiser offset list.</summary>
    private const int TooLongList = 7;

    /// <summary>The number of the picture parameter set no set may have.</summary>
    private const int BadIdentifier = 70;

    /// <summary>The default list length no set may have, less one.</summary>
    private const int BadListLength = 20;

    /// <summary>The name of the problem with the chroma quantiser offset list.</summary>
    private const string OffsetProblem = "offsets";

    /// <summary>The quantiser every slice starts from before the coded offset.</summary>
    private const int BaseQuantizer = 26;

    /// <summary>The initial quantiser offset of the sets that write one.</summary>
    private const int QuantizerOffset = -4;

    /// <summary>The number of extra slice header bits of the sets that have some.</summary>
    private const int ExtraBits = 2;

    /// <summary>Checks the fields of a plain set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DefaultSet_GivesItsFields()
    {
        var set = H265PictureParameterSetReader.Read(new H265TestPictureParameterSet { InitialQuantizerOffset = QuantizerOffset }.Build());
        await Assert.That(set.Quantization.InitialQuantiser).IsEqualTo(BaseQuantizer + QuantizerOffset);
        await Assert.That(set.Tiles.Enabled).IsFalse();
        await Assert.That(set.Scaling is null).IsTrue();
    }

    /// <summary>Checks the flags and settings that are on in one set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EverythingOn_GivesTheFlags()
    {
        var written = new H265TestPictureParameterSet
        {
            DependentSlices = true,
            OutputFlagPresent = true,
            ExtraSliceBits = ExtraBits,
            SignHiding = true,
            CabacInitialization = true,
            ConstrainedIntra = true,
            TransformSkip = true,
            QuantizerDelta = true,
            QuantizerDepth = 1,
            SliceChromaOffsets = true,
            WeightedPrediction = true,
            WeightedBidirectional = true,
            TransformQuantizerBypass = true,
            FilterAcrossSlices = true,
            DeblockingControl = true,
            DeblockingOverride = true,
            ListsModification = true,
            SliceHeaderExtension = true,
            Scaling = new(),
        };
        var set = H265PictureParameterSetReader.Read(written.Build());
        await Assert.That(set.Flags.DependentSlices).IsTrue();
        await Assert.That(set.ExtraSliceHeaderBits).IsEqualTo(ExtraBits);
        await Assert.That(set.Quantization.CodingUnitQuantiserDeltaEnabled).IsTrue();
        await Assert.That(set.Deblocking.OverrideEnabled).IsTrue();
        await Assert.That(set.Scaling is null).IsFalse();
    }

    /// <summary>Checks that deblocking settings are read when they are on and skipped when deblocking is disabled.</summary>
    /// <param name="disabled">Whether the set turns deblocking off.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_DeblockingControl_ReadsOffsetsOnlyWhenOn(bool disabled)
    {
        var set = H265PictureParameterSetReader.Read(new H265TestPictureParameterSet { DeblockingControl = true, DeblockingDisabled = disabled }.Build());
        await Assert.That(set.Deblocking.Disabled).IsEqualTo(disabled);
    }

    /// <summary>Checks tile layouts, evenly spaced and listed.</summary>
    /// <param name="uniform">Whether the tiles are evenly spaced.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_Tiles_GivesTheLayout(bool uniform)
    {
        var set = H265PictureParameterSetReader.Read(new H265TestPictureParameterSet { Tiles = true, TileColumns = Columns, TileRows = Rows, UniformTiles = uniform, EntropySync = true }.Build());
        await Assert.That(set.Tiles.Columns).IsEqualTo(Columns);
        await Assert.That(set.Tiles.Rows).IsEqualTo(Rows);
        await Assert.That(set.Tiles.ColumnWidths.Length).IsEqualTo(uniform ? 0 : Columns - 1);
    }

    /// <summary>Checks that a set with too many tiles is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TooManyTiles_ThrowsInvalidData()
    {
        var set = new H265TestPictureParameterSet { Tiles = true, TileColumns = TooManyTiles };
        await Assert.That(() => H265PictureParameterSetReader.Read(set.Build())).Throws<InvalidDataException>();
    }

    /// <summary>Checks the range extension with and without transform skip and the chroma quantiser offset list.</summary>
    /// <param name="transformSkip">Whether transform skip is on, which adds a size to the extension.</param>
    /// <param name="list">The length of the chroma quantiser offset list, or 0 for none.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 0)]
    [Arguments(true, ListLength)]
    public async Task Read_RangeExtension_GivesTheSettings(bool transformSkip, int list)
    {
        var written = new H265TestPictureParameterSet { TransformSkip = transformSkip, Extension = true, RangeExtension = true, CrossComponent = true, OffsetListLength = list };
        var set = H265PictureParameterSetReader.Read(written.Build());
        await Assert.That(set.Range.CrossComponentPrediction).IsTrue();
        await Assert.That(set.Range.ChromaQuantiserOffsetListEnabled).IsEqualTo(list > 0);
    }

    /// <summary>Checks that an extension flag that is on without the range extension is skipped, and that others are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Extensions_AcceptRangeOnly()
    {
        var plain = new H265TestPictureParameterSet { Extension = true };
        await Assert.That(H265PictureParameterSetReader.Read(plain.Build()).Range.CrossComponentPrediction).IsFalse();
        var multilayer = new H265TestPictureParameterSet { Extension = true, MultilayerExtension = true };
        await Assert.That(() => H265PictureParameterSetReader.Read(multilayer.Build())).Throws<NotSupportedException>();
        var threeDimensional = new H265TestPictureParameterSet { Extension = true, Extension3d = true };
        await Assert.That(() => H265PictureParameterSetReader.Read(threeDimensional.Build())).Throws<NotSupportedException>();
        var screen = new H265TestPictureParameterSet { Extension = true, ScreenContentExtension = true };
        await Assert.That(() => H265PictureParameterSetReader.Read(screen.Build())).Throws<NotSupportedException>();
    }

    /// <summary>Checks that damaged sets are refused.</summary>
    /// <param name="problem">The problem to write.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("identifier")]
    [Arguments("list")]
    [Arguments(OffsetProblem)]
    [Arguments("short")]
    public async Task Read_DamagedSets_ThrowInvalidData(string problem)
    {
        var set = new H265TestPictureParameterSet
        {
            Identifier = problem == "identifier" ? BadIdentifier : 0,
            ListZeroMinus1 = problem == "list" ? BadListLength : 0,
            Extension = problem == OffsetProblem,
            RangeExtension = problem == OffsetProblem,
            OffsetListLength = problem == OffsetProblem ? TooLongList : 0,
        };
        var bytes = set.Build();
        var payload = problem == "short" ? bytes[..1] : bytes;
        await Assert.That(() => H265PictureParameterSetReader.Read(payload)).Throws<InvalidDataException>();
    }
}
