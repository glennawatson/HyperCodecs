// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks malformed wrapper metadata and unsupported JPX references.</summary>
public sealed class Jpeg2000MetadataValidationTests
{
    /// <summary>Gets the source component's precision.</summary>
    private const int ByteBits = Jpeg2000SamplePrecision.ByteBits;

    /// <summary>Rejects JP2 declarations that do not match the codestream image header.</summary>
    /// <param name="wrongType">Whether the header is missing instead of inconsistent.</param>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GetFileMetadata_InvalidJp2ImageHeader_RejectsData(bool wrongType, CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(ByteBits, false)], token);
        var data = Jp2PaletteInput.Wrap(raw, false, [], [], []);
        var at = data.AsSpan().IndexOf("ihdr"u8);
        data[wrongType ? at : at + sizeof(uint)] ^= 1;
        await Assert.That(() => Read(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Ignores channel definitions inside a codestream header, which only the default header may carry.</summary>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_DefinitionsInCodestreamHeader_AreIgnored(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(ByteBits, false)], token);
        var component = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(component, "cdef"u8, [0, 1, 0, 0, 0, 0, 0, 0]);
        var data = JpxMetadataInput.Wrap(raw, [], component.WrittenSpan, []);

        await Assert.That(Read(data, token)).IsEqualTo(1);
    }

    /// <summary>Rejects a straight or premultiplied opacity marker on a one-channel image.</summary>
    /// <param name="opacity">The OPCT payload in hexadecimal.</param>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00")]
    [Arguments("01")]
    public async Task GetFileMetadata_ImplicitOpacityOnOneChannel_RejectsData(string opacity, CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(ByteBits, false)], token);
        var data = JpxMetadataInput.WrapOpacity(raw, Convert.FromHexString(opacity));

        await Assert.That(() => Read(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects incomplete and out-of-range opacity declarations.</summary>
    /// <param name="opacity">The malformed OPCT payload in hexadecimal.</param>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00FF")]
    [Arguments("03")]
    [Arguments("0201FF")]
    [Arguments("0202FF")]
    [Arguments("0202FFFF00")]
    [Arguments("01FF")]
    public async Task GetFileMetadata_InvalidJpxOpacity_RejectsData(string opacity, CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(ByteBits, false), new(ByteBits, false)], token);
        var data = JpxMetadataInput.WrapOpacity(raw, Convert.FromHexString(opacity));
        await Assert.That(() => Read(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Does not combine an explicit channel definition with the layer's implicit opacity box.</summary>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_LayerDefinesOpacityTwice_RejectsData(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(ByteBits, false), new(ByteBits, false)], token);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "cdef"u8, [0, 1, 0, 1, 0, 1, 0, 0]);
        Jp2OpacityInput.WriteBox(layer, "opct"u8, [0]);
        var data = JpxMetadataInput.Wrap(raw, [], [], layer.WrittenSpan);
        await Assert.That(() => Read(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a CDEF record referring to a nonexistent mapped channel.</summary>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_DefinitionSelectsMissingChannel_RejectsData(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(ByteBits, false)], token);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "cdef"u8, [0, 1, 0, 1, 0, 1, 0, 0]);
        var data = JpxMetadataInput.Wrap(raw, [], [], layer.WrittenSpan);
        await Assert.That(() => Read(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an interpreted reference without its mandatory fragment list.</summary>
    /// <param name="target">The four-byte type of the referenced box.</param>
    /// <param name="codestream">Whether the cross-reference is inside JPCH rather than JPLH.</param>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x63677270U, false)]
    [Arguments(0x636F6C72U, false)]
    [Arguments(0x63646566U, false)]
    [Arguments(0x6F706374U, false)]
    [Arguments(0x63726567U, false)]
    [Arguments(0x70636C72U, true)]
    [Arguments(0x636D6170U, true)]
    public async Task GetFileMetadata_CrossReferenceMissingFragments_RejectsData(uint target, bool codestream, CancellationToken token)
    {
        var container = new ArrayBufferWriter<byte>();
        Span<byte> reference = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(reference, target);
        Jp2OpacityInput.WriteBox(container, "cref"u8, reference);
        var raw = JpxMetadataInput.Codestream([new(ByteBits, false)], token);
        var data = codestream
            ? JpxMetadataInput.Wrap(raw, [], container.WrittenSpan, [])
            : JpxMetadataInput.Wrap(raw, [], [], container.WrittenSpan);
        await Assert.That(() => Read(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Allows unconsumed optional metadata and rejects a cross-reference without a target type.</summary>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_CrossReferenceMissingTarget_RejectsData(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(ByteBits, false)], token);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "cref"u8, "lbl "u8);
        var ignored = JpxMetadataInput.Wrap(raw, [], [], layer.WrittenSpan);
        Jp2OpacityInput.WriteBox(layer, "cref"u8, []);
        var invalid = JpxMetadataInput.Wrap(raw, [], [], layer.WrittenSpan);
        await Assert.That(Read(ignored, token)).IsEqualTo(1);
        await Assert.That(() => Read(invalid, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks recognised colour method payloads before exposing them to the caller.</summary>
    /// <param name="color">The COLR payload in hexadecimal.</param>
    /// <param name="token">Cancels encoding and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("01")]
    [Arguments("0100010000000E01")]
    [Arguments("0100010000001301")]
    [Arguments("02000100000008")]
    [Arguments("03000100000008")]
    [Arguments("0400011234")]
    public async Task EnumerateColors_TruncatedKnownMethod_RejectsData(string color, CancellationToken token)
    {
        var source = JpxMetadataInput.Codestream([new(ByteBits, false)], token);
        var shared = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(shared, "colr"u8, Convert.FromHexString(color));
        var input = JpxMetadataInput.Wrap(source, shared.WrittenSpan, [], []);
        await Assert.That(() => ReadFirstColor(input, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reads the logical channel count through the public metadata entry point.</summary>
    /// <param name="data">The encoded JPEG 2000 file.</param>
    /// <param name="token">Cancels metadata reading.</param>
    /// <returns>The number of logical channels.</returns>
    private static int Read(byte[] data, CancellationToken token) => Jpeg2000Decoder.GetFileMetadata(data, token).Channels;

    /// <summary>Reads the first declared interpretation method.</summary>
    /// <param name="data">The encoded JPEG 2000 file.</param>
    /// <param name="token">Cancels metadata and colour discovery.</param>
    /// <returns>Whether a colour declaration was found.</returns>
    private static bool ReadFirstColor(byte[] data, CancellationToken token) =>
        Jpeg2000Decoder.GetFileMetadata(data, token).GetColorSpecifications(token).MoveNext();
}
