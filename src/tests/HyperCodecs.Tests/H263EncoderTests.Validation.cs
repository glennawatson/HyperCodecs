// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks the arguments that the H.263 encoder refuses.</summary>
public sealed partial class H263EncoderTests
{
    /// <summary>The width of the pictures in the validation tests.</summary>
    private const int ValidationWidth = 176;

    /// <summary>The height of the pictures in the validation tests.</summary>
    private const int ValidationHeight = 144;

    /// <summary>The quantizer of the validation tests.</summary>
    private const int ValidationQuantizer = 8;

    /// <summary>A motion mode that does not exist.</summary>
    private const int UnknownMode = 99;

    /// <summary>A coding mode number that does not exist.</summary>
    private const int UnknownOption = 99;

    /// <summary>A clock divisor that makes the clock a custom one.</summary>
    private const int CustomDivisor = 3;

    /// <summary>The macroblocks in a slice of the slice tests.</summary>
    private const int SliceMacroblocks = 4;

    /// <summary>The columns in a slice of the slice tests.</summary>
    private const int SliceColumns = 2;

    /// <summary>The picture size, in each direction, of the resampling tests after the change.</summary>
    private const int ResizedSide = 160;

    /// <summary>The quantizers of the first macroblock row of a picture of 11 macroblocks.</summary>
    private const int FirstRowMacroblocks = 11;

