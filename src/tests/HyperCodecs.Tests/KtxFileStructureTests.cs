// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks KTX 1 and KTX 2 headers, descriptors and level indices that have been damaged.</summary>
public sealed class KtxFileStructureTests
{
    /// <summary>The offset of the vkFormat field.</summary>
    private const int VulkanFormat = 12;

    /// <summary>The offset of the typeSize field.</summary>
    private const int TypeSize = 16;

    /// <summary>The offset of the width field.</summary>
    private const int Width = 20;

    /// <summary>The offset of the height field.</summary>
    private const int Height = 24;

    /// <summary>The offset of the depth field.</summary>
    private const int Depth = 28;

    /// <summary>The offset of the face count field.</summary>
    private const int Faces = 36;

    /// <summary>The offset of the level count field.</summary>
    private const int Levels = 40;

    /// <summary>The offset of the supercompression scheme field.</summary>
    private const int Scheme = 44;

    /// <summary>The offset of the descriptor offset field.</summary>
    private const int DescriptorOffset = 48;

    /// <summary>The offset of the descriptor length field.</summary>
    private const int DescriptorLength = 52;

    /// <summary>The offset of the metadata offset field.</summary>
    private const int MetadataOffset = 56;

    /// <summary>The offset of the global data offset field.</summary>
    private const int GlobalData = 64;

    /// <summary>The offset of the first level index entry.</summary>
    private const int LevelEntry = 80;

    /// <summary>The offset of the first level's stored length.</summary>
    private const int LevelLength = 88;

    /// <summary>The offset of the first level's expanded length.</summary>
    private const int LevelExpanded = 96;

    /// <summary>The offset of the descriptor.</summary>
    private const int Descriptor = 104;

    /// <summary>The offset of the basic descriptor block.</summary>
    private const int Basic = 108;

    /// <summary>The offset of the basic block size.</summary>
    private const int BasicSize = 114;

    /// <summary>The offset of the transfer function.</summary>
    private const int Transfer = 118;

    /// <summary>The offset of the descriptor flags.</summary>
    private const int Flags = 119;

    /// <summary>The offset of the block dimensions.</summary>
    private const int Dimensions = 120;

    /// <summary>The offset of the plane size.</summary>
    private const int Plane = 124;

    /// <summary>The end of the descriptor, where the metadata begins.</summary>
    private const int MetadataStart = 196;

    /// <summary>A block size that is too small to hold a header.</summary>
    private const ushort SmallBlock = 4;

    /// <summary>A block size that does not hold whole samples.</summary>
    private const ushort MisalignedBlock = 28;

    /// <summary>A value that disagrees with the stored layout.</summary>
    private const uint Other = 2;

    /// <summary>The face count of a cubemap.</summary>
    private const uint CubeFaces = 6;

    /// <summary>A level count that is too large for one pixel.</summary>
    private const uint TooManyLevels = 40;

    /// <summary>A supercompression scheme that does not exist.</summary>
    private const uint UnknownScheme = 9;

    /// <summary>A transfer function that cannot be premultiplied.</summary>
    private const byte UnknownTransfer = 5;

    /// <summary>The size of a descriptor block header.</summary>
    private const int BlockHeader = 8;

    /// <summary>The offset of the KTX 1 byte-order marker.</summary>
    private const int ByteOrder = 12;

    /// <summary>The offset of the KTX 1 type size.</summary>
    private const int LegacyTypeSize = 20;

    /// <summary>The offset of the KTX 1 image size.</summary>
    private const int ImageSize = 92;

    /// <summary>The cases of damaged KTX 2 files, keyed by name.</summary>
    private static readonly Dictionary<string, Action<byte[]>> InvalidEdits = new(StringComparer.Ordinal)
    {
        ["descriptor-total"] = static file => Put32(file, Descriptor, 1),
        ["descriptor-block-small"] = static file => Put16(file, BasicSize, SmallBlock),
        ["descriptor-block-samples"] = static file => Put16(file, BasicSize, MisalignedBlock),
        ["descriptor-not-basic"] = static file => Put32(file, Basic, 1),
        ["descriptor-dimensions"] = static file => file[Dimensions] = 1,
        ["descriptor-plane"] = static file => file[Plane] = (byte)Other,
        ["global-data"] = static file => Put32(file, GlobalData, 1),
        ["type-size"] = static file => Put32(file, TypeSize, Other),
        ["descriptor-offset"] = static file => Put32(file, DescriptorOffset, 1),
        ["metadata-offset"] = static file => Put32(file, MetadataOffset, 1),
        ["level-offset"] = static file => Put32(file, LevelEntry, 1),
        ["level-length"] = static file => Put32(file, LevelLength, 0),
        ["level-expanded"] = static file => Put32(file, LevelExpanded, 1),
        ["width-zero"] = static file => Put32(file, Width, 0),
        ["depth-without-height"] = static file =>
        {
            Put32(file, Height, 0);
            Put32(file, Depth, 1);
        },
        ["faces"] = static file => Put32(file, Faces, Other),
        ["cube-not-square"] = static file =>
        {
            Put32(file, Width, Other);
            Put32(file, Faces, CubeFaces);
        },
        ["cube-with-depth"] = static file =>
        {
            Put32(file, Depth, 1);
            Put32(file, Faces, CubeFaces);
        },
        ["too-many-levels"] = static file => Put32(file, Levels, TooManyLevels),
    };

