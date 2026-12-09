// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPH file type and JPX reader requirement validation on crafted wrappers.</summary>
public sealed class Jp2BoxesTests
{
    /// <summary>The length of the JP2 signature box.</summary>
    private const int SignatureBytes = 12;

    /// <summary>The length of the generated JPX file type box.</summary>
    private const int JpxFileTypeBytes = 24;

    /// <summary>The position of the major brand in a JP2 file.</summary>
    private const int MajorBrand = 20;

    /// <summary>The position of the minor version in a JP2 file.</summary>
    private const int MinorVersion = MajorBrand + sizeof(uint);

    /// <summary>The position of the first compatibility brand in a JP2 file.</summary>
    private const int CompatibleBrand = MinorVersion + sizeof(uint);

    /// <summary>The position of the reader requirements box.</summary>
    private const int RequirementsOffset = SignatureBytes + JpxFileTypeBytes;

    /// <summary>Rejects a JPH file type with a nonzero version or without a JPH compatibility entry.</summary>
    /// <param name="versioned">Whether to set a nonzero minor version rather than change the compatibility entry.</param>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task GetFileMetadata_InvalidJphFileType_Throws(bool versioned, CancellationToken token)
    {
        var file = JphFile(token);
        "jph "u8.CopyTo(file.AsSpan(MajorBrand));
        if (versioned)
        {
            "jph "u8.CopyTo(file.AsSpan(CompatibleBrand));
            file[MinorVersion] = 1;
        }

        await Assert.That(() => Jpeg2000Decoder.GetFileMetadata(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a JPH wrapper whose codestream does not declare extended capabilities.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_JphWithPartOneCodestream_Throws(CancellationToken token)
    {
        var file = JphFile(token);
        "jph "u8.CopyTo(file.AsSpan(MajorBrand));
        "jph "u8.CopyTo(file.AsSpan(CompatibleBrand));

        await Assert.That(() => Jpeg2000Decoder.GetFileMetadata(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a reader requirements box whose vendor feature count disagrees with its length.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPlanarInformation_VendorFeatureCountTooLarge_Throws(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx([1], new(new(1, 1), 1, 1), Jpeg2000EncodingOptions.Default, default, writer, token);
        var file = writer.WrittenSpan.ToArray();
        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(RequirementsOffset));
        file[RequirementsOffset + length - 1] = 1;
        var planes = new Jpeg2000ComponentPlane[1];

        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(file, planes, token)).Throws<InvalidDataException>();
    }

    /// <summary>Encodes a one-pixel grayscale JP2 file.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] JphFile(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJp2([1], new(new(1, 1), 1, 1), Jpeg2000EncodingOptions.Default, default, writer, token);
        return writer.WrittenSpan.ToArray();
    }
}
