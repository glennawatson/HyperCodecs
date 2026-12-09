// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the file-level consistency checks of the image decoder.</summary>
public sealed class Jpeg2000ImageValidationTests
{
    /// <summary>The offset of the component count's low byte from the start of the IHDR type.</summary>
    private const int ComponentCountOffset = (sizeof(uint) * 3) + sizeof(ushort) - 1;

    /// <summary>The offset of the tile-part number in an SOT marker.</summary>
    private const int TilePartNumberOffset = (sizeof(ushort) * 2) + sizeof(ushort) + sizeof(uint);

    /// <summary>The offset of the tile-part count in an SOT marker.</summary>
    private const int TilePartCountOffset = (sizeof(ushort) * 2) + sizeof(ushort) + sizeof(uint) + sizeof(byte);

    /// <summary>Rejects a JP2 header whose component count differs from the codestream.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_ImageHeaderComponentCountMismatch_RejectsData(CancellationToken token)
    {
        var raw = Encode(1, token);
        var data = Jp2PaletteInput.Wrap(raw, true, [], [], []);
        data[data.AsSpan().IndexOf("ihdr"u8) + ComponentCountOffset] = Jpeg2000Header.ColorComponents;

        await Assert.That(() => ImageDecoders.Load(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a lone tile-part that is numbered after a missing part.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_SingleTilePartNumberedAfterAMissingPart_RejectsData(CancellationToken token)
    {
        var data = Encode(1, token);
        var start = data.AsSpan().IndexOf<byte>([0xFF, 0x90]);
        data[start + TilePartNumberOffset] = 1;
        data[start + TilePartCountOffset] = 0;

        await Assert.That(() => ImageDecoders.Load(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a lone tile-part that announces more parts.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_SingleTilePartAnnouncingMore_RejectsData(CancellationToken token)
    {
        var data = Encode(1, token);
        data[data.AsSpan().IndexOf<byte>([0xFF, 0x90]) + TilePartCountOffset] = 0x2;

        await Assert.That(() => ImageDecoders.Load(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a colour transform when the channel order is not red, green, blue.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_ColorTransformWithReorderedChannels_RejectsData(CancellationToken token)
    {
        var raw = Encode(Jpeg2000Header.ColorComponents, token);
        Jpeg2000DecorrelationInput.SetTransform(raw, 1);
        var data = Jp2PaletteInput.Wrap(raw, true, [], [], [0, 0x3, 0, 0, 0, 0, 0, 0x3, 0, 1, 0, 0, 0, 0x2, 0, 0x2, 0, 0, 0, 1]);

        await Assert.That(() => ImageDecoders.Load(data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Encodes a one-pixel codestream with the given number of byte components.</summary>
    /// <param name="components">The component count.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The raw codestream.</returns>
    private static byte[] Encode(int components, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(new byte[components], new(new(1, 1), components, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, writer, token);
        return writer.WrittenSpan.ToArray();
    }
}
