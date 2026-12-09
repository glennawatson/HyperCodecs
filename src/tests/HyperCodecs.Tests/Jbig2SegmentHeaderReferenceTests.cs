// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks the reference list of a JBIG2 segment header at each reference width.</summary>
public sealed class Jbig2SegmentHeaderReferenceTests
{
    /// <summary>A segment number that needs two-byte references.</summary>
    private const uint ShortWidthNumber = 300;

    /// <summary>A segment number that needs four-byte references.</summary>
    private const uint LongWidthNumber = 70_000;

    /// <summary>The flags of one reference with its retention bit.</summary>
    private const byte OneReference = 0x20 | 0x02;

    /// <summary>A segment number that fits one-byte references.</summary>
    private const uint ByteWidthNumber = 5;

    /// <summary>The bytes before the reference list.</summary>
    private const int PrefixLength = sizeof(uint) + 2;

    /// <summary>The page association of the segments.</summary>
    private const byte Page = 1;

    /// <summary>Reads references of every width.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="reference">The referred-to number.</param>
    /// <param name="width">The reference width.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the assertions.</returns>
    [Test]
    [Arguments(ByteWidthNumber, 4U, 1)]
    [Arguments(ShortWidthNumber, 299U, 2)]
    [Arguments(LongWidthNumber, 69_999U, 4)]
    public async Task Read_ReferenceOfEachWidth_ReturnsReference(uint number, uint reference, int width, CancellationToken cancellationToken)
    {
        var source = Build(number, OneReference, reference, width);
        var offset = 0;
        var header = SegmentHeaders.Read(source, ref offset, cancellationToken);
        var read = SegmentHeaders.GetReference(source, new(header.Number, header.Type, header.Page, offset, 0, false, header.ReferenceOffset, header.ReferenceCount), 0);

        await Assert.That(header.ReferenceCount).IsEqualTo(1);
        await Assert.That(read).IsEqualTo(reference);
        await Assert.That(offset).IsEqualTo(source.Length);
    }

    /// <summary>Rejects references to the segment itself or a later segment.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the assertion.</returns>
    [Test]
    public async Task Read_ForwardReference_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Build(ByteWidthNumber, OneReference, ByteWidthNumber, 1);
        await Assert.That(() =>
        {
            var offset = 0;
            return SegmentHeaders.Read(source, ref offset, cancellationToken);
        }).Throws<InvalidDataException>().WithMessageContaining("lower segment numbers");
    }

    /// <summary>Rejects reference counts with retention bits that do not belong to them.</summary>
    /// <param name="flags">The reference count and retention byte.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the assertion.</returns>
    [Test]
    [Arguments((byte)0x24)]
    [Arguments((byte)0xA0)]
    [Arguments((byte)0xC0)]
    public async Task Read_InvalidReferenceFlags_ThrowsInvalidData(byte flags, CancellationToken cancellationToken)
    {
        var source = Build(ByteWidthNumber, flags, 1, 1);
        await Assert.That(() =>
        {
            var offset = 0;
            return SegmentHeaders.Read(source, ref offset, cancellationToken);
        }).Throws<InvalidDataException>().WithMessageContaining("reference flags");
    }

    /// <summary>Builds a header with one reference and an empty data part.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="flags">The reference count byte.</param>
    /// <param name="reference">The referred-to number.</param>
    /// <param name="width">The reference width.</param>
    /// <returns>The header bytes.</returns>
    private static byte[] Build(uint number, byte flags, uint reference, int width)
    {
        var header = new byte[sizeof(uint) + 1 + 1 + width + 1 + sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(header, number);
        header[sizeof(uint)] = SegmentPayloads.EndOfPage;
        header[sizeof(uint) + 1] = flags;
        var target = header.AsSpan(PrefixLength, width);
        switch (width)
        {
            case 1:
            {
                target[0] = (byte)reference;
                break;
            }

            case sizeof(ushort):
            {
                BinaryPrimitives.WriteUInt16BigEndian(target, (ushort)reference);
                break;
            }

            default:
            {
                BinaryPrimitives.WriteUInt32BigEndian(target, reference);
                break;
            }
        }

        header[PrefixLength + width] = Page;
        return header;
    }
}
