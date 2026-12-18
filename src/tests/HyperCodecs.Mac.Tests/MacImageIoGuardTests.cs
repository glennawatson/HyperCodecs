// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Platform;
using HyperCodecs.Platform.Images.ImageIo;
using CoreFoundation = HyperCodecs.Platform.Video.VideoToolbox.NativeMethods;
using ImageIoNative = HyperCodecs.Platform.Images.ImageIo.NativeMethods;

namespace HyperCodecs.Mac.Tests;

/// <summary>Checks what the Image I/O code does with the answers a healthy system does not give.</summary>
public sealed class MacImageIoGuardTests
{
    /// <summary>The Core Foundation number type of a 64 bit integer.</summary>
    private const int Signed64 = 4;

    /// <summary>The Core Foundation UTF-8 encoding identifier.</summary>
    private const uint Utf8Encoding = 0x08000100;

    /// <summary>The bits of a component of straight RGBA8.</summary>
    private const uint ComponentBits = 8;

    /// <summary>The bits of a pixel of straight RGBA8.</summary>
    private const uint PixelBits = 32;

    /// <summary>The bytes of a packed row of the two by two test picture.</summary>
    private const int RowBytes = 8;

    /// <summary>The rows and columns of the small test picture.</summary>
    private const int Side = 2;

    /// <summary>A width past the 65,535 pixels a JPEG can record.</summary>
    private const int WiderThanJpeg = 70_000;

    /// <summary>A missing framework or name reads as zero.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AppleSymbols_Missing_IsZero()
    {
        await Assert.That(AppleSymbols.Address("/no/such/framework", "kCGColorSpaceSRGB")).IsEqualTo((nint)0);
        await Assert.That(AppleSymbols.Value(ImageIoNative.CoreGraphics, "kNoSuchName")).IsEqualTo((nint)0);
        await Assert.That(AppleSymbols.Value(ImageIoNative.CoreGraphics, "kCGColorSpaceSRGB")).IsNotEqualTo((nint)0);
    }

    /// <summary>Only numbers that are whole, positive and small enough are a dimension.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPositive_Values_AcceptsOnlyPositiveIntegers()
    {
        await Assert.That(ImageIoProperties.ReadPositive(0)).IsEqualTo(0);
        await Assert.That(ReadString()).IsEqualTo(0);
        await Assert.That(ReadNumber(long.MaxValue)).IsEqualTo(0);
        await Assert.That(ReadNumber(-1)).IsEqualTo(0);
        await Assert.That(ReadNumber(RowBytes)).IsEqualTo(RowBytes);
        await Assert.That(ImageIoProperties.TryGetSize(0, out _)).IsFalse();
    }

    /// <summary>Dimensions that are empty or overflow one buffer are refused.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="accepted">Whether they are usable.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1, false)]
    [Arguments(1, 0, false)]
    [Arguments(int.MaxValue, 2, false)]
    [Arguments(2, 3, true)]
    public async Task TryGetSize_Dimensions_AreChecked(int width, int height, bool accepted) =>
        await Assert.That(ImageIoPixels.TryGetSize((nuint)width, (nuint)height, out _)).IsEqualTo(accepted);

    /// <summary>Straight RGBA8 is accepted in either byte order, and any other layout is not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsStraight_Layouts_AcceptsOnlyStraightRgba()
    {
        const uint Straight = ImageIoPixels.StraightLast;
        const int Model = ImageIoPixels.RedGreenBlueModel;

        await Assert.That(ImageIoRead.IsStraightRedGreenBlueAlpha(Straight, ComponentBits, PixelBits, Model)).IsTrue();
        await Assert.That(ImageIoRead.IsStraightRedGreenBlueAlpha(Straight | ImageIoPixels.ByteOrderBig, ComponentBits, PixelBits, Model)).IsTrue();
        await Assert.That(ImageIoRead.IsStraightRedGreenBlueAlpha(ImageIoPixels.PremultipliedLast, ComponentBits, PixelBits, Model)).IsFalse();
        await Assert.That(ImageIoRead.IsStraightRedGreenBlueAlpha(Straight | ImageIoPixels.FloatComponents, ComponentBits, PixelBits, Model)).IsFalse();
        await Assert.That(ImageIoRead.IsStraightRedGreenBlueAlpha(Straight, PixelBits, PixelBits, Model)).IsFalse();
        await Assert.That(ImageIoRead.IsStraightRedGreenBlueAlpha(Straight, ComponentBits, ComponentBits, Model)).IsFalse();
        await Assert.That(ImageIoRead.IsStraightRedGreenBlueAlpha(Straight, ComponentBits, PixelBits, 0)).IsFalse();
    }

