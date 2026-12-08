// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Checks the inter block syntax of the AV1 video decoder against tiles written symbol by symbol.</summary>
public sealed class Av1InterTileTests
{
    /// <summary>The side of the picture.</summary>
    private const int Side = 16;

    /// <summary>The number of named references.</summary>
    private const int Names = 7;

    /// <summary>The slot width in bits.</summary>
    private const int SlotBits = 3;

    /// <summary>The prime that spreads the gradient values.</summary>
    private const int GradientModulus = 251;

    /// <summary>A displacement of two pixels.</summary>
    private const int Two = 2;

    /// <summary>The displacement of the far vector, backwards.</summary>
    private const int FarLeft = -7;

    /// <summary>The displacement of the far vector, forwards.</summary>
    private const int FarDown = 4;

    /// <summary>The fraction symbol that completes a whole pixel.</summary>
    private const int Fraction = 3;

    /// <summary>The size of the width and height fields of the test sequence.</summary>
    private const int SizeBits = 8;

    /// <summary>Checks vectors in a frame that fixes whole pixel motion.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_WholePixelVectors_ShiftTheReference(CancellationToken cancellationToken)
    {
        var frame = new Av1InterFrame(Slots(), true, false, false, false);
        Av1TestMotionComponent back = new(true, 0, 1, 0, 0);
        Av1TestMotionComponent forward = new(false, 0, 0, 0, 0);
        await Assert.That(Matches(Decode(Vector(null, forward), frame, cancellationToken), 1, 0)).IsTrue();
        await Assert.That(Matches(Decode(Vector(back, null), frame, cancellationToken), 0, -Two)).IsTrue();
        await Assert.That(Matches(Decode(Vector(null, null), frame, cancellationToken), 0, 0)).IsTrue();
        Av1TestMotionComponent far = new(false, 1, 1, 0, 0);
        Av1TestMotionComponent farBack = new(true, Two, Two, 0, 0);
        await Assert.That(Matches(Decode(Vector(far, farBack), frame, cancellationToken), FarLeft, FarDown)).IsTrue();
    }

    /// <summary>Checks vectors in a frame that codes fractions and a high precision bit.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PreciseVectors_ShiftTheReference(CancellationToken cancellationToken)
    {
        var frame = new Av1InterFrame(Slots(), false, true, false, false);
        await Assert.That(Matches(Decode(Vector(null, new(false, 0, 0, Fraction, 1)), frame, cancellationToken), 1, 0)).IsTrue();
        await Assert.That(Matches(Decode(Vector(null, new(false, 0, 1, Fraction, 1)), frame, cancellationToken), Two, 0)).IsTrue();
        await Assert.That(Matches(Decode(Vector(new(false, 1, 0, Fraction, 1), null), frame, cancellationToken), 0, Fraction)).IsTrue();
    }

