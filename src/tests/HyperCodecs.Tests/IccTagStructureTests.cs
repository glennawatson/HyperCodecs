// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks ICC tag headers, device signatures and legacy lookup bounds directly.</summary>
public sealed class IccTagStructureTests
{
    /// <summary>The length of a lut8Type header.</summary>
    private const int ShortHeader = 48;

    /// <summary>The length of a lut16Type header.</summary>
    private const int LongHeader = 52;

    /// <summary>The number of channels used by the legacy lookup tags.</summary>
    private const int Channels = 3;

    /// <summary>The length of a generic tag buffer.</summary>
    private const int TagLength = 0x100;

    /// <summary>The length of a v2 description with room for ten ASCII bytes.</summary>
    private const int DescriptionLength = 100;

    /// <summary>The offset of the description's ASCII count.</summary>
    private const int AsciiCountOffset = 8;

    /// <summary>The offset of the first parametric coefficient.</summary>
    private const int CoefficientsOffset = 12;

    /// <summary>The fixed-point encoding of two.</summary>
    private const int FixedTwo = 0x20000;

    /// <summary>Counts the channels of standard, multichannel and reserved signatures.</summary>
    /// <param name="signature">The device space signature.</param>
    /// <param name="expected">The expected channel count.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x32434C52U, 0x02)]
    [Arguments(0x39434C52U, 0x09)]
    [Arguments(0x41434C52U, 0x0A)]
    [Arguments(0x46434C52U, 0x0F)]
    [Arguments(0x31434C52U, 0)]
    [Arguments(0x3A434C52U, 0)]
    [Arguments(0x47434C52U, 0)]
    [Arguments(0x58585858U, 0)]
    public async Task Count_Signature_ReturnsTheChannelCount(uint signature, int expected) =>
        await Assert.That(IccDeviceSpace.Count(signature)).IsEqualTo(expected);

    /// <summary>Rejects tone curve elements that are too short to hold their header.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Read_TruncatedCurve_Throws() =>
        await Assert.That(static () => IccCurveReader.Read(new byte[CoefficientsOffset - 1], CancellationToken.None)).Throws<InvalidDataException>();

    /// <summary>Rejects a curve that starts beyond the tag.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ReadDefinition_OffsetPastTag_Throws() =>
        await Assert.That(static () => IccCurveReader.ReadDefinition(new byte[TagLength], TagLength + 1, CancellationToken.None, out _)).Throws<InvalidDataException>();

    /// <summary>Rejects parametric curves with missing coefficients, a nonzero reserved word or an undefined breakpoint.</summary>
    /// <param name="function">The function number.</param>
    /// <param name="reserved">The reserved word after the function.</param>
    /// <param name="count">The number of coefficients written.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(4, 0, 4)]
    [Arguments(0, 1, 1)]
    [Arguments(1, 0, 3)]
    [Arguments(2, 0, 4)]
    public async Task Read_MalformedParametricCurve_Throws(int function, int reserved, int count)
    {
        var data = new byte[CoefficientsOffset + (count * sizeof(int))];
        "para"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(AsciiCountOffset), (ushort)function);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(AsciiCountOffset + sizeof(ushort)), (ushort)reserved);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(CoefficientsOffset), FixedTwo);
        await Assert.That(() => IccCurveReader.Read(data, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects lookup tags whose header is short or disagrees with the profile spaces.</summary>
    /// <param name="signature">The tag type.</param>
    /// <param name="inputs">The declared input channels.</param>
    /// <param name="outputs">The declared output channels.</param>
    /// <param name="length">The tag length.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments("mft2", Channels, Channels, LongHeader - 1)]
    [Arguments("mft1", Channels, Channels, ShortHeader - 1)]
    [Arguments("mft1", Channels + 1, Channels, TagLength)]
    [Arguments("mft1", Channels, Channels + 1, TagLength)]
    public async Task Read_LookupHeaderMismatch_Throws(string signature, int inputs, int outputs, int length) =>
        await Assert.That(() => ReadLegacy(LegacyTag(signature, inputs, outputs, 0x02, length))).Throws<InvalidDataException>();

    /// <summary>Rejects lut16Type tables with too few or too many entries.</summary>
    /// <param name="input">The input table entry count.</param>
    /// <param name="output">The output table entry count.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1, 0x02)]
    [Arguments(0x1001, 0x02)]
    [Arguments(0x02, 1)]
    [Arguments(0x02, 0x1001)]
    public async Task Read_InvalidTableEntryCount_Throws(int input, int output)
    {
        var tag = LegacyTag("mft2", Channels, Channels, 0x02, TagLength);
        BinaryPrimitives.WriteUInt16BigEndian(tag.AsSpan(ShortHeader), (ushort)input);
        BinaryPrimitives.WriteUInt16BigEndian(tag.AsSpan(ShortHeader + sizeof(ushort)), (ushort)output);
        await Assert.That(() => ReadLegacy(tag)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a lookup grid with fewer than two nodes per axis.</summary>
    /// <param name="grid">The nodes per axis.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Read_TooFewGridNodes_Throws(int grid) =>
        await Assert.That(() => ReadLegacy(LegacyTag("mft1", Channels, Channels, grid, TagLength))).Throws<InvalidDataException>();

    /// <summary>Declines to share ScriptCode storage when the ASCII length is zero or overruns the element.</summary>
    /// <param name="count">The declared ASCII byte count.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(0x0BU)]
    public async Task CanShareUnusedScriptCode_BadAsciiCount_ReturnsFalse(uint count)
    {
        var data = new byte[DescriptionLength];
        "desc"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(AsciiCountOffset), count);
        await Assert.That(IccLegacyDescription.CanShareUnusedScriptCode(data, DescriptionLength)).IsFalse();
    }

    /// <summary>Builds the fixed part of a legacy lookup tag.</summary>
    /// <param name="signature">The tag type.</param>
    /// <param name="inputs">The input channel count.</param>
    /// <param name="outputs">The output channel count.</param>
    /// <param name="grid">The nodes per axis.</param>
    /// <param name="length">The tag length.</param>
    /// <returns>The tag.</returns>
    private static byte[] LegacyTag(string signature, int inputs, int outputs, int grid, int length)
    {
        var tag = new byte[length];
        Encoding.ASCII.GetBytes(signature).CopyTo(tag, 0);
        tag[AsciiCountOffset] = (byte)inputs;
        tag[AsciiCountOffset + 1] = (byte)outputs;
        tag[AsciiCountOffset + sizeof(ushort)] = (byte)grid;
        return tag;
    }

    /// <summary>Reads a legacy lookup tag for a three-channel device space.</summary>
    /// <param name="tag">The tag bytes.</param>
    private static void ReadLegacy(byte[] tag) => _ = IccLegacyLookup.Read(tag, Channels, false);
}