    /// <summary>The cases of unsupported KTX 2 files, keyed by name.</summary>
    private static readonly Dictionary<string, Action<byte[]>> UnsupportedEdits = new(StringComparer.Ordinal)
    {
        ["scheme"] = static file => Put32(file, Scheme, UnknownScheme),
        ["transfer"] = static file =>
        {
            file[Flags] = 1;
            file[Transfer] = UnknownTransfer;
        },
        ["format"] = static file => Put32(file, VulkanFormat, 0),
    };

    /// <summary>The cases of damaged KTX 1 files, keyed by name.</summary>
    private static readonly Dictionary<string, Action<byte[]>> LegacyEdits = new(StringComparer.Ordinal)
    {
        ["byte-order"] = static file => Put32(file, ByteOrder, 0),
        ["type-size"] = static file => Put32(file, LegacyTypeSize, Other),
        ["image-size"] = static file => Put32(file, ImageSize, 1),
    };

    /// <summary>Gets the names of the damaged KTX 2 cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidNames() => InvalidEdits.Keys;

    /// <summary>Gets the names of the unsupported KTX 2 cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> UnsupportedNames() => UnsupportedEdits.Keys;

    /// <summary>Gets the names of the damaged KTX 1 cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> LegacyNames() => LegacyEdits.Keys;

    /// <summary>Rejects damaged KTX 2 files.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidNames))]
    public async Task GetSize_DamagedVersion2_Throws(string name, CancellationToken cancellationToken)
    {
        var file = Version2(cancellationToken);
        InvalidEdits[name](file);
        await Assert.That(() => KtxImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects KTX 2 files with unsupported features.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedNames))]
    public async Task GetSize_UnsupportedVersion2_Throws(string name, CancellationToken cancellationToken)
    {
        var file = Version2(cancellationToken);
        UnsupportedEdits[name](file);
        await Assert.That(() => KtxImages.GetSize(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects damaged KTX 1 files.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(LegacyNames))]
    public async Task GetSize_DamagedVersion1_Throws(string name, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion1(new byte[sizeof(int)], new(1, 1), writer, cancellationToken);
        var file = writer.WrittenSpan.ToArray();
        LegacyEdits[name](file);
        await Assert.That(() => KtxImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a file that has bytes after its last level or is cut short.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ExtraOrMissingBytes_Throws(CancellationToken cancellationToken)
    {
        var file = Version2(cancellationToken);
        byte[] longer = [.. file, 0];
        var shorter = file.AsSpan(0, file.Length - 1).ToArray();
        await Assert.That(() => KtxImages.GetSize(longer, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => KtxImages.GetSize(shorter, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a block-compressed file that stores no levels.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_BlockCompressedWithoutLevels_Throws(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion2(new byte[sizeof(int)], new(1, 1), KtxTextureEncoding.Bc7, writer, cancellationToken);
        var file = writer.WrittenSpan.ToArray();
        Put32(file, Levels, 0);
        await Assert.That(() => KtxImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a supercompressed file that has zero plane bytes, and premultiplied linear samples.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ZeroPlaneBytesOrLinearTransfer_IsAccepted(CancellationToken cancellationToken)
    {
        var supercompressed = Version2(cancellationToken);
        Put32(supercompressed, Scheme, Other);
        supercompressed[Plane] = 0;
        var linear = Version2(cancellationToken);
        linear[Flags] = 1;
        linear[Transfer] = 0;
        await Assert.That(KtxImages.GetSize(supercompressed, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(KtxImages.GetSize(linear, cancellationToken)).IsEqualTo(new(1, 1));
    }

    /// <summary>Reads a descriptor that has an extra block after the basic block.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ExtraDescriptorBlock_IsSkipped(CancellationToken cancellationToken)
    {
        var file = Version2(cancellationToken);
        var block = new byte[BlockHeader];
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(BasicSize - Basic), BlockHeader);
        byte[] longer = [.. file.AsSpan(0, MetadataStart), .. block, .. file.AsSpan(MetadataStart)];
        Put32(longer, DescriptorLength, BinaryPrimitives.ReadUInt32LittleEndian(longer.AsSpan(DescriptorLength)) + BlockHeader);
        Put32(longer, Descriptor, BinaryPrimitives.ReadUInt32LittleEndian(longer.AsSpan(Descriptor)) + BlockHeader);
        Put32(longer, MetadataOffset, BinaryPrimitives.ReadUInt32LittleEndian(longer.AsSpan(MetadataOffset)) + BlockHeader);
        Put32(longer, LevelEntry, BinaryPrimitives.ReadUInt32LittleEndian(longer.AsSpan(LevelEntry)) + BlockHeader);
        await Assert.That(KtxImages.GetSize(longer, cancellationToken)).IsEqualTo(new(1, 1));
    }

    /// <summary>Encodes a one-pixel KTX 2 file.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The file.</returns>
    private static byte[] Version2(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion2(new byte[sizeof(int)], new(1, 1), writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Writes a little-endian 32-bit field.</summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The field offset.</param>
    /// <param name="value">The value.</param>
    private static void Put32(byte[] file, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);

    /// <summary>Writes a little-endian 16-bit field.</summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The field offset.</param>
    /// <param name="value">The value.</param>
    private static void Put16(byte[] file, int offset, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(offset), value);
}
