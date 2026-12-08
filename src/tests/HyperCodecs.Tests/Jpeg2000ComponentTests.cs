// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies JPEG 2000 component quantizer precedence (T.800 A.6.5).</summary>
public sealed class Jpeg2000ComponentTests
{
    /// <summary>The released grayscale codestream used as the common code-block source.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>Checks distinct QCC step sizes through the resolution, position and layered packet readers.</summary>
    /// <param name="progression">The wire progression index.</param>
    /// <param name="layered">Whether to split each code-block into two quality layers.</param>
    /// <param name="scope">The quantizer scope and precedence to exercise.</param>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after checking each output channel.</returns>
    [Test]
    [Arguments(0, false, 0)]
    [Arguments(1, false, 1)]
    [Arguments(2, false, 2)]
    [Arguments(3, false, 1)]
    [Arguments(4, false, 0)]
    [Arguments(1, true, 2)]
    [Arguments(4, true, 1)]
    public async Task Decode_QuantizationFollowsTheComponent(int progression, bool layered, int scope, CancellationToken token)
    {
        var gray = await ReadFixtureAsync(token);
        var options = new Jpeg2000ComponentInputOptions((Jpeg2000Progression)progression, layered, (Jpeg2000ComponentInput.Scope)scope);
        var sample = Jpeg2000ComponentInput.Build(gray, options, token);
        var image = ImageDecoders.Load(sample.Data, token);
        var red = ImageDecoders.Load(sample.Red, token);
        var green = ImageDecoders.Load(sample.Green, token);
        var blue = ImageDecoders.Load(sample.Blue, token);
        await Assert.That(image.Size).IsEqualTo(red.Size);
        await Assert.That(red.Pixels.Span.SequenceEqual(green.Pixels.Span)).IsFalse();
        await Assert.That(blue.Pixels.Span.SequenceEqual(green.Pixels.Span)).IsFalse();
        await Assert.That(MatchesChannels(image.Pixels.Span, red.Pixels.Span, green.Pixels.Span, blue.Pixels.Span)).IsTrue();
    }

    /// <summary>Checks that moving tile QCD before QCC does not change any channel (T.800 A.1.3 and A.6.5).</summary>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after comparing the two marker orders.</returns>
    [Test]
    public async Task Decode_ComponentPriorityDoesNotDependOnMarkerOrder(CancellationToken token)
    {
        var gray = await ReadFixtureAsync(token);
        var options = new Jpeg2000ComponentInputOptions(Jpeg2000Progression.ResolutionLayerComponentPosition, true, Jpeg2000ComponentInput.Scope.TileDefault);
        var sample = Jpeg2000ComponentInput.Build(gray, options, token);
        var expected = ImageDecoders.Load(sample.Data, token);
        var tile = sample.Data.AsSpan(sample.Markers.Tile);
        Span<byte> firstComponent = stackalloc byte[Jpeg2000ComponentInput.ComponentMarkerBytes];
        tile[..firstComponent.Length].CopyTo(firstComponent);
        tile.Slice(firstComponent.Length, Jpeg2000ComponentInput.DefaultMarkerBytes).CopyTo(tile);
        firstComponent.CopyTo(tile[Jpeg2000ComponentInput.DefaultMarkerBytes..]);
        var reordered = ImageDecoders.Load(sample.Data, token);
        await Assert.That(reordered.Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();
    }

    /// <summary>Rejects QCC with nonexistent or duplicated component indices in both header scopes.</summary>
    /// <param name="tile">Whether the malformed QCC is in the tile header.</param>
    /// <param name="duplicate">Whether to repeat the first component instead of naming an invalid one.</param>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after verifying the malformed marker is rejected.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Decode_InvalidComponentMarkerRejectsTheCodestream(bool tile, bool duplicate, CancellationToken token)
    {
        var gray = await ReadFixtureAsync(token);
        var options = new Jpeg2000ComponentInputOptions(Jpeg2000Progression.PositionComponentResolutionLayer, false, Jpeg2000ComponentInput.Scope.TileInherited);
        var sample = Jpeg2000ComponentInput.Build(gray, options, token);
        var first = tile ? sample.Markers.Tile : sample.Markers.Main;
        sample.Data[first + Jpeg2000ComponentInput.ComponentMarkerBytes + sizeof(uint)] = duplicate ? (byte)0 : byte.MaxValue;
        await Assert.That(() => ImageDecoders.Load(sample.Data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects QCC in a continuation tile-part even when its SOT fields are consistent.</summary>
    /// <param name="token">Cancels loading and reading.</param>
    /// <returns>A task that completes after verifying the placement error.</returns>
    [Test]
    public async Task ReadTilePart_ContinuationCannotIntroduceComponentMarkers(CancellationToken token)
    {
        const byte DeclaredParts = 2;
        var gray = await ReadFixtureAsync(token);
        var sample = Jpeg2000ComponentInput.Build(gray, new(Jpeg2000Progression.LayerResolutionComponentPosition, false, Jpeg2000ComponentInput.Scope.TileInherited), token);
        var start = sample.Markers.Part;
        sample.Data[start + Jpeg2000TilePartInput.NumberOffset] = 1;
        sample.Data[start + Jpeg2000TilePartInput.CountOffset] = DeclaredParts;
        await Assert.That(() => Jpeg2000Header.ReadTilePart(sample.Data, ref start, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Fuzzes main and tile component quantization markers without altering SIZ.</summary>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after testing the output guard for every mutation.</returns>
    [Test]
    public async Task Decode_MutatedQuantizersKeepTheOutputWithinBounds(CancellationToken token)
    {
        const int Trials = 160;
        var gray = await ReadFixtureAsync(token);
        var sample = Jpeg2000ComponentInput.Build(gray, new(Jpeg2000Progression.LayerResolutionComponentPosition, true, Jpeg2000ComponentInput.Scope.TileInherited), token);
        var markers = sample.Markers;
        var positions = Gen.OneOf(
            Gen.Int[markers.Main, markers.Main + Jpeg2000ComponentInput.ComponentMarkerBytes - 1],
            Gen.Int[markers.Tile, markers.Tile + Jpeg2000ComponentInput.ComponentMarkerBytes - 1]);
        Jpeg2000HeaderMutations.Check(sample.Data, positions, Trials, token);
    }

    /// <summary>Checks the packed color channels against separately decoded scalar references.</summary>
    /// <param name="color">The RGB image in RGBA order.</param>
    /// <param name="red">The grayscale red reference.</param>
    /// <param name="green">The grayscale green reference.</param>
    /// <param name="blue">The grayscale blue reference.</param>
    /// <returns>Whether all channels and alpha match.</returns>
    private static bool MatchesChannels(ReadOnlySpan<byte> color, ReadOnlySpan<byte> red, ReadOnlySpan<byte> green, ReadOnlySpan<byte> blue)
    {
        const int Blue = 2;
        const int Alpha = 3;
        for (var offset = 0; offset < color.Length; offset += ImageSize.PixelBytes)
        {
            if (color[offset] != red[offset] || color[offset + 1] != green[offset] || color[offset + Blue] != blue[offset] || color[offset + Alpha] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the original block from the published asset release.</summary>
    /// <param name="token">Cancels loading.</param>
    /// <returns>The original codestream.</returns>
    private static Task<byte[]> ReadFixtureAsync(CancellationToken token) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture), token);
}
