// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks the Sorenson Spark picture header against the SWF File Format Specification version 19.</summary>
public sealed class H263SorensonHeaderTests
{
    /// <summary>A quantizer within the 5-bit range.</summary>
    private const int Quantizer = 7;

    /// <summary>The side of a one-macroblock picture.</summary>
    private const int Side = 16;

    /// <summary>The version Flash Player does not define.</summary>
    private const int UndefinedVersion = 2;

    /// <summary>The extra information bytes written before a header is cut off.</summary>
    private const int ExtraBytesBeforeCut = 3;

    /// <summary>The bytes removed from the end to cut a header off inside its extra information.</summary>
    private const int CutBytes = 2;

    /// <summary>Checks that each fixed size code gives the size the specification lists.</summary>
    /// <param name="sizeCode">The size code.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(2, 352, 288)]
    [Arguments(3, 176, 144)]
    [Arguments(4, 128, 96)]
    [Arguments(5, 320, 240)]
    [Arguments(6, 160, 120)]
    public async Task Read_FixedSizeCode_GivesListedSize(int sizeCode, int width, int height)
    {
        var header = Read(new(0, sizeCode, 0, 0, SorensonSparkPackets.IntraType, Quantizer, 0));
        await Assert.That(header.Format.Width).IsEqualTo(width);
        await Assert.That(header.Format.Height).IsEqualTo(height);
    }

    /// <summary>Checks that custom sizes in 8-bit and 16-bit fields are read whole, including odd sizes.</summary>
    /// <param name="sizeCode">The size code.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SorensonSparkPackets.ByteSizeCode, 255, 1)]
    [Arguments(SorensonSparkPackets.WordSizeCode, 2_064, 16)]
    [Arguments(SorensonSparkPackets.WordSizeCode, 65_535, 3)]
    public async Task Read_CustomSize_KeepsEverySample(int sizeCode, int width, int height)
    {
        var header = Read(new(0, sizeCode, width, height, SorensonSparkPackets.IntraType, Quantizer, 0));
        await Assert.That(header.Format.Width).IsEqualTo(width);
        await Assert.That(header.Format.Height).IsEqualTo(height);
        await Assert.That(header.Format.RowsPerGroup).IsEqualTo(int.MaxValue);
    }

    /// <summary>Checks the picture types, the version and the vector rules a header carries.</summary>
    /// <param name="version">The format version.</param>
    /// <param name="pictureType">The picture type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, SorensonSparkPackets.IntraType)]
    [Arguments(1, SorensonSparkPackets.InterType)]
    [Arguments(1, SorensonSparkPackets.DisposableType)]
    public async Task Read_PictureType_SetsPredictionAndDisposal(int version, int pictureType)
    {
        var header = Read(new(version, SorensonSparkPackets.ByteSizeCode, Side, Side, pictureType, Quantizer, ExtraBytesBeforeCut));
        await Assert.That(header.IsPredictive).IsEqualTo(pictureType != SorensonSparkPackets.IntraType);
        await Assert.That(header.IsDisposable).IsEqualTo(pictureType == SorensonSparkPackets.DisposableType);
        await Assert.That(header.Quantizer).IsEqualTo(Quantizer);
        await Assert.That(header.Options.SorensonVersion).IsEqualTo(version == 0 ? H263SorensonVersion.Version0 : H263SorensonVersion.Version1);
        await Assert.That(header.Motion.UsesSorensonVectors).IsTrue();
        await Assert.That(header.Motion.ExtendsReference).IsTrue();
        await Assert.That(header.Motion.AllowsFourVectors).IsTrue();
        await Assert.That(header.Options.AllowsFourVectors).IsTrue();
    }

