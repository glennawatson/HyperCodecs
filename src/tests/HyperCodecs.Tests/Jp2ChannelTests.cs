// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks channel routing and parameterized colour mapping of JP2 headers.</summary>
public sealed class Jp2ChannelTests
{
    /// <summary>The BT.709 primaries code.</summary>
    private const ushort Primaries = 1;

    /// <summary>The sRGB transfer code.</summary>
    private const ushort Transfer = 13;

    /// <summary>The identity matrix code.</summary>
    private const ushort Identity = 0;

    /// <summary>The BT.470 matrix code.</summary>
    private const ushort Bt470 = 5;

    /// <summary>The BT.601 matrix code.</summary>
    private const ushort Bt601 = 6;

    /// <summary>A matrix code with no JP2 equivalent.</summary>
    private const ushort UnknownMatrix = 9;

    /// <summary>A primaries code other than BT.709.</summary>
    private const ushort OtherPrimaries = 2;

    /// <summary>The number of colour channels of the channel definition tests.</summary>
    private const int Colors = 3;

    /// <summary>The number of fields of one channel definition entry.</summary>
    private const int EntryFields = 3;

    /// <summary>The application-defined channel type.</summary>
    private const ushort ApplicationDefined = 3;

    /// <summary>An association that is not a colour number.</summary>
    private const ushort ApplicationAssociation = 0x1234;

    /// <summary>The blue channel index of an RGB image.</summary>
    private const byte BlueIndex = 2;

    /// <summary>Checks which channel orders count as red, green and blue in sequence.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <param name="expected">Whether the order is canonical.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0, (byte)1, BlueIndex, true)]
    [Arguments((byte)1, (byte)1, BlueIndex, false)]
    [Arguments((byte)0, BlueIndex, BlueIndex, false)]
    [Arguments((byte)0, (byte)1, (byte)1, false)]
    public async Task IsRedGreenBlueOrder_AnyOtherOrder_IsRejected(byte red, byte green, byte blue, bool expected)
    {
        var channels = new Jp2Channels(Colors, red, green, blue, 0, false);

        await Assert.That(channels.IsRedGreenBlueOrder).IsEqualTo(expected);
    }

    /// <summary>Maps H.273 code points to the equivalent JP2 enumerated colour space.</summary>
    /// <param name="primaries">The colour primaries code.</param>
    /// <param name="transfer">The transfer characteristics code.</param>
    /// <param name="matrix">The matrix coefficients code.</param>
    /// <param name="fullRange">Whether the samples are full range.</param>
    /// <param name="expected">The expected colour space.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Primaries, Transfer, Identity, true, Jpeg2000ColorSpace.Srgb)]
    [Arguments(Primaries, Transfer, Bt470, true, Jpeg2000ColorSpace.Sycc)]
    [Arguments(Primaries, Transfer, Bt601, true, Jpeg2000ColorSpace.Sycc)]
    [Arguments(Primaries, Transfer, UnknownMatrix, true, Jpeg2000ColorSpace.Automatic)]
    [Arguments(OtherPrimaries, Transfer, Identity, true, Jpeg2000ColorSpace.Automatic)]
    [Arguments(Primaries, Identity, Identity, true, Jpeg2000ColorSpace.Automatic)]
    [Arguments(Primaries, Transfer, Identity, false, Jpeg2000ColorSpace.Automatic)]
    public async Task MapParameters_CodePoints_SelectTheMatchingSpace(ushort primaries, ushort transfer, ushort matrix, bool fullRange, Jpeg2000ColorSpace expected)
    {
        var space = Jp2ColorSpecification.MapParameters(new(primaries, transfer, matrix, fullRange));

        await Assert.That(space).IsEqualTo(expected);
    }

    /// <summary>Reports no colours for a parameterized declaration that has no JP2 equivalent.</summary>
    /// <param name="matrix">The matrix coefficients code.</param>
    /// <param name="colors">The expected number of colours.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Identity, Colors)]
    [Arguments(UnknownMatrix, 0)]
    public async Task Read_ParameterizedColor_ReportsTheMappedColors(ushort matrix, int colors, CancellationToken token)
    {
        const int Method = 5;
        const int Length = 10;
        const byte FullRangeFlag = 0x80;
        var box = new byte[Length];
        box[0] = Method;
        BinaryPrimitives.WriteUInt16BigEndian(box.AsSpan(0x3), Primaries);
        BinaryPrimitives.WriteUInt16BigEndian(box.AsSpan(0x5), Transfer);
        BinaryPrimitives.WriteUInt16BigEndian(box.AsSpan(0x7), matrix);
        box[^1] = FullRangeFlag;

        var count = Jp2ColorSpecification.Read(box, true, token, out _, out _);

        await Assert.That(count).IsEqualTo(colors);
    }

    /// <summary>Ignores the association of an application-defined channel in a JPH file and rejects it elsewhere.</summary>
    /// <param name="jph">Whether the T.814 channel rules apply.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ReadMapping_ApplicationDefinedChannel_IsAcceptedOnlyInJph(bool jph, CancellationToken token)
    {
        var definition = Definition(0, 0, 1, 1, 0, 0x2, BlueIndex, 0, 0x3, Colors, ApplicationDefined, ApplicationAssociation);

        if (jph)
        {
            await Assert.That(ReadOpacity(definition, jph, token)).IsEqualTo(0);
        }
        else
        {
            await Assert.That(() => ReadOpacity(definition, jph, token)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Builds a channel definition payload from its fields.</summary>
    /// <param name="fields">The channel, type and association of each entry, in order.</param>
    /// <returns>The payload.</returns>
    private static byte[] Definition(params ushort[] fields)
    {
        var payload = new byte[sizeof(ushort) + (fields.Length * sizeof(ushort))];
        BinaryPrimitives.WriteUInt16BigEndian(payload, (ushort)(fields.Length / EntryFields));
        for (var index = 0; index < fields.Length; index++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(sizeof(ushort) + (index * sizeof(ushort))), fields[index]);
        }

        return payload;
    }

    /// <summary>Reads a four-channel definition and returns the opacity channel.</summary>
    /// <param name="definition">The channel definition payload.</param>
    /// <param name="jph">Whether the T.814 channel rules apply.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The one-based opacity channel, or zero.</returns>
    private static int ReadOpacity(byte[] definition, bool jph, CancellationToken token) =>
        Jp2ChannelDefinition.ReadMapping(definition, Colors + 1, new byte[Colors], jph, token).Opacity;
}
