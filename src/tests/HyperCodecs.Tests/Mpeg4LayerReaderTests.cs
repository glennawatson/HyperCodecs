// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4LayerReader"/> and <see cref="Mpeg4LayerFinder"/>.</summary>
public sealed class Mpeg4LayerReaderTests
{
    /// <summary>The entries of a quantisation matrix.</summary>
    private const int MatrixEntries = 64;

    /// <summary>An object type that is neither Simple nor Advanced Simple.</summary>
    private const int OtherObjectType = 4;

    /// <summary>The parts a header is cut into to truncate it.</summary>
    private const int Halves = 2;

    /// <summary>The width of the layer in the plain layer test.</summary>
    private const int Width = 48;

    /// <summary>The height of the layer in the plain layer test.</summary>
    private const int Height = 32;

    /// <summary>The time increment resolution of the layer in the plain layer test.</summary>
    private const int Resolution = 25;

    /// <summary>The width of a default test layer.</summary>
    private const int DefaultWidth = 32;

    /// <summary>The macroblocks across the plain layer.</summary>
    private const int Columns = 3;

    /// <summary>The macroblocks down the plain layer.</summary>
    private const int Rows = 2;

    /// <summary>The aspect ratio code that is followed by an explicit ratio.</summary>
    private const int ExtendedAspect = 15;

    /// <summary>The quantiser precision the layer states.</summary>
    private const int Precision = 6;

    /// <summary>The sprite usage code of global motion.</summary>
    private const int GlobalMotion = 2;

    /// <summary>The warping points of the global motion layer.</summary>
    private const int WarpPoints = 3;

    /// <summary>The warping accuracy code of the global motion layer.</summary>
    private const int WarpAccuracy = 2;

    /// <summary>The value the matrix tests repeat.</summary>
    private const byte MatrixValue = 9;

    /// <summary>The width of a picture too big to decode.</summary>
    private const int HugeExtent = 8191;

    /// <summary>The object type of the Simple Studio Profile.</summary>
    private const int SimpleStudioObjectType = 0x0E;

    /// <summary>The object type of the Core Studio Profile.</summary>
    private const int CoreStudioObjectType = 0x0F;

