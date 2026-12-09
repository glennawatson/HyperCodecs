// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the sample formats a palette with a direct opacity channel can accept.</summary>
public sealed class Jp2PaletteValidationTests
{
    /// <summary>The outcome when the channels are accepted.</summary>
    private const string Accepted = "accepted";

    /// <summary>The outcome when the format is not supported.</summary>
    private const string NotSupported = "not supported";

    /// <summary>The outcome when the data is invalid.</summary>
    private const string Invalid = "invalid";

    /// <summary>The one-based number of the direct opacity channel.</summary>
    private const byte OpacityChannel = 4;

    /// <summary>The number of entries in the test palette.</summary>
    private const int Entries = 1 << Jpeg2000SamplePrecision.ByteBits;

    /// <summary>The mapping of one index component to three palette columns plus a direct fourth channel.</summary>
    private static readonly byte[] Mapping = [0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 1, 0x2, 0, 0, 0, 0];

    /// <summary>Accepts byte samples and rejects an opacity channel that is not unsigned eight-bit when premultiplied.</summary>
    /// <param name="bits">The precision of the opacity component.</param>
    /// <param name="signed">Whether the opacity component is signed.</param>
    /// <param name="expected">The expected outcome.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000SamplePrecision.ByteBits, false, Accepted)]
    [Arguments(Jpeg2000SamplePrecision.WordBits, false, NotSupported)]
    [Arguments(Jpeg2000SamplePrecision.ByteBits, true, NotSupported)]
    public async Task ValidateProfileInputs_PremultipliedOpacity_MustBeUnsignedBytes(int bits, bool signed, string expected) =>
        await Assert.That(Validate(Jp2PaletteInput.BuildBytePalette(Entries), new(bits, signed))).IsEqualTo(expected);

    /// <summary>Rejects signed direct opacity and unrepresentable premultiplied opacity while compiling.</summary>
    /// <param name="bits">The precision of the opacity component.</param>
    /// <param name="signed">Whether the opacity component is signed.</param>
    /// <param name="premultiplied">Whether the opacity is associated.</param>
    /// <param name="expected">The expected outcome.</param>
    /// <param name="token">Cancels compiling.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000SamplePrecision.ByteBits, true, false, Invalid)]
    [Arguments(Jpeg2000SamplePrecision.WordBits, false, true, NotSupported)]
    [Arguments(Jpeg2000SamplePrecision.ByteBits, false, true, Accepted)]
    public async Task Compile_DirectOpacity_MustBeUnsignedAndExactWhenPremultiplied(int bits, bool signed, bool premultiplied, string expected, CancellationToken token) =>
        await Assert.That(Compile(new(bits, signed), premultiplied, token)).IsEqualTo(expected);

    /// <summary>Rejects a palette column that is signed when its colour feeds a profile conversion.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ValidateProfileInputs_SignedPaletteColumn_IsNotSupported()
    {
        const int DepthOffset = Jp2PaletteBoxes.HeaderBytes;
        const byte SignedByte = 0x87;
        var palette = Jp2PaletteInput.BuildBytePalette(Entries);
        palette[DepthOffset] = SignedByte;

        await Assert.That(Validate(palette, new(Jpeg2000SamplePrecision.ByteBits, false))).IsEqualTo(NotSupported);
    }

    /// <summary>Builds channels with a direct opacity.</summary>
    /// <param name="premultiplied">Whether the opacity is associated.</param>
    /// <returns>The channel routing.</returns>
    private static Jp2Channels Channels(bool premultiplied) =>
        Jp2Channels.Opaque(Jpeg2000Header.ColorComponents) with { Components = 1, Opacity = OpacityChannel, Premultiplied = premultiplied };

    /// <summary>Checks the profile inputs for a premultiplied opacity component.</summary>
    /// <param name="palette">The PCLR payload.</param>
    /// <param name="precision">The component precision.</param>
    /// <returns>The outcome name.</returns>
    private static string Validate(byte[] palette, Jpeg2000SamplePrecision precision)
    {
        var boxes = Jp2PaletteBoxes.Create(palette, Mapping);
        try
        {
            Jp2Palette.ValidateProfileInputs(boxes, Channels(true), [precision]);
            return Accepted;
        }
        catch (NotSupportedException)
        {
            return NotSupported;
        }
    }

    /// <summary>Compiles the palette for one component.</summary>
    /// <param name="precision">The component precision.</param>
    /// <param name="premultiplied">Whether the opacity is associated.</param>
    /// <param name="token">Cancels compiling.</param>
    /// <returns>The outcome name.</returns>
    private static string Compile(Jpeg2000SamplePrecision precision, bool premultiplied, CancellationToken token)
    {
        var boxes = Jp2PaletteBoxes.Create(Jp2PaletteInput.BuildBytePalette(Entries), Mapping);
        var routes = new Jp2PaletteRoute[1];
        var entries = new uint[Entries];
        try
        {
            _ = Jp2Palette.Compile(boxes, Channels(premultiplied), [precision], routes, entries, token);
            return Accepted;
        }
        catch (NotSupportedException)
        {
            return NotSupported;
        }
        catch (InvalidDataException)
        {
            return Invalid;
        }
    }
}
