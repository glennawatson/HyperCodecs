// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.JpegXl;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XL entropy descriptions and prediction tree states with codestreams built bit by bit.</summary>
public sealed class JpegXlEntropyStreamTests
{
    /// <summary>The token of a residual of plus one.</summary>
    private const uint PlusOne = 0x02;

    /// <summary>The first token of a run in the standard configuration.</summary>
    private const uint FirstRunToken = 0xE0;

    /// <summary>The width of the prefix codes of run streams.</summary>
    private const int RunLog = 0x0A;

    /// <summary>A token that expands past the largest hybrid integer when the split exponent is zero.</summary>
    private const uint OversizedToken = 0x28;

    /// <summary>Rejects residual entropy descriptions that are not valid.</summary>
    /// <param name="entropy">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(typeof(JpegXlEntropyCases), nameof(JpegXlEntropyCases.InvalidResiduals))]
    [MethodDataSource(typeof(JpegXlEntropyCases), nameof(JpegXlEntropyCases.InvalidNumeralSystemResiduals))]
    public async Task Decode_InvalidResidualEntropy_ThrowsInvalidData(JpegXlStreamCase entropy, CancellationToken cancellationToken)
    {
        var group = Single(PlusOne) with { ResidualEntropy = entropy.Transforms };
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a token that expands past the range of a hybrid integer.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_HybridIntegerOverflow_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var group = Single(OversizedToken) with { ResidualSplit = 0 };
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes runs of the previous sample whose length matches the samples left.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_RunThatFillsTheImage_ReturnsTheImage(CancellationToken cancellationToken)
    {
        var group = Runs(1, custom: true);
        var pixels = Decode(group, cancellationToken);
        await Assert.That(Array.TrueForAll(pixels, static value => value == 0)).IsTrue();
    }

    /// <summary>Rejects a run that is longer than the samples left.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_RunPastTheEnd_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var group = Runs(0x02, custom: false);
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a shortest run length given with extra bits, which is longer than the samples left.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_RunWithLargeShortestLength_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const uint LargeMinimum = 0x03;
        var group = Runs(0, custom: false) with { ResidualEntropy = static bits => JpegXlEntropyCases.WriteRunResiduals(bits, false, RunLog, LargeMinimum) };
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes a stream whose first run token is the large selector value, which no token of the alphabet reaches.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_RunsWithLargeFirstRunToken_ReturnsTheImage(CancellationToken cancellationToken)
    {
        const uint LargeThreshold = 0x02;
        var group = Single(PlusOne) with { ResidualEntropy = static bits => JpegXlEntropyCases.WriteRunResiduals(bits, LargeThreshold, RunLog, 0) };
        var pixels = Decode(group, cancellationToken);
        await Assert.That(pixels[0]).IsEqualTo((byte)1);
    }

    /// <summary>Rejects a prediction tree whose numeral system state does not end at the final state.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_TreeStateNotFinal_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var group = Single(PlusOne) with { Tree = [], TreeEntropy = static bits => JpegXlEntropyCases.WriteSingleSymbolTree(bits, 0) };
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes a prediction tree coded with a numeral system that ends at the final state.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_TreeStateFinal_ReturnsTheImage(CancellationToken cancellationToken)
    {
        var group = Single(PlusOne) with { Tree = [], TreeEntropy = static bits => JpegXlEntropyCases.WriteSingleSymbolTree(bits, JpegXlAsymmetricNumeralSystemTable.FinalState) };
        var pixels = Decode(group, cancellationToken);
        await Assert.That(pixels[0]).IsEqualTo((byte)1);
    }

    /// <summary>Rejects a simple context map that never uses one of the distribution numbers below its largest.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_ContextMapSkippingADistribution_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int TreeContexts = 6;
        const uint TwoBitEntries = 2;
        const uint SkippedEntry = 2;
        var group = Single(PlusOne) with
        {
            Tree = [],
            TreeEntropy = static bits =>
            {
                bits.Write(0, 1);
                bits.Write(1, 1);
                bits.Write(TwoBitEntries, JpegXlBits.Selector);
                for (var context = 0; context < TreeContexts; context++)
                {
                    bits.Write(context == TreeContexts - 1 ? SkippedEntry : 0, (int)TwoBitEntries);
                }
            },
        };
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects global Modular data that is not the default when either flag is clear.</summary>
    /// <param name="first">The first flag.</param>
    /// <param name="second">The second flag.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(false, false)]
    public async Task Decode_NonDefaultGlobalModularData_ThrowsNotSupported(bool first, bool second, CancellationToken cancellationToken)
    {
        var group = Single(PlusOne) with { DefaultGlobalFirst = first, DefaultGlobalSecond = second };
        await Assert.That(() => Decode(group, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Gets a one-pixel group whose first sample starts a run, followed by the distance token of one.</summary>
    /// <param name="extra">The run length token, which adds two copies of the previous sample.</param>
    /// <param name="custom">Whether the first run token is a custom value.</param>
    /// <returns>The group.</returns>
    private static JpegXlTestGroup Runs(uint extra, bool custom) =>
        new(new(1, 1), [JpegXlTestNode.Leaf(0)], [[FirstRunToken + extra, 1], [], [], []]) { ResidualEntropy = bits => JpegXlEntropyCases.WriteRunResiduals(bits, custom, RunLog) };

    /// <summary>Gets a one-pixel group with a zero-predictor leaf and the same residual token in every channel.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The group.</returns>
    private static JpegXlTestGroup Single(uint token) => new(new(1, 1), [JpegXlTestNode.Leaf(0)], [[token], [token], [token], [token]]);

    /// <summary>Decodes a built group to packed pixels.</summary>
    /// <param name="group">The group.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pixels.</returns>
    private static byte[] Decode(JpegXlTestGroup group, CancellationToken cancellationToken)
    {
        var pixels = new byte[group.Size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(group.Build(), pixels, cancellationToken);
        return pixels;
    }
}
