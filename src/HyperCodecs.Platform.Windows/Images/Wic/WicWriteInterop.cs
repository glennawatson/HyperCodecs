// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using NativeCom = HyperCodecs.Platform.Video.MediaFoundation.Com;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Calls the WIC output interfaces from wincodec.h and the memory stream interface from objidl.h.</summary>
internal static unsafe class WicWriteInterop
{
    /// <summary>The WIC status for a pixel format that the encoder cannot write.</summary>
    private const int UnsupportedPixelFormat = unchecked((int)0x88982F80);

    /// <summary>The status for an encoded output that is empty or too long for a writer's span (<c>E_BOUNDS</c>).</summary>
    private const int OutputDoesNotFit = unchecked((int)0x8000000B);

    /// <summary>The status for a stream that gave fewer bytes than its length (<c>E_UNEXPECTED</c>).</summary>
    private const int TruncatedOutput = unchecked((int)0x8000FFFF);

    /// <summary>What the backend attempts to make the encoder.</summary>
    private const string OpenEncoderOperation = "opening the encoder";

    /// <summary>What the backend attempts to write a frame.</summary>
    private const string FrameOperation = "writing the image frame";

    /// <summary>What the backend attempts to finish the container.</summary>
    private const string CommitOperation = "committing the encoded image";

    /// <summary>WICBitmapEncoderNoCache sends scanlines to the output stream instead of caching a second frame.</summary>
    private const uint NoFrameCache = 2;

    /// <summary>The IWICBitmapEncoder::Initialize slot.</summary>
    private const int InitializeEncoderSlot = 3;

    /// <summary>The IWICBitmapEncoder::CreateNewFrame slot.</summary>
    private const int CreateFrameSlot = 10;

    /// <summary>The IWICBitmapEncoder::Commit slot.</summary>
    private const int CommitEncoderSlot = 11;

    /// <summary>The IWICBitmapFrameEncode::Initialize slot.</summary>
    private const int InitializeFrameSlot = 3;

    /// <summary>The IWICBitmapFrameEncode::SetSize slot.</summary>
    private const int SetSizeSlot = 4;

    /// <summary>The IWICBitmapFrameEncode::SetPixelFormat slot.</summary>
    private const int SetPixelFormatSlot = 6;

    /// <summary>The IWICBitmapFrameEncode::WritePixels slot.</summary>
    private const int WritePixelsSlot = 10;

    /// <summary>The IWICBitmapFrameEncode::Commit slot.</summary>
    private const int CommitFrameSlot = 12;

    /// <summary>The inherited ISequentialStream::Read slot.</summary>
    private const int ReadSlot = 3;

    /// <summary>The IStream::Seek slot after IUnknown and ISequentialStream.</summary>
    private const int SeekSlot = 5;

    /// <summary>STREAM_SEEK_SET, relative to the beginning of the stream.</summary>
    private const uint SeekStart = 0;

    /// <summary>STREAM_SEEK_END, relative to the logical end of the stream.</summary>
    private const uint SeekEnd = 2;

    /// <summary>The IWICBitmapEncoder interface identifier.</summary>
    private static readonly Guid EncoderInterface = new("00000103-a8f2-4877-ba0a-fd2b6645fb94");