    /// <summary>Checks that a motion mode that does not exist is refused.</summary>
    /// <param name="mode">The motion mode number.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(UnknownMode)]
    public async Task Constructor_UnknownMotionMode_ThrowsArgumentOutOfRange(int mode) =>
        await Assert.That(() => new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, (H263MotionMode)mode)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks that a custom clock with the fixed header is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_CustomClockWithTheFixedHeader_ThrowsArgumentOutOfRange() =>
        await Assert.That(static () => new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, H263MotionMode.Bounded, new(CustomDivisor, usesFractionalPeriods: true)))
            .Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks that modified quantization with the fixed header is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_ModifiedQuantizationWithTheFixedHeader_ThrowsArgument() =>
        await Assert.That(static () => new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, H263MotionMode.Bounded, default, default, useModifiedQuantization: true))
            .Throws<ArgumentException>();

    /// <summary>Checks that an intra prediction mode or an advanced prediction mode that does not exist is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_UnknownIntraOrAdvancedMode_ThrowsArgumentOutOfRange()
    {
        var unknownIntra = Options() with { IntraPrediction = (H263IntraPrediction)UnknownOption };
        var unknownAdvanced = Options() with { AdvancedPrediction = (H263AdvancedPredictionMode)UnknownOption };
        var negativeIntra = Options() with { IntraPrediction = (H263IntraPrediction)(-1) };
        var negativeAdvanced = Options() with { AdvancedPrediction = (H263AdvancedPredictionMode)(-1) };
        await Assert.That(() => Create(unknownIntra)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Create(unknownAdvanced)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Create(negativeIntra)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Create(negativeAdvanced)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that coding modes that need the extended header are refused with the fixed header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_ModesThatNeedTheExtendedHeader_ThrowsArgument()
    {
        var fixedHeader = Options() with { MotionMode = H263MotionMode.Bounded };
        await Assert.That(() => Create(fixedHeader with { IntraPrediction = H263IntraPrediction.FromLeft })).Throws<ArgumentException>();
        await Assert.That(() => Create(fixedHeader with { UseAlternativeInterCodes = true })).Throws<ArgumentException>();
        await Assert.That(() => Create(fixedHeader with { UseDeblockingFilter = true })).Throws<ArgumentException>();
        await Assert.That(() => Create(fixedHeader with { Slices = new(SliceMacroblocks, 0, false) })).Throws<ArgumentException>();
    }

    /// <summary>Checks that slice options that name columns but no macroblocks, or a negative size, are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_SliceColumnsWithoutMacroblocks_ThrowsArgument()
    {
        await Assert.That(static () => Create(Options() with { Slices = new(0, SliceColumns, false) })).Throws<ArgumentException>();
        await Assert.That(static () => Create(Options() with { Slices = new(-1, 0, false) })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Create(Options() with { Slices = new(SliceMacroblocks, -1, false) })).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that resampling a reference that does not exist, or with the fixed header, is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeResampled_NoReferenceOrFixedHeader_ThrowsInvalidOperation()
    {
        var picture = new VideoFrame(ValidationWidth, ValidationHeight, 0);
        var extended = new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, H263MotionMode.ExtendedBounded);
        var fixedHeader = new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer);
        _ = fixedHeader.Encode(picture, true, new ArrayBufferWriter<byte>(), CancellationToken.None);
        await Assert.That(() => extended.EncodeResampled(picture, new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(() => fixedHeader.EncodeResampled(picture, new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks that a picture that has the size of the reference is encoded as an ordinary predicted picture when no warp is asked for.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeResampled_SamePictureSize_WritesAnOrdinaryPicture()
    {
        var picture = new VideoFrame(ValidationWidth, ValidationHeight, 0);
        var encoder = new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, H263MotionMode.ExtendedBounded);
        _ = encoder.Encode(picture, true, new ArrayBufferWriter<byte>(), CancellationToken.None);
        var output = new ArrayBufferWriter<byte>();
        encoder.EncodeResampled(picture, output, CancellationToken.None);
        await Assert.That(output.WrittenCount).IsGreaterThan(0);
    }

    /// <summary>Checks that a picture that equals the warped reference is written as a skipped picture, and that quantizers can go with resampling.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeResampled_PictureEqualToTheWarpedReference_IsWritten()
    {
        var picture = new VideoFrame(ValidationWidth, ValidationHeight, 0);
        var encoder = new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, H263MotionMode.ExtendedBounded, default, default, useModifiedQuantization: true);
        _ = encoder.Encode(picture, true, new ArrayBufferWriter<byte>(), CancellationToken.None);
        var warp = new H263ReferenceWarp(default, default, default, default, H263WarpPrecision.HalfPixel, H263WarpFill.Gray, default);
        var skipped = new ArrayBufferWriter<byte>();
        encoder.EncodeResampled(picture, warp, skipped, CancellationToken.None);
        var quantizers = new byte[FirstRowMacroblocks * (ValidationHeight / H263Format.MacroblockSide)];
        Array.Fill(quantizers, (byte)ValidationQuantizer);
        var coded = new ArrayBufferWriter<byte>();
        encoder.EncodeResampledWithQuantizers(picture, warp, quantizers, coded, CancellationToken.None);
        encoder.EncodeResampledWithQuantizers(picture, quantizers, new ArrayBufferWriter<byte>(), CancellationToken.None);
        var changed = new VideoFrame(ValidationWidth, ValidationHeight, 0);
        changed.Y.AsSpan().Fill(1);
        var different = new ArrayBufferWriter<byte>();
        encoder.EncodeResampled(changed, warp, different, CancellationToken.None);
        await Assert.That(skipped.WrittenCount).IsGreaterThan(0);
        await Assert.That(coded.WrittenCount).IsGreaterThan(0);
        await Assert.That(different.WrittenCount).IsGreaterThan(0);
    }

    /// <summary>Checks that a warp outside its ranges is refused when encoding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeResampled_WarpOutsideItsRange_ThrowsArgumentOutOfRange()
    {
        var picture = new VideoFrame(ValidationWidth, ValidationHeight, 0);
        var encoder = new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, H263MotionMode.ExtendedBounded);
        _ = encoder.Encode(picture, true, new ArrayBufferWriter<byte>(), CancellationToken.None);
        var warp = new H263ReferenceWarp(default, default, default, default, (H263WarpPrecision)UnknownOption, H263WarpFill.Gray, default);
        await Assert.That(() => encoder.EncodeResampled(picture, warp, new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that macroblock quantizers are refused without modified quantization, with the wrong count and out of range.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_BadMacroblockQuantizers_ThrowsArgument()
    {
        var picture = new VideoFrame(ValidationWidth, ValidationHeight, 0);
        var plain = new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, H263MotionMode.ExtendedBounded);
        var modified = new H263Encoder(ValidationWidth, ValidationHeight, ValidationQuantizer, H263MotionMode.ExtendedBounded, default, default, useModifiedQuantization: true);
        var all = new byte[FirstRowMacroblocks * (ValidationHeight / H263Format.MacroblockSide)];
        await Assert.That(() => plain.Encode(picture, true, all, new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => modified.Encode(picture, true, all.AsSpan(1), new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => modified.Encode(picture, true, all, new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Makes options for a picture of the validation size that use the extended header.</summary>
    /// <returns>The options.</returns>
    private static H263EncoderOptions Options() => new(H263MotionMode.ExtendedBounded, default, default, false, H263IntraPrediction.Disabled);

    /// <summary>Makes an encoder of the validation size.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The encoder.</returns>
    private static H263Encoder Create(in H263EncoderOptions options) => H263Encoder.Create(ValidationWidth, ValidationHeight, ValidationQuantizer, options);
}
