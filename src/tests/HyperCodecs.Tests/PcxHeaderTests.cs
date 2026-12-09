// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Pcx;

namespace HyperCodecs.Tests;

/// <summary>Checks the PCX identification and plane layout rules.</summary>
public sealed class PcxHeaderTests
{
    /// <summary>The offset of the bit depth.</summary>
    private const int DepthOffset = 3;

    /// <summary>The offset of the plane count.</summary>
    private const int PlanesOffset = 65;

    /// <summary>The offset of the stride.</summary>
    private const int StrideOffset = 66;

    /// <summary>The offset of the encoding byte.</summary>
    private const int EncodingOffset = 2;

    /// <summary>The offset of the right edge.</summary>
    private const int RightOffset = 8;

    /// <summary>The offset of the bottom edge.</summary>
    private const int BottomOffset = 10;

    /// <summary>The identification byte of a ZSoft file.</summary>
    private const byte Manufacturer = 0x0A;

    /// <summary>Rejects data that is too short to hold the identification bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_TooShort_ReturnsFalse() =>
        await Assert.That(PcxHeader.Matches(new byte[EncodingOffset])).IsFalse();

    /// <summary>Does not recognize data that is shorter than the identification bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_ShortData_ReturnsFalse() =>
        await Assert.That(PcxHeader.Matches(new byte[0x02])).IsFalse();

    /// <summary>Rejects data that is shorter than a header or lacks the manufacturer byte.</summary>
    /// <param name="length">The length of the data.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x40)]
    [Arguments(PcxHeader.Length)]
    public async Task Read_ShortOrUnsignedData_Throws(int length, CancellationToken cancellationToken)
    {
        var source = new byte[length];
        await Assert.That(() => PcxHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts only the layouts that pixels can be unpacked from.</summary>
    /// <param name="version">The format version.</param>
    /// <param name="bits">The bits per plane.</param>
    /// <param name="planes">The number of planes.</param>
    /// <param name="expected">Whether the header is accepted.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5, 1, 0, false)]
    [Arguments(5, 1, 1, true)]
    [Arguments(5, 1, 4, true)]
    [Arguments(5, 1, 5, false)]
    [Arguments(5, 2, 1, true)]
    [Arguments(5, 2, 2, false)]
    [Arguments(5, 4, 1, true)]
    [Arguments(5, 4, 2, false)]
    [Arguments(5, 8, 1, true)]
    [Arguments(3, 8, 1, true)]
    [Arguments(5, 8, 3, true)]
    [Arguments(5, 8, 4, true)]
    [Arguments(5, 8, 2, false)]
    [Arguments(3, 8, 3, false)]
    [Arguments(5, 3, 1, false)]
    [Arguments(5, 0, 1, false)]
    [Arguments(5, 5, 1, false)]
    [Arguments(5, 9, 1, false)]
    [Arguments(5, 16, 1, false)]
    [Arguments(5, 255, 1, false)]
    public async Task Read_PlaneLayout_AcceptsKnownLayouts(int version, int bits, int planes, bool expected, CancellationToken cancellationToken)
    {
        var source = Create(version, bits, planes);
        var accepted = true;
        try
        {
            _ = PcxHeader.Read(source, cancellationToken);
        }
        catch (InvalidDataException)
        {
            accepted = false;
        }

        await Assert.That(accepted).IsEqualTo(expected);
    }

    /// <summary>Builds a header for a four-pixel row with a generous stride.</summary>
    /// <param name="version">The format version.</param>
    /// <param name="bits">The bits per plane.</param>
    /// <param name="planes">The number of planes.</param>
    /// <returns>The header bytes.</returns>
    private static byte[] Create(int version, int bits, int planes)
    {
        var source = new byte[PcxHeader.Length];
        source[0] = Manufacturer;
        source[1] = (byte)version;
        source[EncodingOffset] = 1;
        source[DepthOffset] = (byte)bits;
        source[PlanesOffset] = (byte)planes;
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(RightOffset), 0x03);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(BottomOffset), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(StrideOffset), 0x04);
        return source;
    }
}
