// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;
using HyperCodecs.Images.Netpbm;

namespace HyperCodecs.Tests;

/// <summary>Checks rejections of embedded, unidentified and unsupported raster layouts.</summary>
public sealed class RasterFormatRejectionTests
{
    /// <summary>The offset of biPlanes in a BITMAPINFOHEADER.</summary>
    private const int PlanesField = 12;

    /// <summary>The offset of biCompression in a BITMAPINFOHEADER.</summary>
    private const int CompressionField = 16;

    /// <summary>The length of the KTX identifier plus a short header, all zero.</summary>
    private const int KtxProbeBytes = 0x40;

    /// <summary>The bytes after the DIB header.</summary>
    private const int PixelPayload = 4;

    /// <summary>The bytes of a gray-alpha pixel.</summary>
    private const int GrayAlphaDepth = 2;

    /// <summary>Rejects a raster view of a DIB that wraps a JPEG stream.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task OpenRasterDib_EmbeddedJpeg_Throws(CancellationToken token)
    {
        var dib = new byte[BmpHeader.InformationLength + PixelPayload];
        BinaryPrimitives.WriteInt32LittleEndian(dib, BmpHeader.InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(sizeof(uint)), 1);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(sizeof(ulong)), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(PlanesField), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(CompressionField), (uint)BmpCompression.Jpeg);
        await Assert.That(() => BmpImages.OpenRasterDib(dib, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a KTX file without either identifier.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_Ktx_MissingIdentifier_Throws(CancellationToken token) =>
        await Assert.That(() => KtxImages.Decode(new byte[KtxProbeBytes], new byte[ImageSize.PixelBytes], token)).Throws<InvalidDataException>();

    /// <summary>Declines the byte expansion path for layouts it does not handle.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task TryDecode_GrayAlpha_IsDeclined(CancellationToken token)
    {
        NetpbmLayout layout = new(new(1, 1), GrayAlphaDepth, byte.MaxValue, NetpbmRasterKind.RawSamples, NetpbmTuple.GrayAlpha);
        await Assert.That(NetpbmByteRaster.TryDecode(new byte[GrayAlphaDepth], new byte[ImageSize.PixelBytes], layout, token)).IsFalse();
    }
}
