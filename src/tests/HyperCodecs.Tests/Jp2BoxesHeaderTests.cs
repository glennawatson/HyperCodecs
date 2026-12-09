// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks box sequencing rules of JP2, JPX and JPH wrappers on hand-built files.</summary>
public sealed class Jp2BoxesHeaderTests
{
    /// <summary>The length of the fixed image header payload.</summary>
    private const int ImageHeaderBytes = 14;

    /// <summary>The position of the unknown-colourspace flag in the image header.</summary>
    private const int UnknownColorOffset = 12;

    /// <summary>The position of the low byte of the height in the image header.</summary>
    private const int HeightOffset = 3;

    /// <summary>The position of the low byte of the width in the image header.</summary>
    private const int WidthOffset = 7;

    /// <summary>The position of the low byte of the component count in the image header.</summary>
    private const int ComponentOffset = 9;

    /// <summary>The position of the sample depth in the image header.</summary>
    private const int DepthOffset = 10;

    /// <summary>The position of the compression type in the image header.</summary>
    private const int CompressionOffset = 11;

    /// <summary>The depth descriptor of unsigned eight-bit samples, which is also the code of JPEG 2000 compression.</summary>
    private const byte UnsignedByte = 7;

    /// <summary>The length of a second codestream box.</summary>
    private const int Pair = 2;

    /// <summary>The number of colour channels of an RGB image.</summary>
    private const int Colors = 3;

    /// <summary>Gets the enumerated sRGB colour specification.</summary>
    private static ReadOnlySpan<byte> SrgbSpecification => [1, 0, 0, 0, 0, 0, 0x10];

    /// <summary>Gets the enumerated grayscale colour specification.</summary>
    private static ReadOnlySpan<byte> GraySpecification => [1, 0, 0, 0, 0, 0, 0x11];

