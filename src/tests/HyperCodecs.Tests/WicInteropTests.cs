// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Platform;
using HyperCodecs.Platform.Imaging.Windows;

namespace HyperCodecs.Tests;

/// <summary>Checks the Windows imaging calls that real images seldom reach: odd inputs, the other file kinds, and COM objects made in test code that fail the way a broken system would.</summary>
public sealed class WicInteropTests
{
    /// <summary>The number of decoders that eight signatures lead to, because both GIF signatures share one.</summary>
    private const int DistinctDecoders = 6;

    /// <summary>The HRESULT the fake stream gives for a refusal.</summary>
    private const int Refused = unchecked((int)0x80004005);

    /// <summary>The bits in a byte.</summary>
    private const int BitsInByte = 8;

    /// <summary>The number of the row of a bottom-up bitmap that is shown on top, counting from the top of the file.</summary>
    /// <summary>The number of planes of a bitmap.</summary>
    private const short OnePlane = 1;

    /// <summary>The width of the hand-made bitmap.</summary>
    private const int BitmapWidth = 2;

    /// <summary>The offset of the top row of the hand-made bitmap, which a bitmap stores last.</summary>
    private const int TopRowOffset = BitmapDataOffset + BitmapRowBytes;

    /// <summary>The offset of the second part of a pixel.</summary>
    private const int SecondPart = 1;

    /// <summary>The offset of the third part of a pixel.</summary>
    private const int ThirdPart = 2;

    /// <summary>The height of the hand-made bitmap.</summary>
    private const int BitmapHeight = 2;

    /// <summary>The size of a pixel of the hand-made bitmap, in bytes.</summary>
    private const int BitmapPixelBytes = 3;

    /// <summary>The bytes of a row of the hand-made bitmap, which end on a four byte boundary.</summary>
    private const int BitmapRowBytes = 8;

    /// <summary>The offset of the pixels in the hand-made bitmap.</summary>
    private const int BitmapDataOffset = 54;

    /// <summary>The length of the information header of a bitmap.</summary>
    private const int BitmapInfoLength = 40;

    /// <summary>The offset of the width in a bitmap file.</summary>
    private const int BitmapWidthOffset = 18;

    /// <summary>The offset of the height in a bitmap file.</summary>
    private const int BitmapHeightOffset = 22;

    /// <summary>The offset of the number of planes in a bitmap file.</summary>
    private const int BitmapPlanesOffset = 26;

    /// <summary>The offset of the bits for each pixel in a bitmap file.</summary>
    private const int BitmapBitsOffset = 28;

    /// <summary>The offset of the size of the information header in a bitmap file.</summary>
    private const int BitmapInfoOffset = 14;

    /// <summary>The offset of the offset of the pixels in a bitmap file.</summary>
    private const int BitmapDataOffsetOffset = 10;

    /// <summary>The offset of the size of the file in a bitmap file.</summary>
    private const int BitmapFileSizeOffset = 2;

    /// <summary>The value that stands for a pixel's blue part in the hand-made bitmap.</summary>
    private const byte Blue = 0x10;

    /// <summary>The value that stands for a pixel's green part in the hand-made bitmap.</summary>
    private const byte Green = 0x20;

    /// <summary>The value that stands for a pixel's red part in the hand-made bitmap.</summary>
    private const byte Red = 0x30;

    /// <summary>The byte a bitmap uses for a fully opaque pixel once it is read as RGBA.</summary>
    private const byte Opaque = 0xFF;

    /// <summary>The number of bytes of a pixel read as RGBA.</summary>
    private const int RedGreenBlueAlphaBytes = 4;

    /// <summary>The longest a thread may take to run its work.</summary>
    private const int ThreadLimitSeconds = 30;

    /// <summary>The first byte of a file the decoder lookup recognizes.</summary>
    private const byte Dimension = 3;

    /// <summary>A length that no span can hold.</summary>
    private const ulong TooLong = (ulong)int.MaxValue + 1;

    /// <summary>The size of the image the encoder tests write.</summary>
    private static readonly ImageSize OnePixel = new(1, 1);

    /// <summary>The size of the hand-made bitmap.</summary>
    private static readonly ImageSize BitmapSize = new(BitmapWidth, BitmapHeight);

    /// <summary>The first pixel of the hand-made bitmap once it is read as RGBA.</summary>
    private static readonly byte[] FirstPixel = [Red, Green, Blue, Opaque];