    /// <summary>Checks that vectors that need interpolation are refused.</summary>
    /// <param name="precise">Whether the frame codes the high precision bit.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_FractionalVector_ThrowsNotSupported(bool precise, CancellationToken cancellationToken)
    {
        var frame = new Av1InterFrame(Slots(), false, precise, false, false);
        var tile = Vector(null, precise ? new(false, 0, 0, Fraction, 0) : new Av1TestMotionComponent(false, 0, 0, 0, 0));
        await Assert.That(() => Decode(tile, frame, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that each reference name reads its own slot.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ReferenceNames_SelectTheirSlots(CancellationToken cancellationToken)
    {
        var frame = new Av1InterFrame(Slots(), true, false, true, false);
        for (var name = 0; name < Names; name++)
        {
            var output = Decode(new() { Reference = name, Frame = frame }, frame, cancellationToken);
            await Assert.That(output[0]).IsEqualTo(name == 0 ? Gradient(0, 0) : (byte)(name + 1));
        }
    }

    /// <summary>Checks the global motion choices and the interpolation filters that follow them.</summary>
    /// <param name="missing">Whether the temporal scan found no motion field.</param>
    /// <param name="dual">Whether the sequence has dual filters.</param>
    /// <param name="interIntra">Whether the sequence has inter-intra prediction.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, true, false)]
    [Arguments(false, true, true)]
    public async Task Decode_NonIdentityGlobalMotion_ReadsTheFilters(bool missing, bool dual, bool interIntra, CancellationToken cancellationToken)
    {
        var tools = (dual ? Av1VideoTools.DualFilter : Av1VideoTools.None) | (interIntra ? Av1VideoTools.InterIntra : Av1VideoTools.None);
        var frame = new Av1InterFrame(Slots(), true, false, true, missing);
        var tile = new Av1TestInterTile { IdentityGlobal = false, Frame = frame, Tools = tools };
        await Assert.That(Matches(Decode(tile, frame, cancellationToken, tools), 0, 0)).IsTrue();
        var explicitMotion = new Av1TestInterTile { ExplicitMotion = true, Frame = frame, Tools = tools };
        await Assert.That(Matches(Decode(explicitMotion, frame, cancellationToken, tools), 0, 0)).IsTrue();
    }

    /// <summary>Checks that blocks outside the supported subset are refused.</summary>
    /// <param name="problem">The unsupported feature.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("split")]
    [Arguments("residual")]
    [Arguments("intra")]
    [Arguments("inter-intra")]
    public async Task Decode_UnsupportedBlocks_ThrowNotSupported(string problem, CancellationToken cancellationToken)
    {
        var frame = new Av1InterFrame(Slots(), true, false, false, false);
        var tools = problem == "inter-intra" ? Av1VideoTools.InterIntra : Av1VideoTools.None;
        var tile = new Av1TestInterTile { Split = problem == "split", Skip = problem != "residual", Inter = problem != "intra", InterIntra = problem == "inter-intra" };
        await Assert.That(() => Decode(tile, frame, cancellationToken, tools)).Throws<NotSupportedException>();
    }

    /// <summary>Builds a tile that codes the given vector components.</summary>
    /// <param name="vertical">The vertical component, or none.</param>
    /// <param name="horizontal">The horizontal component, or none.</param>
    /// <returns>The tile builder.</returns>
    private static Av1TestInterTile Vector(Av1TestMotionComponent? vertical, Av1TestMotionComponent? horizontal) =>
        new() { ExplicitMotion = true, Vertical = vertical, Horizontal = horizontal };

    /// <summary>Packs slot i for reference name i.</summary>
    /// <returns>The packed slots.</returns>
    private static uint Slots()
    {
        uint packed = 0;
        for (var name = 0; name < Names; name++)
        {
            packed |= (uint)name << (name * SlotBits);
        }

        return packed;
    }

    /// <summary>Gets a gradient sample.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The sample.</returns>
    private static byte Gradient(int x, int y) => (byte)(((x * Side) + y) % GradientModulus);

    /// <summary>Checks that a decoded picture is the gradient moved by the vector, with the edges repeated.</summary>
    /// <param name="output">The decoded picture.</param>
    /// <param name="x">The horizontal displacement.</param>
    /// <param name="y">The vertical displacement.</param>
    /// <returns>Whether every sample matches.</returns>
    private static bool Matches(byte[] output, int x, int y)
    {
        for (var row = 0; row < Side; row++)
        {
            for (var column = 0; column < Side; column++)
            {
                var expected = Gradient(Math.Clamp(column + x, 0, Side - 1), Math.Clamp(row + y, 0, Side - 1));
                if (output[(row * Side) + column] != expected)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Writes a tile for the frame and decodes it with a gradient in slot zero and flat pictures in the others.</summary>
    /// <param name="tile">The tile builder.</param>
    /// <param name="frame">The frame motion options.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <param name="tools">The sequence tools.</param>
    /// <returns>The decoded luma.</returns>
    private static byte[] Decode(Av1TestInterTile tile, Av1InterFrame frame, CancellationToken cancellationToken, Av1VideoTools tools = Av1VideoTools.None)
    {
        var references = new Av1ReferenceState(Side * Side);
        for (var slot = 0; slot < Names; slot++)
        {
            var buffer = references.FindSpare();
            var plane = references.Rent(buffer);
            for (var index = 0; index < plane.Length; index++)
            {
                plane[index] = slot == 0 ? Gradient(index % Side, index / Side) : (byte)(slot + 1);
            }

            references.Refresh(1 << slot, new(buffer, Av1FrameKind.Key, 0, true, true));
        }

        tile.Frame = frame;
        tile.Tools = tools;
        var sequence = new Av1VideoSequence(new(Side, Side), SizeBits, SizeBits, SizeBits * SizeBits, 0, 0, 0, tools, false, false, false);
        var header = new Av1VideoFrameHeader(new(Av1FrameKind.Inter, true, false, false), new(0, 0, false, false, false), frame, -1, 0, 0, 0, true);
        var output = new byte[Side * Side];
        Av1InterTile.Decode(tile.Build(), sequence, header, new(Side, Side), references, output, cancellationToken);
        return output;
    }
}
