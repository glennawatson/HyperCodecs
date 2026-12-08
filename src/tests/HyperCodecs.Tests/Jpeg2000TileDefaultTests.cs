// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies the first tile-part COD and QCD precedence and bounds.</summary>
public sealed class Jpeg2000TileDefaultTests
{
    /// <summary>The released single-block codestream used as the reversible reference.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>Checks the single-part path and interleaved tiles with different transform types.</summary>
    /// <param name="interleave">Whether to add a reversible tile between the irreversible tile's parts.</param>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes after comparing every pixel.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_TileCodingAndQuantizationAreLocal(bool interleave, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TileDefaultInput.Build(original, interleave, token);
        var ordinary = ImageDecoders.Load(original, token);
        var modified = ImageDecoders.Load(sample.ModifiedReference, token);
        var actual = ImageDecoders.Load(sample.Data, token);
        await Assert.That(modified.Pixels.Span.SequenceEqual(ordinary.Pixels.Span)).IsFalse();
        if (interleave)
        {
            await Assert.That(actual.Size).IsEqualTo(new(ordinary.Size.Width + modified.Size.Width, ordinary.Size.Height));
            await Assert.That(MatchesTileRows(actual, ordinary, modified)).IsTrue();
        }
        else
        {
            await Assert.That(actual.Size).IsEqualTo(modified.Size);
            await Assert.That(actual.Pixels.Span.SequenceEqual(modified.Pixels.Span)).IsTrue();
        }
    }

    /// <summary>Rejects duplicated defaults and defaults appearing for the first time in a continuation.</summary>
    /// <param name="continuation">Whether to place the invalid markers in the continuation part.</param>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes once the bad headers are rejected.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_DefaultInWrongScope_RejectsData(bool continuation, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var mixed = Jpeg2000TileDefaultInput.Build(original, true, token);
        var invalid = Jpeg2000TileDefaultInput.DuplicateMarkers(mixed, continuation ? mixed.Continuation : mixed.First);
        await Assert.That(() => ImageDecoders.Load(invalid, token)).Throws<InvalidDataException>();
    }

    /// <summary>Allows retaining whole quantization steps for skipped detail resolutions.</summary>
    /// <param name="token">Cancels loading.</param>
    /// <returns>A task that completes once the inherited table and its malformed version have been checked.</returns>
    [Test]
    public async Task Validate_RetainedDetailsAreCompleteBands(CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var size = Jpeg2000Header.ReadSize(original);
        var coding = Jpeg2000Header.ReadMainHeader(original, size, token).Coding;
        byte[] retainedDetails = [0x40, 0x40, 0x48, 0x48, 0x50];
        var expected = Jpeg2000Quantization.Read(retainedDetails.AsSpan(0, sizeof(ushort)), 0);
        Jpeg2000Quantization.Validate(retainedDetails, coding);
        var actual = Jpeg2000Quantization.Read(retainedDetails, 0);
        await Assert.That(actual).IsEqualTo(expected);
        await Assert.That(() => Jpeg2000Quantization.Validate(retainedDetails.AsSpan(0, retainedDetails.Length - 1), coding)).Throws<InvalidDataException>();
    }

    /// <summary>Reads the nominal depth from the guard bits and exponent, not the irreversible mantissa.</summary>
    /// <param name="token">Cancels loading.</param>
    /// <returns>A task that completes after checking both quantizer representations.</returns>
    [Test]
    public async Task Read_QuantizerReportsNominalDepthBeforeLeadingZeros(CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var size = Jpeg2000Header.ReadSize(original);
        var coding = Jpeg2000Header.ReadMainHeader(original, size, token).Coding;
        var irreversible = coding with { Irreversible = true };
        byte[] reversible = [0x40, 0x70];
        byte[] expounded = [0x42, 0x77, 0xFF];
        const int ExpectedDepth = 15;
        Jpeg2000Quantization.Validate(reversible, coding);
        Jpeg2000Quantization.Validate(expounded, irreversible);
        await Assert.That(Jpeg2000Quantization.Read(reversible, 0).BitPlanes).IsEqualTo(ExpectedDepth);
        await Assert.That(Jpeg2000Quantization.Read(expounded, 0).BitPlanes).IsEqualTo(ExpectedDepth);
    }

    /// <summary>Checks QCC inheritance across both halves of a wide component table.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Inherit_WideQuantizerOffsets_PreservesUnchangedComponents()
    {
        const int Components = Jpeg2000Header.MaximumNativeComponents;
        const byte LowerLast = (Components / 2) - 1;
        const byte UpperFirst = LowerLast + 1;
        const byte UpperLast = Components - 1;
        const byte Quantizer = 0x40;
        const int MainLower = 150;
        const int MainUpper = 180;
        const int TileUpper = 220;
        var defaults = default(Jpeg2000ComponentOffsets).Add([LowerLast, Quantizer], MainLower, Components)
            .Add([UpperFirst, Quantizer], MainUpper, Components)
            .Add([UpperLast, Quantizer], MainUpper + 1, Components);
        var locals = default(Jpeg2000ComponentOffsets).Add([UpperFirst, Quantizer], TileUpper, Components);
        var effective = locals.Inherit(defaults);

        await Assert.That(effective.Get(LowerLast)).IsEqualTo(MainLower);
        await Assert.That(effective.Get(UpperFirst)).IsEqualTo(TileUpper);
        await Assert.That(effective.Get(UpperLast)).IsEqualTo(MainUpper + 1);
        await Assert.That(effective.Get(0)).IsEqualTo(0);
        await Assert.That(() => effective.Add([UpperLast, Quantizer], TileUpper + 1, Components)).Throws<InvalidDataException>();
    }

    /// <summary>Mutates the two override markers without changing the output canvas dimensions.</summary>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after exercising the generated mutations.</returns>
    [Test]
    public async Task Decode_MutatedTileDefaults_RespectDestination(CancellationToken token)
    {
        const int Trials = 160;
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TileDefaultInput.Build(original, true, token);
        var positions = Gen.Int[sample.MarkersStart, sample.MarkersStart + sample.MarkersLength - 1];
        Jpeg2000HeaderMutations.Check(sample.Data, positions, Trials, token);
    }

    /// <summary>Checks each packed output row against the left and right tiles decoded separately.</summary>
    /// <param name="actual">The mixed image.</param>
    /// <param name="left">The expected left tile.</param>
    /// <param name="right">The expected right tile.</param>
    /// <returns>Whether every pixel is in the correct tile.</returns>
    private static bool MatchesTileRows(RedGreenBlueAlphaImage actual, RedGreenBlueAlphaImage left, RedGreenBlueAlphaImage right)
    {
        var leftBytes = left.Size.Width * ImageSize.PixelBytes;
        var rightBytes = right.Size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < actual.Size.Height; row++)
        {
            var pixels = actual.Pixels.Span.Slice(row * (leftBytes + rightBytes), leftBytes + rightBytes);
            if (!pixels[..leftBytes].SequenceEqual(left.Pixels.Span.Slice(row * leftBytes, leftBytes))
                || !pixels[leftBytes..].SequenceEqual(right.Pixels.Span.Slice(row * rightBytes, rightBytes)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the fixture from the published image assets.</summary>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The released codestream.</returns>
    private static Task<byte[]> ReadFixtureAsync(CancellationToken token) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture), token);
}
