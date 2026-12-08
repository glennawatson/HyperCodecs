// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex K scope resolution and the component API against crafted codestreams.</summary>
public sealed class Jpeg2000NonlinearDecodeTests
{
    /// <summary>The width of the generated image.</summary>
    private const int Width = 4;

    /// <summary>The buffer length that receives decoded samples.</summary>
    private const int BufferLength = 0x40;

    /// <summary>A selector for a component that the codestream does not have.</summary>
    private static readonly byte[] MissingComponent = [0x00, 0x05, 0x07, 0x00];

    /// <summary>An all-component marker that disables the transform.</summary>
    private static readonly byte[] Disable = [0xFF, 0xFF, 0x07, 0x00];

    /// <summary>Reports the precision after the inverse point transform.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetComponentInformation_Lookup_ReportsTheOutputPrecision(CancellationToken token)
    {
        var source = Jpeg2000NonlinearInput.WithMain(Gray(token), Jpeg2000NonlinearInput.Invert);
        var precisions = new Jpeg2000SamplePrecision[1];

        var information = Jpeg2000Decoder.GetComponentInformation(source, precisions, token);

        await Assert.That(information.Components).IsEqualTo(1);
        await Assert.That(precisions[0]).IsEqualTo(new(0x10, true));
    }

    /// <summary>Applies the transform when decoding component planes.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeComponents_Gamma_MatchesPlanarDecode(CancellationToken token)
    {
        var source = Jpeg2000NonlinearInput.WithMain(Gray(token), Jpeg2000NonlinearInput.SquareRoot);
        var components = new int[BufferLength];
        var planar = new int[BufferLength];

        _ = Jpeg2000Decoder.DecodeComponents(source, components, token);
        _ = Jpeg2000Decoder.DecodePlanar(source, planar, token);

        await Assert.That(components).IsEquivalentTo(planar);
        var untransformed = new int[BufferLength];
        _ = Jpeg2000Decoder.DecodePlanar(Gray(token), untransformed, token);
        await Assert.That(components).IsNotEquivalentTo(untransformed);
    }

    /// <summary>Rejects an output range that the component API cannot carry.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeComponents_WideOutput_Throws(CancellationToken token)
    {
        var source = Jpeg2000NonlinearInput.WithMain(Gray(token), Jpeg2000NonlinearInput.Wide);

        await Assert.That(() => Decode(source, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a selector outside the components and a repeated selector.</summary>
    /// <param name="repeat">Whether to repeat an all-component marker instead of naming a missing component.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DecodePlanar_InvalidSelector_Throws(bool repeat, CancellationToken token)
    {
        var first = Jpeg2000NonlinearInput.WithMain(Gray(token), repeat ? Disable : MissingComponent);
        var source = repeat ? Jpeg2000NonlinearInput.WithMain(first, Disable) : first;

        await Assert.That(() => Decode(source, token)).Throws<InvalidDataException>();
    }

    /// <summary>Applies the transform to tiles that continue over several tile-parts and skips tiles with no samples.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_TileParts_AppliesTheTransformPerTile(CancellationToken token)
    {
        const int GridColumns = 17;
        const int GridRows = 9;
        var original = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg2000.j2k"), token).ConfigureAwait(false);
        var sample = Jpeg2000TilePartInput.Build(original, new(GridColumns, GridRows), Jpeg2000TilePartInput.Mode.WholePackets, token);
        var source = Jpeg2000NonlinearInput.WithMain(sample.Data, Jpeg2000NonlinearInput.SquareRoot);
        var plain = new int[sample.Size.Width * sample.Size.Height];
        var transformed = new int[plain.Length];

        _ = Jpeg2000Decoder.DecodePlanar(sample.Data, plain, token);
        _ = Jpeg2000Decoder.DecodePlanar(source, transformed, token);

        await Assert.That(transformed).IsNotEquivalentTo(plain);
    }

    /// <summary>Skips tiles that have no samples at the reduced resolution.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_EmptyReducedTile_IsSkipped(CancellationToken token)
    {
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(1, 1), DecompositionLevels = 1 };
        var raw = Jpeg2000NonlinearInput.EncodeGray([0x00, 0x40, 0x80, 0xFF], new(Width, 1), options, token);
        var source = Jpeg2000NonlinearInput.WithMain(raw, Jpeg2000NonlinearInput.SquareRoot);
        var decoded = new int[BufferLength];

        var information = Jpeg2000Decoder.DecodePlanar(source, decoded, 1, token);

        await Assert.That(information.Size.Width).IsEqualTo(Width >> 1);
    }

    /// <summary>Encodes four gray samples without a transform.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The Part 1 codestream.</returns>
    private static byte[] Gray(CancellationToken token) => Jpeg2000NonlinearInput.EncodeGray([0x00, 0x40, 0x80, 0xFF], new(Width, 1), Jpeg2000EncodingOptions.Default, token);

    /// <summary>Decodes component planes into a generous buffer.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void Decode(byte[] source, CancellationToken token)
    {
        var samples = new int[BufferLength];
        _ = Jpeg2000Decoder.DecodeComponents(source, samples, token);
    }
}