    /// <summary>Checks that a plain layer reads its size, time base and tools.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_PlainLayer_ReadsTheParameters()
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { Width = Width, Height = Height, Resolution = Resolution }.ToBytes());

        await Assert.That(layer).IsNotNull();
        await Assert.That(Required.Value(layer).Width).IsEqualTo(Width);
        await Assert.That(layer.Height).IsEqualTo(Height);
        await Assert.That(layer.TimeResolution).IsEqualTo(Resolution);
        await Assert.That(layer.ObjectType).IsEqualTo(Mpeg4LayerReader.AdvancedSimpleObjectType);
        await Assert.That(layer.IsProgressive).IsTrue();
        await Assert.That(layer.UsesMatrices).IsFalse();
        await Assert.That(layer.LowDelay).IsTrue();
        await Assert.That(layer.MacroblockColumns).IsEqualTo(Columns);
        await Assert.That(layer.MacroblockRows).IsEqualTo(Rows);
    }

    /// <summary>Checks that header fields with a size are skipped and the fields after them still read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_LayerWithOptionalFields_ReadsTheFieldsAfterThem()
    {
        var source = new Mpeg4TestLayer
        {
            ObjectType = Mpeg4LayerReader.SimpleObjectType,
            Aspect = ExtendedAspect,
            ControlParameters = true,
            LowDelay = false,
            BufferParameters = true,
            FixedRate = true,
            Interlaced = true,
            QuarterSample = true,
            ResynchronisationMarkersDisabled = true,
            DataPartitioning = true,
            Reversible = true,
        };

        var layer = Mpeg4LayerFinder.Find(source.ToBytes());

        await Assert.That(Required.Value(layer).HasControlParameters).IsTrue();
        await Assert.That(layer.LowDelay).IsFalse();
        await Assert.That(layer.IsProgressive).IsFalse();
        await Assert.That(layer.QuarterPixel).IsTrue();
        await Assert.That(layer.ResynchronisationMarkersDisabled).IsTrue();
        await Assert.That(layer.DataPartitioning).IsTrue();
        await Assert.That(layer.ReversibleCodes).IsTrue();
        await Assert.That(layer.Width).IsEqualTo(source.Width);
    }

    /// <summary>Checks that a Simple Profile layer with no control parameters is low delay.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_SimpleLayerWithoutControlParameters_IsLowDelay()
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { ObjectType = Mpeg4LayerReader.SimpleObjectType }.ToBytes());

        await Assert.That(Required.Value(layer).LowDelay).IsTrue();
    }

    /// <summary>Checks that a layer of another object type with no control parameters is not low delay, and that a size change is noticed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_OtherObjectTypeWithoutControlParameters_IsNotLowDelay()
    {
        var layer = Required.Value(Mpeg4LayerFinder.Find(new Mpeg4TestLayer { ObjectType = OtherObjectType }.ToBytes()));
        var taller = layer with { Height = layer.Height + 1 };
        var wider = layer with { Width = layer.Width + 1 };

        await Assert.That(layer.LowDelay).IsFalse();
        await Assert.That(layer.HasDifferentSize(layer with { })).IsFalse();
        await Assert.That(layer.HasDifferentSize(taller)).IsTrue();
        await Assert.That(layer.HasDifferentSize(wider)).IsTrue();
    }

    /// <summary>Checks that a layer with no version has none of the version 2 fields, so it has no quarter sample motion.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_UnidentifiedLayer_IsVersionOne()
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { Identified = false, QuarterSample = true }.ToBytes());

        await Assert.That(Required.Value(layer).QuarterPixel).IsFalse();
        await Assert.That(layer.Width).IsEqualTo(DefaultWidth);
    }

    /// <summary>Checks that a layer states a quantiser precision.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_StatedPrecision_SetsTheQuantiserBits()
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { StatesPrecision = true, QuantiserPrecision = Precision }.ToBytes());

        await Assert.That(Required.Value(layer).QuantiserBits).IsEqualTo(Precision);
    }

    /// <summary>Checks that global motion settings are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_GlobalMotionLayer_ReadsTheSpriteSettings()
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { SpriteUsage = GlobalMotion, WarpPoints = WarpPoints, WarpAccuracy = WarpAccuracy, BrightnessChange = true }.ToBytes());

        await Assert.That(Required.Value(layer).Sprite.WarpPoints).IsEqualTo(WarpPoints);
        await Assert.That(layer.Sprite.Accuracy).IsEqualTo(WarpAccuracy);
        await Assert.That(layer.Sprite.BrightnessChange).IsTrue();
    }

    /// <summary>Checks that custom matrices are read in zigzag order and that a zero ends a matrix early.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_CustomMatrices_FillTheRemainingEntriesWithTheLastValue()
    {
        byte[] full = [.. Enumerable.Repeat(MatrixValue, MatrixEntries)];
        byte[] early = [MatrixValue, MatrixValue + 1, 0];

        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { MpegQuantisation = true, IntraMatrix = full, InterMatrix = early }.ToBytes());

        await Assert.That(Required.Value(layer).UsesMatrices).IsTrue();
        await Assert.That(Array.TrueForAll(layer.IntraMatrix, static entry => entry == MatrixValue)).IsTrue();
        await Assert.That(layer.InterMatrix.Count(static entry => entry == MatrixValue + 1)).IsEqualTo(MatrixEntries - 1);
    }

    /// <summary>Checks that MPEG quantisation with no custom matrix keeps the defaults.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_DefaultMatrices_AreTheStandardOnes()
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { MpegQuantisation = true }.ToBytes());

        await Assert.That(Required.Value(layer).IntraMatrix.SequenceEqual(Mpeg4QuantiserTables.DefaultIntraMatrix.ToArray())).IsTrue();
        await Assert.That(layer.InterMatrix.SequenceEqual(Mpeg4QuantiserTables.DefaultInterMatrix.ToArray())).IsTrue();
    }

    /// <summary>Checks that layers outside the supported profiles are refused with a not supported error.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="objectType">The object type.</param>
    /// <param name="spriteUsage">The sprite usage.</param>
    /// <param name="newPrediction">Whether new prediction is on.</param>
    /// <param name="reducedResolution">Whether reduced resolution is on.</param>
    /// <param name="scalability">Whether the layer is scalable.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 0x11, 0, false, false, false)]
    [Arguments(0, SimpleStudioObjectType, 0, false, false, false)]
    [Arguments(0, CoreStudioObjectType, 0, false, false, false)]
    [Arguments(0, 0x11, 1, false, false, false)]
    [Arguments(0, 0x11, 0, true, false, false)]
    [Arguments(0, 0x11, 0, false, true, false)]
    [Arguments(0, 0x11, 0, false, false, true)]
    public async Task Find_UnsupportedTool_ThrowsNotSupported(int shape, int objectType, int spriteUsage, bool newPrediction, bool reducedResolution, bool scalability)
    {
        var layer = new Mpeg4TestLayer
        {
            Shape = shape,
            ObjectType = objectType,
            SpriteUsage = spriteUsage,
            NewPrediction = newPrediction,
            ReducedResolution = reducedResolution,
            Scalability = scalability,
        };

        await Assert.That(() => Mpeg4LayerFinder.Find(layer.ToBytes())).Throws<NotSupportedException>();
    }

    /// <summary>Checks that video that is not 8 bit is refused with a not supported error.</summary>
    /// <param name="precision">The quantiser precision.</param>
    /// <param name="depth">The pixel depth.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5, 10)]
    [Arguments(2, 8)]
    [Arguments(10, 8)]
    public async Task Find_UnsupportedPrecision_ThrowsNotSupported(int precision, int depth)
    {
        var layer = new Mpeg4TestLayer { StatesPrecision = true, QuantiserPrecision = precision, PixelDepth = depth };

        await Assert.That(() => Mpeg4LayerFinder.Find(layer.ToBytes())).Throws<NotSupportedException>();
    }

    /// <summary>Checks that invalid layers are refused with an invalid data error.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="resolution">The time increment resolution.</param>
    /// <param name="warpPoints">The warping points of a global motion layer, or negative for no sprite.</param>
    /// <param name="zeroMatrix">Whether the intra matrix starts with a zero.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 32, 30, -1, false)]
    [Arguments(32, 0, 30, -1, false)]
    [Arguments(32, 32, 0, -1, false)]
    [Arguments(HugeExtent, HugeExtent, 30, -1, false)]
    [Arguments(32, 32, 30, 4, false)]
    [Arguments(32, 32, 30, -1, true)]
    public async Task Find_InvalidLayer_ThrowsInvalidData(int width, int height, int resolution, int warpPoints, bool zeroMatrix)
    {
        var layer = new Mpeg4TestLayer
        {
            Width = width,
            Height = height,
            Resolution = resolution,
            SpriteUsage = warpPoints < 0 ? 0 : GlobalMotion,
            WarpPoints = Math.Max(warpPoints, 0),
            MpegQuantisation = zeroMatrix,
            IntraMatrix = zeroMatrix ? [0] : null,
        };

        await Assert.That(() => Mpeg4LayerFinder.Find(layer.ToBytes())).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a layer cut short is refused with an invalid data error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_TruncatedLayer_ThrowsInvalidData()
    {
        var bytes = new Mpeg4TestLayer().ToBytes();

        await Assert.That(() => Mpeg4LayerFinder.Find(bytes.AsSpan(0, bytes.Length / Halves))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that bytes with no layer start code give no layer, and that other start codes are passed over.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_NoLayerStartCode_ReturnsNull()
    {
        byte[] other = [0, 0, 1, 0xB0, 0x01, 0, 0, 1, 0xB5, 0x09];

        await Assert.That(Mpeg4LayerFinder.Find(other)).IsNull();
        await Assert.That(Mpeg4LayerFinder.Find([])).IsNull();
    }

    /// <summary>Checks that a layer after another start code is found.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_LayerAfterOtherStartCodes_IsFound()
    {
        byte[] data = [0, 0, 1, 0xB0, 0x01, 0, 0, 1, 0x00, .. new Mpeg4TestLayer().ToBytes()];

        await Assert.That(Mpeg4LayerFinder.Find(data)).IsNotNull();
    }

    /// <summary>Checks that only an intra plane after any other start codes counts as a picture that is coded without prediction.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StartsWithIntraPicture_Bytes_FindsTheFirstPlane()
    {
        await Assert.That(Mpeg4LayerFinder.StartsWithIntraPicture([0, 0, 1, 0xB6, 0x00])).IsTrue();
        await Assert.That(Mpeg4LayerFinder.StartsWithIntraPicture([0, 0, 1, 0xB0, 0x01, 0, 0, 1, 0xB6, 0x00])).IsTrue();
        await Assert.That(Mpeg4LayerFinder.StartsWithIntraPicture([0, 0, 1, 0xB6, 0x40])).IsFalse();
        await Assert.That(Mpeg4LayerFinder.StartsWithIntraPicture([0, 0, 1, 0xB6])).IsFalse();
        await Assert.That(Mpeg4LayerFinder.StartsWithIntraPicture([0, 0, 1, 0xB0, 0x01])).IsFalse();
        await Assert.That(Mpeg4LayerFinder.StartsWithIntraPicture([])).IsFalse();
    }
}