    /// <summary>Padded and packed rows both copy to packed rows.</summary>
    /// <param name="stride">The bytes from one native row to the next.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(RowBytes)]
    [Arguments(RowBytes + RowBytes)]
    public async Task TryCopyRows_Stride_DropsThePadding(int stride)
    {
        var source = new byte[stride * Side];
        source.AsSpan(0, RowBytes).Fill(1);
        source.AsSpan(stride, RowBytes).Fill(Side);
        var destination = new byte[RowBytes * Side];

        var copied = ImageIoRead.TryCopyRows(source, (nuint)stride, new(Side, Side), destination, CancellationToken.None);

        await Assert.That(copied).IsTrue();
        await Assert.That(destination[RowBytes - 1]).IsEqualTo((byte)1);
        await Assert.That(destination[RowBytes]).IsEqualTo((byte)Side);
    }

    /// <summary>Rows the data does not hold are not read, and a cancelled copy throws.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCopyRows_BadGeometry_IsRefused()
    {
        var data = new byte[RowBytes * Side];
        var destination = new byte[RowBytes * Side];
        ImageSize size = new(Side, Side);

        await Assert.That(ImageIoRead.TryCopyRows(data, RowBytes - 1, size, destination, CancellationToken.None)).IsFalse();
        await Assert.That(ImageIoRead.TryCopyRows(data, unchecked((nuint)(-1)), size, destination, CancellationToken.None)).IsFalse();
        await Assert.That(ImageIoRead.TryCopyRows(data.AsSpan(1), RowBytes, size, destination, CancellationToken.None)).IsFalse();
        await Assert.That(() => ImageIoRead.TryCopyRows(data, RowBytes, size, destination, new(true))).Throws<OperationCanceledException>();
        await Assert.That(ImageIoRead.DataBytes(0).IsEmpty).IsTrue();
    }

    /// <summary>A missing color space gives a reason and no bitmap.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RenderOpaque_NoColorSpace_GivesAReason() =>
        await Assert.That(ImageIoRead.RenderOpaque(0, new(1, 1), 0, new byte[sizeof(uint)])).IsNotNull();

    /// <summary>A source with no frame gives a reason and no pixels.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WritePixels_NoFrame_GivesAReason() =>
        await Assert.That(ImageIoRead.WritePixels(0, new(1, 1), new byte[sizeof(uint)], CancellationToken.None)).IsNotNull();

    /// <summary>A format Image I/O does not write is refused with a reason.</summary>
    /// <param name="format">The format.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageFileFormat.Unknown)]
    [Arguments(ImageFileFormat.Pam)]
    [Arguments(ImageFileFormat.Qoi)]
    public async Task TryEncode_UnsupportedFormat_GivesAReason(ImageFileFormat format)
    {
        var writer = new ArrayBufferWriter<byte>();

        var encoded = ImageIoWrite.TryEncode(format, new byte[sizeof(uint)], new(1, 1), writer, out var reason, CancellationToken.None);

        await Assert.That(encoded).IsFalse();
        await Assert.That(reason).IsNotNull();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>A picture too wide for a JPEG gives a reason and writes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryEncode_TooWideForJpeg_GivesAReason()
    {
        ImageSize size = new(WiderThanJpeg, 1);
        var writer = new ArrayBufferWriter<byte>();

        var encoded = ImageIoWrite.TryEncode(ImageFileFormat.Jpeg, new byte[size.RedGreenBlueAlphaByteCount], size, writer, out var reason, CancellationToken.None);

        await Assert.That(encoded).IsFalse();
        await Assert.That(reason).IsNotNull();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>A missing image or an unknown file type writes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteImage_NothingToWrite_GivesAReason()
    {
        var writer = new ArrayBufferWriter<byte>();

        await Assert.That(ImageIoWrite.WriteImage(0, "public.png\0"u8, writer, CancellationToken.None)).IsNotNull();

        // The image is never read, because no encoder is made for the type.
        await Assert.That(ImageIoWrite.WriteImage(1, "example.no-such-type\0"u8, writer, CancellationToken.None)).IsNotNull();
        await Assert.That(CommitNothing(writer)).IsFalse();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Offers a file of no bytes to the writer.</summary>
    /// <param name="writer">The writer.</param>
    /// <returns>Whether it was taken.</returns>
    private static unsafe bool CommitNothing(ArrayBufferWriter<byte> writer)
    {
        byte* none = null;
        return ImageIoWrite.TryCommitFile(none, 0, writer, CancellationToken.None);
    }

    /// <summary>Reads a Core Foundation number as a dimension.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The dimension.</returns>
    private static unsafe int ReadNumber(long value)
    {
        var number = CoreFoundation.CoreFoundationNumberCreate(null, Signed64, (int*)&value);
        try
        {
            return ImageIoProperties.ReadPositive((nint)number);
        }
        finally
        {
            CoreFoundation.CoreFoundationRelease(number);
        }
    }

    /// <summary>Reads a Core Foundation string as a dimension.</summary>
    /// <returns>The dimension.</returns>
    private static unsafe int ReadString()
    {
        fixed (byte* characters = "8\0"u8)
        {
            var text = ImageIoNative.CoreFoundationStringCreateWithCString(0, characters, Utf8Encoding);
            try
            {
                return ImageIoProperties.ReadPositive(text);
            }
            finally
            {
                CoreFoundation.CoreFoundationRelease((void*)text);
            }
        }
    }
}