    /// <summary>Checks the header fields that make a packet invalid.</summary>
    /// <param name="sizeCode">The size code.</param>
    /// <param name="width">The custom width.</param>
    /// <param name="pictureType">The picture type.</param>
    /// <param name="quantizer">The quantizer.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(7, 16, SorensonSparkPackets.IntraType, Quantizer)]
    [Arguments(SorensonSparkPackets.ByteSizeCode, 0, SorensonSparkPackets.IntraType, Quantizer)]
    [Arguments(SorensonSparkPackets.ByteSizeCode, 16, 3, Quantizer)]
    [Arguments(SorensonSparkPackets.ByteSizeCode, 16, SorensonSparkPackets.IntraType, 0)]
    public async Task Read_ReservedOrZeroField_ThrowsInvalidData(int sizeCode, int width, int pictureType, int quantizer) =>
        await Assert.That(() => Read(new(0, sizeCode, width, Side, pictureType, quantizer, 0))).Throws<InvalidDataException>();

    /// <summary>Checks that a version Flash Player does not define is reported as unsupported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_VersionTwo_ThrowsNotSupported() =>
        await Assert.That(static () => Read(new(UndefinedVersion, SorensonSparkPackets.ByteSizeCode, Side, Side, SorensonSparkPackets.IntraType, Quantizer, 0))).Throws<NotSupportedException>();

    /// <summary>Checks that a packet without the 17-bit start code is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MissingStartCode_ThrowsInvalidData() =>
        await Assert.That(static () => ReadBytes([0x00, 0x01, 0x80, 0x00, 0x00, 0x00, 0x00, 0x00])).Throws<InvalidDataException>();

    /// <summary>Checks that a header cut off inside its extra information is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TruncatedHeader_ThrowsInvalidData()
    {
        var bytes = Write(new(0, SorensonSparkPackets.ByteSizeCode, Side, Side, SorensonSparkPackets.IntraType, Quantizer, ExtraBytesBeforeCut));
        await Assert.That(() => ReadBytes(bytes.AsSpan(0, bytes.Length - CutBytes).ToArray())).Throws<InvalidDataException>();
    }

    /// <summary>Checks that skipping extra information honours cancellation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CancelledWhileSkippingExtraBytes_Throws()
    {
        var bytes = Write(new(0, SorensonSparkPackets.ByteSizeCode, Side, Side, SorensonSparkPackets.IntraType, Quantizer, 1));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() =>
        {
            var bits = new MostSignificantBitReader(bytes);
            _ = H263SorensonHeader.Read(ref bits, cancellation.Token);
        }).Throws<OperationCanceledException>();
    }

    /// <summary>Checks the sizes a decoder accepts: those the header can express whose coded area fits in one array.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="expected">Whether the size is valid.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 1, true)]
    [Arguments(0, 16, false)]
    [Arguments(16, 0, false)]
    [Arguments(65_536, 16, false)]
    [Arguments(16, 65_536, false)]
    [Arguments(65_535, 16, true)]
    [Arguments(65_535, 65_535, false)]
    public async Task IsValidSize_ChecksRangeAndArea(int width, int height, bool expected) =>
        await Assert.That(H263SorensonHeader.IsValidSize(width, height)).IsEqualTo(expected);

    /// <summary>Writes a header followed by enough padding for any reader look-ahead.</summary>
    /// <param name="fields">The header fields.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Write(SorensonSparkHeaderFields fields)
    {
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, fields);
        return buffer.AsSpan(0, writer.Complete()).ToArray();
    }

    /// <summary>Writes and reads back a header.</summary>
    /// <param name="fields">The header fields.</param>
    /// <returns>The header the reader saw.</returns>
    private static H263PictureHeader Read(SorensonSparkHeaderFields fields) => ReadBytes(Write(fields));

    /// <summary>Reads a header from bytes.</summary>
    /// <param name="bytes">The packet bytes.</param>
    /// <returns>The header.</returns>
    private static H263PictureHeader ReadBytes(byte[] bytes)
    {
        var bits = new MostSignificantBitReader(bytes);
        return H263SorensonHeader.Read(ref bits, CancellationToken.None);
    }
}
