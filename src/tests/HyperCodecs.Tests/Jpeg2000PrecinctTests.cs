// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks precinct clipping, packet order and damaged precinct data.</summary>
public sealed class Jpeg2000PrecinctTests
{
    /// <summary>The released grayscale image with a single LL code-block.</summary>
    private const string SourceFile = "image-jpeg2000.j2k";

    /// <summary>The size of a packed RGBA pixel in bytes.</summary>
    private const int PixelBytes = 4;

    /// <summary>Gets the packed color in precincts with no coded coefficients.</summary>
    private static ReadOnlySpan<byte> Midpoint => [0x80, 0x80, 0x80, 0xFF];

    /// <summary>Checks tile edges in both axes and the single-layer LRCP/RLCP packet order.</summary>
    /// <param name="defaultSizes">Whether COD omits the precinct table.</param>
    /// <param name="resolutionFirst">Whether the progression is RLCP.</param>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes after checking the decoded precincts.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task Decode_PlacesClippedPrecincts(bool defaultSizes, bool resolutionFirst, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var reference = ImageDecoders.Load(original, token);
        var sample = Jpeg2000PrecinctInput.Build(original, defaultSizes, resolutionFirst, token);
        var result = ImageDecoders.Load(sample.Data, token);

        await Assert.That(result.Size).IsEqualTo(sample.Size);
        await Assert.That(MatchesPrecincts(result, reference, sample.Prefix, token)).IsTrue();
    }

    /// <summary>Checks that every single-sample LL precinct consumes its own packet header.</summary>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes after checking the empty image.</returns>
    [Test]
    public async Task Decode_EmptySingleSamplePrecincts(CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var result = ImageDecoders.Load(Jpeg2000PrecinctInput.BuildEmpty(original, token), token);
        await Assert.That(result.Size).IsEqualTo(ImageDecoders.GetSize(original, token));
        await Assert.That(MatchesPrecincts(result, result, result.Size, token)).IsTrue();
    }

    /// <summary>Rejects a tile part that ends before its last empty precinct header.</summary>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes after checking rejection.</returns>
    [Test]
    public async Task Decode_RejectsMissingEmptyPacket(CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var data = Jpeg2000PrecinctInput.BuildMissingPacket(original, token);
        await Assert.That(() => ImageDecoders.Load(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a precinct with nominal ends past the unsigned reference grid limit.</summary>
    /// <returns>A task that completes after checking the clipped last precinct.</returns>
    [Test]
    public async Task Grid_ClipsWithoutUnsignedOverflow()
    {
        const uint Border = uint.MaxValue - 1;
        const int Side = 4;
        const int Cells = 2;
        const uint LastStart = uint.MaxValue - (Side - 1);
        var bounds = new Jpeg2000Bounds(Border - Side, Border - Side, uint.MaxValue, uint.MaxValue);
        var grid = Jpeg2000PrecinctGrid.Create(bounds, new(Side, Side));

        await Assert.That(grid.Count).IsEqualTo(new(Cells, Cells));
        await Assert.That(grid.Get(1, 1)).IsEqualTo(new(LastStart, LastStart, uint.MaxValue, uint.MaxValue));
    }

    /// <summary>Checks exact COD precinct table lengths and the distinct LL and detail exponent ranges.</summary>
    /// <returns>A task that completes after checking validation.</returns>
    [Test]
    public async Task Coding_RejectsIncompleteTablesAndZeroDetailExponents()
    {
        const int GridEnd = 8;
        const int NominalBlock = 4;
        await Assert.That(static () => Jpeg2000PrecinctSizes.Read([0x22], 1, explicitSizes: true)).Throws<InvalidDataException>();
        await Assert.That(static () => Jpeg2000PrecinctSizes.Read([0x22], 0, explicitSizes: false)).Throws<InvalidDataException>();
        await Assert.That(static () => Jpeg2000PrecinctSizes.Read([0x00, 0x20], 1, explicitSizes: true)).Throws<InvalidDataException>();
        await Assert.That(static () => Jpeg2000PrecinctSizes.Read([0x00, 0x02], 1, explicitSizes: true)).Throws<InvalidDataException>();
        var smallest = Jpeg2000PrecinctSizes.Read([0x00, 0x11], 1, explicitSizes: true);
        await Assert.That(smallest.Get(0)).IsEqualTo(new(1, 1));
        await Assert.That(Jpeg2000PrecinctGrid.Create(new(1, 1, GridEnd, GridEnd), smallest.Get(1)).LimitBlocks(new(NominalBlock, NominalBlock), 1)).IsEqualTo(new(1, 1));
    }

    /// <summary>Fuzzes COD and precinct packet bytes while guarding the output buffer bounds.</summary>
    /// <param name="token">Cancels reading or fuzzing.</param>
    /// <returns>A task that completes after all generated mutations run.</returns>
    [Test]
    public async Task MutatedPrecincts_StayWithinTheImage(CancellationToken token)
    {
        const int Trials = 192;
        const int CodingBytes = 11;
        const int PacketPrefix = 12;
        var sample = Jpeg2000PrecinctInput.Build(await ReadFixtureAsync(token), defaultSizes: false, resolutionFirst: false, token);
        var offsets = Gen.OneOf(Gen.Int[sample.Coding, sample.Coding + CodingBytes - 1], Gen.Int[sample.FirstPacket, sample.FirstPacket + PacketPrefix - 1]);
        Jpeg2000HeaderMutations.Check(sample.Data, offsets, Trials, token);
    }

    /// <summary>Compares the last precinct with the released image and all other precincts with gray.</summary>
    /// <param name="result">The decoded image.</param>
    /// <param name="reference">The original single-precinct image.</param>
    /// <param name="prefix">The start position of the nonempty precinct.</param>
    /// <param name="token">Cancels comparison.</param>
    /// <returns>Whether every pixel belongs to the expected precinct.</returns>
    private static bool MatchesPrecincts(RedGreenBlueAlphaImage result, RedGreenBlueAlphaImage reference, ImageSize prefix, CancellationToken token)
    {
        for (var row = 0; row < result.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            for (var column = 0; column < result.Size.Width; column++)
            {
                var expected = row < prefix.Height || column < prefix.Width
                    ? Midpoint
                    : reference.Pixels.Span.Slice((((row - prefix.Height) * reference.Size.Width) + column - prefix.Width) * PixelBytes, PixelBytes);
                var actual = result.Pixels.Span.Slice(((row * result.Size.Width) + column) * PixelBytes, PixelBytes);
                if (!actual.SequenceEqual(expected))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Reads the released grayscale fixture.</summary>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The authored fixture bytes.</returns>
    private static Task<byte[]> ReadFixtureAsync(CancellationToken token) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", SourceFile), token);
}
