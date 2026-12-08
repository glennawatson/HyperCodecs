// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Checks that VP6 picture headers that cannot be decoded are rejected, and the coded size probe.</summary>
public sealed class Vp6HeaderReaderTests
{
    /// <summary>The second byte of a version 8 key picture with filter fields.</summary>
    private const byte NewestWithFilters = 0x46;

    /// <summary>The second byte of a version 8 key picture without filter fields.</summary>
    private const byte NewestWithoutFilters = 0x40;

    /// <summary>The second byte of a key picture naming version 9.</summary>
    private const byte UnknownVersion = 0x4E;

    /// <summary>The first byte of an inter picture.</summary>
    private const byte Inter = 0x80;

    /// <summary>The first byte of a key picture with the two-partition flag.</summary>
    private const byte KeyWithPartition = 0x01;

    /// <summary>The macroblock rows and columns of the probed pictures.</summary>
    private const byte Macroblocks = 2;

    /// <summary>The position of the high byte of a key picture's partition offset.</summary>
    private const int OffsetHigh = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The coded size of the probed pictures.</summary>
    private const int CodedPixels = Macroblocks * Vp6Geometry.MacroblockSize;

    /// <summary>Gets pictures whose headers cannot be decoded.</summary>
    /// <returns>The pictures.</returns>
    public static IEnumerable<Func<byte[]>> DamagedHeaders() =>
    [
        static () => [],
        static () => [0x00],
        static () => [0x00, UnknownVersion, Macroblocks, Macroblocks, Macroblocks, Macroblocks, 0x00],
        static () => [0x00, NewestWithFilters, 0x00, Macroblocks, 0x00, Macroblocks, 0x00],
        static () => [0x00, NewestWithFilters, Macroblocks, 0x00, Macroblocks, 0x00, 0x00],
        static () => [0x00, NewestWithFilters, Macroblocks, Macroblocks, Macroblocks, Macroblocks],
        static () => [KeyWithPartition, NewestWithFilters, 0x00],
        static () => [Inter, 0x00],
    ];

    /// <summary>Gets key picture headers with a size of two by two macroblocks.</summary>
    /// <returns>The headers.</returns>
    public static IEnumerable<Func<byte[]>> SizedHeaders() =>
    [
        static () => [0x00, NewestWithFilters, Macroblocks, Macroblocks],
        static () => [KeyWithPartition, NewestWithFilters, 0x00, 0x00, Macroblocks, Macroblocks],
        static () => [0x00, NewestWithoutFilters, 0x00, 0x00, Macroblocks, Macroblocks],
    ];

    /// <summary>Gets headers that do not give a coded size.</summary>
    /// <returns>The headers.</returns>
    public static IEnumerable<Func<byte[]>> UnsizedHeaders() =>
    [
        static () => [0x00],
        static () => [Inter, NewestWithFilters, Macroblocks, Macroblocks],
        static () => [KeyWithPartition, NewestWithFilters, 0x00, 0x00, Macroblocks],
        static () => [0x00, NewestWithFilters, 0x00, Macroblocks],
        static () => [0x00, NewestWithFilters, Macroblocks, 0x00],
    ];

    /// <summary>Checks that a picture the header reader cannot use is rejected.</summary>
    /// <param name="picture">The picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(DamagedHeaders))]
    public async Task Read_DamagedHeader_Throws(byte[] picture) =>
        await Assert.That(() => Vp6HeaderReader.Read(picture, new(false), out _)).Throws<InvalidDataException>();

    /// <summary>Checks that a coefficient partition that starts past the end of the picture is rejected.</summary>
    /// <param name="usesHuffman">Whether the coefficients are Huffman coded, which allows an empty partition at the very end.</param>
    /// <param name="past">How far past the end the partition starts.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 1)]
    public async Task Read_PartitionPastTheEnd_Throws(bool usesHuffman, int past)
    {
        var picture = new Vp6TestPictureWriter().Write(new() { IsSeparate = true, UsesHuffman = usesHuffman }, new Vp6TestMacroblock(Vp6Mode.Intra));
        var offset = picture.Length + past;
        picture[OffsetHigh] = (byte)(offset >> ByteBits);
        picture[OffsetHigh + 1] = (byte)offset;
        await Assert.That(() => Vp6HeaderReader.Read(picture, new(false), out _)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the coded size probe on key pictures with and without a partition offset.</summary>
    /// <param name="picture">The start of the picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(SizedHeaders))]
    public async Task CodedSize_KeyPicture_GivesTheMacroblockSize(byte[] picture)
    {
        var size = Vp6HeaderReader.CodedSize(picture);
        await Assert.That(size).IsNotNull();
        await Assert.That(size.GetValueOrDefault().Width).IsEqualTo(CodedPixels);
        await Assert.That(size.GetValueOrDefault().Height).IsEqualTo(CodedPixels);
    }

    /// <summary>Checks that the coded size probe gives nothing for a picture that is not a complete key picture header.</summary>
    /// <param name="picture">The start of the picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsizedHeaders))]
    public async Task CodedSize_NotAKeyHeader_IsNull(byte[] picture) =>
        await Assert.That(Vp6HeaderReader.CodedSize(picture)).IsNull();
}