    /// <summary>Creates the native output stream and activates the requested encoder.</summary>
    /// <param name="classIdentifier">The exact Microsoft encoder class.</param>
    /// <param name="stream">Receives the IStream reference. The caller releases it on every path.</param>
    /// <param name="encoder">Receives the encoder reference. The caller releases it on every path.</param>
    /// <exception cref="IOException">Windows could not make the stream or the encoder.</exception>
    internal static void OpenEncoder(Guid classIdentifier, void** stream, void** encoder)
    {
        WicCom.Check(NativeMethods.CreateStreamOnGlobalMemoryHandle(0, 1, stream), OpenEncoderOperation);
        WicCom.Create(classIdentifier, EncoderInterface, encoder, OpenEncoderOperation);
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, void*, uint, int>)NativeCom.Slot(*encoder, InitializeEncoderSlot))(*encoder, *stream, NoFrameCache), OpenEncoderOperation);
    }

    /// <summary>Sets up an encoder's first frame, rejecting silent pixel-format substitution.</summary>
    /// <param name="encoder">The initialized encoder.</param>
    /// <param name="pixelFormat">The exact format of the bands passed to the frame.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="frame">Receives the frame reference. The caller releases it on every path.</param>
    /// <exception cref="IOException">Windows could not set up the frame.</exception>
    internal static void OpenFrame(void* encoder, Guid pixelFormat, ImageSize size, void** frame)
    {
        void* options = null;
        try
        {
            WicCom.Check(((delegate* unmanaged[Stdcall]<void*, void**, void**, int>)NativeCom.Slot(encoder, CreateFrameSlot))(encoder, frame, &options), FrameOperation);
            ConfigureFrame(*frame, options, pixelFormat, size);
        }
        finally
        {
            NativeCom.Release(options);
        }
    }

    /// <summary>Passes a contiguous full-width band of rows to the frame.</summary>
    /// <param name="frame">The initialized frame.</param>
    /// <param name="rows">The number of rows in the band.</param>
    /// <param name="stride">The bytes per input row.</param>
    /// <param name="band">The converted BGR or BGRA rows.</param>
    /// <exception cref="IOException">Windows could not take the rows.</exception>
    internal static void WritePixels(void* frame, uint rows, uint stride, ReadOnlySpan<byte> band)
    {
        fixed (byte* bytes = band)
        {
            WicCom.Check(((delegate* unmanaged[Stdcall]<void*, uint, uint, uint, byte*, int>)NativeCom.Slot(frame, WritePixelsSlot))(frame, rows, stride, (uint)band.Length, bytes), FrameOperation);
        }
    }

    /// <summary>Commits the frame data before the container is finalized.</summary>
    /// <param name="frame">The frame with all scanlines submitted.</param>
    /// <exception cref="IOException">Windows could not commit the frame.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void CommitFrame(void* frame) =>
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, int>)NativeCom.Slot(frame, CommitFrameSlot))(frame), FrameOperation);

    /// <summary>Finalizes the single-frame image's container.</summary>
    /// <param name="encoder">The encoder with its frame committed.</param>
    /// <exception cref="IOException">Windows could not commit the container.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void CommitEncoder(void* encoder) =>
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, int>)NativeCom.Slot(encoder, CommitEncoderSlot))(encoder), CommitOperation);

    /// <summary>Copies only the logical stream extent, not rounded HGLOBAL allocation bytes.</summary>
    /// <param name="stream">The memory stream with a completed image.</param>
    /// <param name="destination">The writer whose position changes only after a complete read.</param>
    /// <param name="cancellationToken">Cancels before advancing the writer.</param>
    /// <exception cref="IOException">The stream could not be read in full.</exception>
    internal static void CopyFile(void* stream, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var seek = (delegate* unmanaged[Stdcall]<void*, long, uint, ulong*, int>)NativeCom.Slot(stream, SeekSlot);
        Unsafe.SkipInit(out ulong length);
        WicCom.Check(seek(stream, 0, SeekEnd, &length), "reading the encoded stream length");
        WicCom.Check(length is 0 or > int.MaxValue ? OutputDoesNotFit : 0, "checking the encoded stream length");
        WicCom.Check(seek(stream, 0, SeekStart, null), "rewinding the encoded stream");
        cancellationToken.ThrowIfCancellationRequested();
        ReadFile(stream, destination, (int)length, cancellationToken);
    }

    /// <summary>Sets size and exact native format, using the encoder's default property options.</summary>
    /// <param name="frame">The encoder's new frame.</param>
    /// <param name="options">The default encoder options associated with the frame.</param>
    /// <param name="pixelFormat">The native source format requested.</param>
    /// <param name="size">The final image dimensions.</param>
    /// <exception cref="IOException">Windows could not set up the frame, or would write another pixel format.</exception>
    private static void ConfigureFrame(void* frame, void* options, Guid pixelFormat, ImageSize size)
    {
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, void*, int>)NativeCom.Slot(frame, InitializeFrameSlot))(frame, options), FrameOperation);
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, uint, uint, int>)NativeCom.Slot(frame, SetSizeSlot))(frame, (uint)size.Width, (uint)size.Height), FrameOperation);
        var chosen = pixelFormat;
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, Guid*, int>)NativeCom.Slot(frame, SetPixelFormatSlot))(frame, &chosen), FrameOperation);
        WicCom.Check(chosen == pixelFormat ? 0 : UnsupportedPixelFormat, FrameOperation);
    }

    /// <summary>Reads the file and advances the caller's writer only on success.</summary>
    /// <param name="stream">The completed IStream rewound to its start.</param>
    /// <param name="destination">The caller's writer.</param>
    /// <param name="length">The exact logical length in bytes.</param>
    /// <param name="cancellationToken">Cancels before committing the output.</param>
    /// <exception cref="IOException">Windows could not read the stream in full.</exception>
    private static void ReadFile(void* stream, IBufferWriter<byte> destination, int length, CancellationToken cancellationToken)
    {
        var output = destination.GetSpan(length);
        Unsafe.SkipInit(out uint actual);
        fixed (byte* bytes = output)
        {
            WicCom.Check(((delegate* unmanaged[Stdcall]<void*, byte*, uint, uint*, int>)NativeCom.Slot(stream, ReadSlot))(stream, bytes, (uint)length, &actual), "reading the encoded stream");
        }

        WicCom.Check(actual == (uint)length ? 0 : TruncatedOutput, "reading the encoded stream");
        cancellationToken.ThrowIfCancellationRequested();
        destination.Advance(length);
    }
}