    /// <summary>Rejects a second default or codestream header in a JPX file without a baseline fallback.</summary>
    /// <param name="type">The duplicated header box type.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("jp2h")]
    [Arguments("jpch")]
    public async Task ReadFileBoxes_DuplicateHeader_Throws(string type, CancellationToken token)
    {
        var header = Boxed(type, []);
        var file = Jpx(false, header, header, Boxed("jp2c", Stub()));

        await Assert.That(() => CodestreamLength(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a second compositing layer header in a JPX file without a baseline fallback.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadFileBoxes_DuplicateLayerHeader_Throws(CancellationToken token)
    {
        var header = Boxed("jplh", []);
        var file = Jpx(false, header, header, Boxed("jp2c", Stub()));

        await Assert.That(() => CodestreamLength(file, token)).Throws<NotSupportedException>();
    }

    /// <summary>Keeps the first codestream header and ignores later ones when a baseline fallback is declared.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadFileBoxes_BaselineDuplicateHeaders_KeepsTheFirst(CancellationToken token)
    {
        var codestream = Boxed("jpch", [1]);
        var layer = Boxed("jplh", [1]);
        var file = Jpx(true, codestream, codestream, layer, layer, Boxed("jp2c", Stub()), Boxed("jp2c", new byte[Pair]));

        await Assert.That(CodestreamLength(file, token)).IsEqualTo(Colors + 1);
        await Assert.That(HasHeaders(file, token)).IsTrue();
    }

    /// <summary>Rejects repeated requirements, a composition or a second codestream without a baseline fallback and ignores them with one.</summary>
    /// <param name="type">The type of the extra box.</param>
    /// <param name="baseline">Whether the file declares the baseline fallback.</param>
    /// <param name="accepted">Whether the file is read.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("rreq", false, false)]
    [Arguments("comp", false, false)]
    [Arguments("comp", true, true)]
    [Arguments("ftbl", false, false)]
    [Arguments("ftbl", true, true)]
    [Arguments("jp2c", false, false)]
    [Arguments("zzzz", false, true)]
    [Arguments("AAAA", false, true)]
    [Arguments("dbug", true, true)]
    [Arguments("rreq", true, false)]
    [Arguments("jp2c", true, true)]
    public async Task ReadFileBoxes_ExtraBox_NeedsTheBaselineFallback(string type, bool baseline, bool accepted, CancellationToken token)
    {
        var file = Jpx(baseline, Boxed("jp2c", Stub()), Boxed(type, []));

        if (accepted)
        {
            await Assert.That(CodestreamLength(file, token)).IsEqualTo(Colors + 1);
        }
        else
        {
            await Assert.That(() => CodestreamLength(file, token)).Throws<Exception>();
        }
    }

    /// <summary>Rejects a box whose length is smaller than its own header.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadFileBoxes_BoxShorterThanItsHeader_Throws(CancellationToken token)
    {
        var file = Jp2Wrapper("jp2 ", "jp2 ", [0, 0, 0, 0x4, (byte)'j', (byte)'p', (byte)'2', (byte)'c']);

        await Assert.That(() => CodestreamLength(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Falls back to the JP2 reading rules for a JPX major brand that only lists JP2 compatibility.</summary>
    /// <param name="listed">Whether the compatibility list names JP2.</param>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ReadFileBoxes_JpxMajorBrandWithoutJpxCompatibility_UsesJp2OrRejects(bool listed, CancellationToken token)
    {
        var file = Jp2File("jpx ", listed ? "jp2 " : "abcd");

        if (listed)
        {
            await Assert.That(CodestreamLength(file, token)).IsEqualTo(Colors + 1);
        }
        else
        {
            await Assert.That(() => CodestreamLength(file, token)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Keeps the first supported colour declaration of a JP2 header.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRasterChannels_SecondColorBox_IsIgnored(CancellationToken token)
    {
        var header = Boxed("jp2h", [.. Boxed("ihdr", ImageHeader(Colors, false)), .. Boxed("colr", SrgbSpecification), .. Boxed("colr", GraySpecification)]);
        var file = Jp2Wrapper("jp2 ", "jp2 ", header, Boxed("jp2c", Stub()));

        await Assert.That(GreenChannel(file, token)).IsEqualTo(1);
    }

    /// <summary>Renders a JPH file that leaves its colourspace unspecified as grayscale or RGB.</summary>
    /// <param name="components">The number of components.</param>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(Colors)]
    public async Task ReadRasterChannels_UnspecifiedJphColorSpace_UsesTheComponentCount(int components, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { HighThroughput = true };
        Jpeg2000Encoder.EncodePackedCodestream(new byte[components], new(new(1, 1), components, Jpeg2000SamplePrecision.ByteBits), options, writer, token);
        var header = Boxed("jp2h", Boxed("ihdr", ImageHeader(components, true)));
        var file = Jp2Wrapper("jph ", "jph ", header, Boxed("jp2c", writer.WrittenSpan.ToArray()));

        await Assert.That(GreenChannel(file, token)).IsEqualTo(components == 1 ? 0 : 1);
    }

    /// <summary>Requires exactly one nonempty box of each channel metadata type.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadUniqueBox_DuplicateOrShortBox_Throws()
    {
        await Assert.That(Jp2Boxes.ReadUniqueBox([], new byte[Pair], Pair).Length).IsEqualTo(Pair);
        await Assert.That(static () => Jp2Boxes.ReadUniqueBox(new byte[1], new byte[Pair], Pair).Length).Throws<InvalidDataException>();
        await Assert.That(static () => Jp2Boxes.ReadUniqueBox([], new byte[1], Pair).Length).Throws<InvalidDataException>();
    }

    /// <summary>Builds a codestream box payload that the box readers do not inspect.</summary>
    /// <returns>Four bytes.</returns>
    private static byte[] Stub() => new byte[Colors + 1];

    /// <summary>Builds a one-pixel image header.</summary>
    /// <param name="components">The component count.</param>
    /// <param name="unspecified">Whether the colourspace is flagged as unknown.</param>
    /// <returns>The IHDR payload.</returns>
    private static byte[] ImageHeader(int components, bool unspecified)
    {
        var header = new byte[ImageHeaderBytes];
        header[HeightOffset] = 1;
        header[WidthOffset] = 1;
        header[ComponentOffset] = (byte)components;
        header[DepthOffset] = UnsignedByte;
        header[CompressionOffset] = UnsignedByte;
        header[UnknownColorOffset] = unspecified ? (byte)1 : (byte)0;
        return header;
    }

    /// <summary>Writes one box.</summary>
    /// <param name="type">The four-character type.</param>
    /// <param name="payload">The contents.</param>
    /// <returns>The complete box.</returns>
    private static byte[] Boxed(string type, ReadOnlySpan<byte> payload)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(writer, System.Text.Encoding.ASCII.GetBytes(type), payload);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Builds a file from the signature, a file type and boxes.</summary>
    /// <param name="major">The major brand.</param>
    /// <param name="compatible">The compatibility brand.</param>
    /// <param name="boxes">The boxes after the file type.</param>
    /// <returns>The file.</returns>
    private static byte[] Jp2Wrapper(string major, string compatible, params byte[][] boxes)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(writer, "ftyp"u8, [.. System.Text.Encoding.ASCII.GetBytes(major), 0, 0, 0, 0, .. System.Text.Encoding.ASCII.GetBytes(compatible)]);
        foreach (var box in boxes)
        {
            writer.Write(box);
        }

        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Builds a JP2 file with a three-component header.</summary>
    /// <param name="major">The major brand.</param>
    /// <param name="compatible">The compatibility brand.</param>
    /// <returns>The file.</returns>
    private static byte[] Jp2File(string major, string compatible) => Jp2Wrapper(
        major,
        compatible,
        Boxed("jp2h", [.. Boxed("ihdr", ImageHeader(Colors, false)), .. Boxed("colr", SrgbSpecification)]),
        Boxed("jp2c", Stub()));

    /// <summary>Builds a JPX file with or without a baseline fallback declaration.</summary>
    /// <param name="baseline">Whether the file declares the baseline fallback.</param>
    /// <param name="boxes">The boxes after the reader requirements.</param>
    /// <returns>The file.</returns>
    private static byte[] Jpx(bool baseline, params byte[][] boxes)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(writer, "ftyp"u8, baseline ? [.. "jpx "u8, 0, 0, 0, 1, .. "jpx "u8, .. "jpxb"u8] : [.. "jpx "u8, 0, 0, 0, 0, .. "jpx "u8]);
        Jp2OpacityInput.WriteBox(writer, "rreq"u8, baseline ? [1, 1, 1, 0, 1, 0, 0x5, 1, 0, 0] : [1, 0, 0, 0, 0, 0, 0]);
        foreach (var box in boxes)
        {
            writer.Write(box);
        }

        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Reads the codestream length of a file.</summary>
    /// <param name="file">The file bytes.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The length of the selected codestream.</returns>
    private static int CodestreamLength(byte[] file, CancellationToken token) => Jp2Boxes.ReadFileBoxes(file, token).Codestream.Length;

    /// <summary>Checks whether a file keeps both its codestream and layer headers.</summary>
    /// <param name="file">The file bytes.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>Whether both headers were retained.</returns>
    private static bool HasHeaders(byte[] file, CancellationToken token)
    {
        var boxes = Jp2Boxes.ReadFileBoxes(file, token);
        return boxes.HeaderBoxes.Codestream.Present && boxes.HeaderBoxes.Layer.Present;
    }

    /// <summary>Reads the channel map of a file and returns its green channel.</summary>
    /// <param name="file">The file bytes.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The zero-based green channel.</returns>
    private static int GreenChannel(byte[] file, CancellationToken token)
    {
        var boxes = Jp2Boxes.ReadFileBoxes(file, token);
        return Jp2Boxes.ReadRasterChannels(boxes, token, out _, out _).Green;
    }
}