    /// <summary>The words that say what the lookups tell about each kind of file, with the first bytes of a file of that kind.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryGetDecoder_EachSignature_FindsADecoder()
    {
        byte[][] signatures =
        [
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
            [0xFF, 0xD8, 0xFF],
            [(byte)'B', (byte)'M'],
            [0x00, 0x00, 0x01, 0x00],
            [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7', (byte)'a'],
            [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a'],
            [(byte)'I', (byte)'I', (byte)'*', 0],
            [(byte)'M', (byte)'M', 0, (byte)'*'],
        ];
        var found = new List<Guid>();

        foreach (var signature in signatures)
        {
            await Assert.That(WicFormats.TryGetDecoder(signature, out var decoder)).IsTrue();
            found.Add(decoder);
        }

        await Assert.That(found.Distinct().Count()).IsEqualTo(DistinctDecoders);
        await Assert.That(WicFormats.TryGetDecoder([Dimension, Dimension], out _)).IsFalse();
        await Assert.That(WicFormats.TryGetDecoder([], out _)).IsFalse();
    }

    /// <summary>The kinds of file Windows writes are found, and the others are not.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryGetEncoder_EachFormat_FindsAnEncoderOrNot()
    {
        await Assert.That(WicFormats.TryGetEncoder(ImageFileFormat.Png, out var png)).IsTrue();
        await Assert.That(WicFormats.TryGetEncoder(ImageFileFormat.Tiff, out var tiff)).IsTrue();
        await Assert.That(WicFormats.TryGetEncoder(ImageFileFormat.Jpeg, out var jpeg)).IsTrue();
        await Assert.That(WicFormats.TryGetEncoder(ImageFileFormat.Bmp, out _)).IsFalse();
        await Assert.That(new[] { png.ClassIdentifier, tiff.ClassIdentifier, jpeg.ClassIdentifier }.Distinct().Count()).IsEqualTo(Dimension);
    }

    /// <summary>COM starts on a thread that has no apartment and needs balancing, and a thread that already has a single threaded apartment carries on in it and needs no balancing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Enter_ApartmentModels_BalanceOnlyWhatWasEntered()
    {
        var entered = WicCom.Enter();
        WicCom.Leave(entered);
        var enteredAgain = await OnThread(ApartmentState.MTA);
        var keptSingleThreaded = await OnThread(ApartmentState.STA);

        await Assert.That(entered).IsTrue();
        await Assert.That(enteredAgain).IsTrue();
        await Assert.That(keptSingleThreaded).IsFalse();
    }

    /// <summary>A failed status throws with the operation and the status in the message, and a success does not.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Check_StatusFailure_ThrowsWithTheReason()
    {
        WicCom.Check(0, "doing nothing");
        var thrown = Capture(static () => WicCom.Check(unchecked((int)0x80004005), "doing something"));

        await Assert.That(thrown).IsTypeOf<IOException>();
        await Assert.That(Required.Value(thrown).Message).IsEqualTo("Windows Imaging Component failed while doing something (0x80004005).");
        await Assert.That(thrown.HResult).IsEqualTo(unchecked((int)0x80004005));
    }

    /// <summary>The image calls say why they cannot read or write what they are given.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SystemImageCodecs_UnusableRequests_GiveTheReason()
    {
        var writer = new ArrayBufferWriter<byte>();
        var pixels = new byte[RedGreenBlueAlphaBytes];
        var unknown = SystemImageCodecs.TryGetSize([Dimension, Dimension], out _, out var unknownReason, CancellationToken.None);
        var unwritable = SystemImageCodecs.TryEncode(ImageFileFormat.Bmp, pixels, OnePixel, writer, out var unwritableReason, CancellationToken.None);

        await Assert.That(unknown).IsFalse();
        await Assert.That(unknownReason).IsEqualTo("The image has no recognized signature for a built-in Windows decoder.");
        await Assert.That(unwritable).IsFalse();
        await Assert.That(unwritableReason).IsEqualTo("The Windows image backend does not write this format.");
    }

    /// <summary>A bitmap made by hand is read: the size alone, then the size and the pixels as straight RGBA.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryRead_HandMadeBitmap_GivesTheSizeAndPixels()
    {
        var bitmap = Bitmap();
        var pixels = Pixels();

        var sized = SystemImageCodecs.TryGetSize(bitmap, out var size, out var sizeReason, CancellationToken.None);
        var decoded = SystemImageCodecs.TryDecode(bitmap, pixels, out var decodedSize, out var decodeReason, CancellationToken.None);

        await Assert.That(sized).IsTrue();
        await Assert.That(sizeReason).IsNull();
        await Assert.That(size).IsEqualTo(BitmapSize);
        await Assert.That(decoded).IsTrue();
        await Assert.That(decodeReason).IsNull();
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(pixels.AsSpan(0, RedGreenBlueAlphaBytes).SequenceEqual(FirstPixel)).IsTrue();
    }

    /// <summary>A JPEG file the system wrote is read back to the same size.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryRead_JpegWrittenBySystem_GivesTheSameSize()
    {
        var writer = new ArrayBufferWriter<byte>();
        var pixels = Pixels();
        Array.Fill(pixels, Opaque);

        var written = SystemImageCodecs.TryEncode(ImageFileFormat.Jpeg, pixels, BitmapSize, writer, out var writeReason, CancellationToken.None);
        var read = SystemImageCodecs.TryGetSize(writer.WrittenSpan, out var size, out var readReason, CancellationToken.None);

        await Assert.That(written).IsTrue();
        await Assert.That(writeReason).IsNull();
        await Assert.That(read).IsTrue();
        await Assert.That(readReason).IsNull();
        await Assert.That(size).IsEqualTo(BitmapSize);
    }

    /// <summary>A file with the signature of a kind but nothing else gives the reason it could not be opened.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryRead_SignatureOnly_GivesTheReason()
    {
        var read = SystemImageCodecs.TryGetSize("BM"u8, out var size, out var reason, CancellationToken.None);

        await Assert.That(read).IsFalse();
        await Assert.That(size).IsEqualTo(default(ImageSize));
        await Assert.That(reason).Contains("opening the first frame");
    }

    /// <summary>A frame with a size no packed span can hold, or a copy Windows refuses, is reported, and a destination that is too short is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReadFrame_UnusableFrames_ThrowOrRefuse()
    {
        await Assert.That(static () => ReadFrame(0, 1, false, 0)).Throws<IOException>();
        await Assert.That(static () => ReadFrame(1, 0, false, 0)).Throws<IOException>();
        await Assert.That(static () => ReadFrame(uint.MaxValue, BitmapHeight, false, 0)).Throws<IOException>();
        await Assert.That(static () => ReadFrame(BitmapWidth, BitmapHeight, true, 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ReadFrame(BitmapWidth, BitmapHeight, true, BitmapWidth * BitmapHeight * RedGreenBlueAlphaBytes)).Throws<IOException>();
        await Assert.That(ReadFrame(BitmapWidth, BitmapHeight, false, 0)).IsEqualTo(BitmapSize);
    }

    /// <summary>An encoder class Windows does not have gives the reason it could not be opened.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryWrite_UnknownEncoder_GivesTheReason()
    {
        var writer = new ArrayBufferWriter<byte>();
        _ = WicFormats.TryGetEncoder(ImageFileFormat.Png, out var png);
        var missing = png with { ClassIdentifier = Guid.NewGuid() };

        var written = WicEncoder.TryWrite(missing, Pixels(), OnePixel, writer, out var reason, CancellationToken.None);

        await Assert.That(written).IsFalse();
        await Assert.That(reason).Contains("opening the encoder");
    }

    /// <summary>A frame set up for another pixel format than the encoder writes is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OpenFrame_EncoderChangesThePixelFormat_Throws() =>
        await Assert.That(static () => OpenFrameWithTheWrongFormat()).Throws<IOException>();

    /// <summary>A stream that is empty, too long, or that fails or comes up short when it is read is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CopyFile_BrokenStreams_Throw()
    {
        await Assert.That(static () => CopyFile(new() { SeekEndResult = Refused })).Throws<IOException>();
        await Assert.That(static () => CopyFile(new() { Length = 0 })).Throws<IOException>();
        await Assert.That(static () => CopyFile(new() { Length = TooLong })).Throws<IOException>();
        await Assert.That(static () => CopyFile(new() { Length = 1, SeekStartResult = Refused })).Throws<IOException>();
        await Assert.That(static () => CopyFile(new() { Length = 1, ReadResult = Refused })).Throws<IOException>();
        await Assert.That(static () => CopyFile(new() { Length = BitmapWidth, BytesRead = 1 })).Throws<IOException>();
        await Assert.That(CopyFile(new() { Length = BitmapWidth, BytesRead = BitmapWidth })).IsEqualTo(BitmapWidth);
    }

    /// <summary>Makes a buffer for the pixels of the hand-made bitmap as RGBA.</summary>
    /// <returns>The buffer, which is all zero.</returns>
    private static byte[] Pixels() => new byte[BitmapWidth * BitmapHeight * RedGreenBlueAlphaBytes];

    /// <summary>Makes a bitmap file of two by two pixels, the first of which is blue 0x10, green 0x20 and red 0x30.</summary>
    /// <returns>The file.</returns>
    private static byte[] Bitmap()
    {
        var file = new byte[BitmapDataOffset + (BitmapRowBytes * BitmapHeight)];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(BitmapFileSizeOffset), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(BitmapDataOffsetOffset), BitmapDataOffset);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(BitmapInfoOffset), BitmapInfoLength);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(BitmapWidthOffset), BitmapWidth);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(BitmapHeightOffset), BitmapHeight);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(BitmapPlanesOffset), OnePlane);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(BitmapBitsOffset), BitmapPixelBytes * BitsInByte);

        // Rows are stored bottom first, so the top row is the last one.
        file[TopRowOffset] = Blue;
        file[TopRowOffset + SecondPart] = Green;
        file[TopRowOffset + ThirdPart] = Red;
        return file;
    }

    /// <summary>Runs work and gives the exception it threw.</summary>
    /// <param name="work">The work.</param>
    /// <returns>The exception, or <see langword="null"/>.</returns>
    private static IOException? Capture(Action work)
    {
        try
        {
            work();
            return null;
        }
        catch (IOException exception)
        {
            return exception;
        }
    }

    /// <summary>Reads a frame made in test code.</summary>
    /// <param name="width">The width the frame reports.</param>
    /// <param name="height">The height the frame reports.</param>
    /// <param name="copyPixels">Whether to copy the pixels.</param>
    /// <param name="destinationLength">The length of the destination.</param>
    /// <returns>The size of the frame.</returns>
    private static ImageSize ReadFrame(uint width, uint height, bool copyPixels, int destinationLength)
    {
        using var source = new FakeBitmapSource(width, height);
        unsafe
        {
            _ = WicDecoder.ReadFrame(source.Pointer, new byte[destinationLength], copyPixels, out var size, out _, CancellationToken.None);
            return size;
        }
    }

    /// <summary>Asks a JPEG encoder for a frame in a pixel format that it changes.</summary>
    private static void OpenFrameWithTheWrongFormat()
    {
        _ = WicFormats.TryGetEncoder(ImageFileFormat.Jpeg, out var jpeg);
        _ = WicFormats.TryGetEncoder(ImageFileFormat.Png, out var png);
        var uninitialize = WicCom.Enter();
        unsafe
        {
            void* stream = null;
            void* encoder = null;
            void* frame = null;
            try
            {
                WicWriteInterop.OpenEncoder(jpeg.ClassIdentifier, &stream, &encoder);
                WicWriteInterop.OpenFrame(encoder, png.PixelFormat, OnePixel, &frame);
            }
            finally
            {
                WicCom.Leave(uninitialize);
            }
        }
    }

    /// <summary>Copies a stream made in test code.</summary>
    /// <param name="stream">The stream.</param>
    /// <returns>The number of bytes the writer was advanced by.</returns>
    private static int CopyFile(FakeStream stream)
    {
        using (stream)
        {
            var writer = new ArrayBufferWriter<byte>();
            unsafe
            {
                WicWriteInterop.CopyFile(stream.Pointer, writer, CancellationToken.None);
            }

            return writer.WrittenCount;
        }
    }

    /// <summary>Enters COM on a thread with the given apartment state.</summary>
    /// <param name="apartment">The apartment state of the thread.</param>
    /// <returns>Whether the entry asks to be balanced.</returns>
    private static Task<bool> OnThread(ApartmentState apartment)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(static state =>
        {
            var done = (TaskCompletionSource<bool>)RequiredState.Value(state);
            try
            {
                var entered = WicCom.Enter();
                WicCom.Leave(entered);
                done.SetResult(entered);
            }
            catch (Exception exception)
            {
                done.SetException(exception);
            }
        });
        thread.SetApartmentState(apartment);
        thread.Start(done);
        return done.Task.WaitAsync(TimeSpan.FromSeconds(ThreadLimitSeconds));
    }
}
#endif
