// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Exercises the bounds and ordering of the tile-part packet stream.</summary>
public sealed class Jpeg2000TilePartTests
{
    /// <summary>The released grayscale image with one original LL code-block.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>The number of tiles per axis of the small mutation fixture.</summary>
    private const int SmallSide = 2;

    /// <summary>Checks indexed packet streams with interleaved, empty and unknown-count tile-parts.</summary>
    /// <param name="width">The number of tiles across the image.</param>
    /// <param name="height">The number of tiles down the image.</param>
    /// <param name="mode">The split and optional empty part configuration.</param>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes once the full canvas matches the unsplit decode.</returns>
    [Test]
    [Arguments(1, 1, 0)]
    [Arguments(2, 2, 0)]
    [Arguments(2, 2, 1)]
    [Arguments(9, 8, 2)]
    public async Task Decode_InterleavedPartsMatchTheUnsplitImage(int width, int height, int mode, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TilePartInput.Build(original, new(width, height), (Jpeg2000TilePartInput.Mode)mode, token);
        var reference = ImageDecoders.Load(sample.Reference, token);
        var result = ImageDecoders.Load(sample.Data, token);

        await Assert.That(result.Size).IsEqualTo(sample.Size);
        await Assert.That(result.Pixels.Span.SequenceEqual(reference.Pixels.Span)).IsTrue();
    }

    /// <summary>Rejects a packet that would need to read its last code-block byte from the next part.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes when the invalid tile-part boundary is rejected.</returns>
    [Test]
    public async Task Decode_DoesNotBorrowPacketBytesAcrossTileParts(CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TilePartInput.Build(original, new(SmallSide, SmallSide), Jpeg2000TilePartInput.Mode.BrokenBoundary, token);

        await Assert.That(() => ImageDecoders.Load(sample.Data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a repeated part number, a conflicting total and a missing declared part.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes when the three malformed headers have been checked.</returns>
    [Test]
    public async Task Decode_RejectsBadPartNumberAndCount(CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TilePartInput.Build(original, new(SmallSide, SmallSide), Jpeg2000TilePartInput.Mode.WholePackets, token);
        var repeated = sample.Data.AsSpan().ToArray();
        repeated[sample.SecondRound + Jpeg2000TilePartInput.NumberOffset] = 0;
        var contradictory = sample.Data.AsSpan().ToArray();
        contradictory[sample.Last + Jpeg2000TilePartInput.CountOffset]++;
        var missing = new byte[sample.Last + sizeof(ushort)];
        sample.Data.AsSpan(0, sample.Last).CopyTo(missing);
        sample.Data.AsSpan(sample.Data.Length - sizeof(ushort)).CopyTo(missing.AsSpan(sample.Last));

        await Assert.That(() => ImageDecoders.Load(repeated, token)).Throws<InvalidDataException>();
        await Assert.That(() => ImageDecoders.Load(contradictory, token)).Throws<InvalidDataException>();
        await Assert.That(() => ImageDecoders.Load(missing, token)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts the final legal part ordinal and rejects the reserved value immediately after it.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes when the part-count limit is checked.</returns>
    [Test]
    public async Task Decode_AllowsMaximumPartCount(CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TilePartInput.BuildLongSequence(original, token);
        var expected = ImageDecoders.Load(original, token);
        var actual = ImageDecoders.Load(sample.Data, token);
        await Assert.That(actual.Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();

        sample.Data[sample.Last + Jpeg2000TilePartInput.NumberOffset] = byte.MaxValue;
        await Assert.That(() => ImageDecoders.Load(sample.Data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Allows unspecified part counts without forgetting a count declared by an earlier part.</summary>
    /// <param name="previouslyDeclared">Whether the first part declares the correct total.</param>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after verifying the full image.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_ContinuesWithUnspecifiedPartCounts(bool previouslyDeclared, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TilePartInput.Build(original, new(1, 1), Jpeg2000TilePartInput.Mode.MiddleEmpty, token);
        if (!previouslyDeclared)
        {
            sample.Data[sample.First + Jpeg2000TilePartInput.CountOffset] = 0;
        }

        sample.Data[sample.SecondRound + Jpeg2000TilePartInput.CountOffset] = 0;
        sample.Data[sample.Last + Jpeg2000TilePartInput.CountOffset] = 0;
        var expected = ImageDecoders.Load(sample.Reference, token);
        var actual = ImageDecoders.Load(sample.Data, token);

        await Assert.That(actual.Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();
    }

    /// <summary>Rejects an unspecified-count continuation after the previously declared final part.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes when the extra part is rejected.</returns>
    [Test]
    public async Task Decode_RejectsExtraPartWithUnspecifiedCount(CancellationToken token)
    {
        const byte Declared = 2;
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TilePartInput.Build(original, new(1, 1), Jpeg2000TilePartInput.Mode.MiddleEmpty, token);
        sample.Data[sample.First + Jpeg2000TilePartInput.CountOffset] = Declared;
        sample.Data[sample.SecondRound + Jpeg2000TilePartInput.CountOffset] = Declared;
        sample.Data[sample.Last + Jpeg2000TilePartInput.CountOffset] = 0;

        await Assert.That(() => ImageDecoders.Load(sample.Data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an omitted raster tile even when every remaining tile has a complete packet stream.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes once the missing tile is detected.</returns>
    [Test]
    public async Task Decode_RejectsMissingRasterTile(CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TileInput.Build(original, new(SmallSide, SmallSide), wavelet: true, empty: false, token);
        var missing = new byte[sample.Data.Length - (sample.SecondTile - sample.FirstTile)];
        sample.Data.AsSpan(0, sample.FirstTile).CopyTo(missing);
        sample.Data.AsSpan(sample.SecondTile).CopyTo(missing.AsSpan(sample.FirstTile));

        await Assert.That(() => ImageDecoders.Load(missing, token)).Throws<InvalidDataException>();
    }

    /// <summary>Fuzzes the markers of the first, continuation and last tile-parts.</summary>
    /// <param name="token">Cancels reading and fuzzing.</param>
    /// <returns>A task that completes after the generated mutations run.</returns>
    [Test]
    public async Task MutatedParts_StayWithinTheDeclaredCanvas(CancellationToken token)
    {
        const int Trials = 192;
        const int Header = Jpeg2000TilePartInput.CountOffset + 1 + sizeof(ushort);
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TilePartInput.Build(original, new(SmallSide, SmallSide), Jpeg2000TilePartInput.Mode.MiddleEmpty, token);
        var positions = Gen.OneOf(
            Gen.Int[sample.First, sample.First + Header - 1],
            Gen.Int[sample.SecondRound, sample.SecondRound + Header - 1],
            Gen.Int[sample.Last, sample.Last + Header - 1]);
        Jpeg2000HeaderMutations.Check(sample.Data, positions, Trials, token);
    }

    /// <summary>Reads the original single-block fixture from the published asset set.</summary>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The original codestream.</returns>
    private static Task<byte[]> ReadFixtureAsync(CancellationToken token) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture), token);
}
