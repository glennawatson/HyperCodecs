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
    /// <param name="classId">The exact Microsoft encoder class.</param>
    /// <param name="stream">Receives the IStream reference. The caller releases it on every path.</param>
    /// <param name="encoder">Receives the encoder reference. The caller releases it on every path.</param>
    /// <returns>The WIC or COM status.</returns>
    internal static int OpenEncoder(Guid classId, void** stream, void** encoder)
    {
        var status = NativeMethods.CreateStreamOnHGlobal(0, 1, stream);
        if (status < 0)
        {
            return status;
        }

        status = WicCom.Create(classId, EncoderInterface, encoder);
        return status < 0
            ? status
            : ((delegate* unmanaged[Stdcall]<void*, void*, uint, int>)NativeCom.Slot(*encoder, InitializeEncoderSlot))(*encoder, *stream, NoFrameCache);
    }

    /// <summary>Sets up an encoder's first frame, rejecting silent pixel-format substitution.</summary>
    /// <param name="encoder">The initialized encoder.</param>
    /// <param name="pixelFormat">The exact format of the bands passed to the frame.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="frame">Receives the frame reference. The caller releases it on every path.</param>
    /// <returns>The WIC status.</returns>
    internal static int OpenFrame(void* encoder, Guid pixelFormat, ImageSize size, void** frame)
    {
        void* options = null;
        try
        {
            var status = ((delegate* unmanaged[Stdcall]<void*, void**, void**, int>)NativeCom.Slot(encoder, CreateFrameSlot))(encoder, frame, &options);
            return status < 0 ? status : ConfigureFrame(*frame, options, pixelFormat, size);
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
    /// <returns>The WIC status.</returns>
    internal static int WritePixels(void* frame, uint rows, uint stride, ReadOnlySpan<byte> band)
    {
        fixed (byte* bytes = band)
        {
            return ((delegate* unmanaged[Stdcall]<void*, uint, uint, uint, byte*, int>)NativeCom.Slot(frame, WritePixelsSlot))(frame, rows, stride, (uint)band.Length, bytes);
        }
    }

    /// <summary>Commits the frame data before the container is finalized.</summary>
    /// <param name="frame">The frame with all scanlines submitted.</param>
    /// <returns>The WIC status.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CommitFrame(void* frame) =>
        ((delegate* unmanaged[Stdcall]<void*, int>)NativeCom.Slot(frame, CommitFrameSlot))(frame);

    /// <summary>Finalizes the single-frame image's container.</summary>
    /// <param name="encoder">The encoder with its frame committed.</param>
    /// <returns>The WIC status.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CommitEncoder(void* encoder) =>
        ((delegate* unmanaged[Stdcall]<void*, int>)NativeCom.Slot(encoder, CommitEncoderSlot))(encoder);

    /// <summary>Copies only the logical stream extent, not rounded HGLOBAL allocation bytes.</summary>
    /// <param name="stream">The memory stream with a completed image.</param>
    /// <param name="destination">The writer whose position changes only after a complete read.</param>
    /// <param name="reason">The native stream failure, if any.</param>
    /// <param name="cancellationToken">Cancels before advancing the writer.</param>
    /// <returns>Whether the stream was copied in full.</returns>
    internal static bool CopyFile(void* stream, IBufferWriter<byte> destination, out string? reason, CancellationToken cancellationToken)
    {
        var seek = (delegate* unmanaged[Stdcall]<void*, long, uint, ulong*, int>)NativeCom.Slot(stream, SeekSlot);
        Unsafe.SkipInit(out ulong length);
        var status = seek(stream, 0, SeekEnd, &length);
        if (status < 0 || length is 0 or > int.MaxValue)
        {
            reason = status < 0
                ? WicCom.Describe("reading the encoded stream length", status)
                : "The Windows encoded output does not fit a buffer writer span.";
            return false;
        }

        status = seek(stream, 0, SeekStart, null);
        if (status < 0)
        {
            reason = WicCom.Describe("rewinding the encoded stream", status);
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return ReadFile(stream, destination, (int)length, out reason, cancellationToken);
    }

    /// <summary>Sets size and exact native format, using the encoder's default property options.</summary>
    /// <param name="frame">The encoder's new frame.</param>
    /// <param name="options">The default encoder options associated with the frame.</param>
    /// <param name="pixelFormat">The native source format requested.</param>
    /// <param name="size">The final image dimensions.</param>
    /// <returns>The WIC status.</returns>
    private static int ConfigureFrame(void* frame, void* options, Guid pixelFormat, ImageSize size)
    {
        var status = ((delegate* unmanaged[Stdcall]<void*, void*, int>)NativeCom.Slot(frame, InitializeFrameSlot))(frame, options);
        if (status < 0)
        {
            return status;
        }

        status = ((delegate* unmanaged[Stdcall]<void*, uint, uint, int>)NativeCom.Slot(frame, SetSizeSlot))(frame, (uint)size.Width, (uint)size.Height);
        if (status < 0)
        {
            return status;
        }

        var chosen = pixelFormat;
        status = ((delegate* unmanaged[Stdcall]<void*, Guid*, int>)NativeCom.Slot(frame, SetPixelFormatSlot))(frame, &chosen);
        return status < 0 || chosen == pixelFormat ? status : UnsupportedPixelFormat;
    }

    /// <summary>Reads the file and advances the caller's writer only on success.</summary>
    /// <param name="stream">The completed IStream rewound to its start.</param>
    /// <param name="destination">The caller's writer.</param>
    /// <param name="length">The exact logical length in bytes.</param>
    /// <param name="reason">A native error or a short-read reason.</param>
    /// <param name="cancellationToken">Cancels before committing the output.</param>
    /// <returns>Whether the entire file was written.</returns>
    private static bool ReadFile(void* stream, IBufferWriter<byte> destination, int length, out string? reason, CancellationToken cancellationToken)
    {
        var output = destination.GetSpan(length);
        Unsafe.SkipInit(out uint actual);
        int status;
        fixed (byte* bytes = output)
        {
            status = ((delegate* unmanaged[Stdcall]<void*, byte*, uint, uint*, int>)NativeCom.Slot(stream, ReadSlot))(stream, bytes, (uint)length, &actual);
        }

        if (status < 0 || actual != (uint)length)
        {
            reason = status < 0
                ? WicCom.Describe("reading the encoded stream", status)
                : "Windows returned a truncated encoded stream.";
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        destination.Advance(length);
        reason = null;
        return true;
    }
}
