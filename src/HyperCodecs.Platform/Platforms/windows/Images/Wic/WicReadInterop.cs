// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using NativeCom = HyperCodecs.Platform.Video.MediaFoundation.Com;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Calls the input-side WIC COM interfaces defined in the Windows SDK's wincodec.h.</summary>
internal static unsafe class WicReadInterop
{
    /// <summary>The IWICImagingFactory::CreateStream slot.</summary>
    private const int CreateStreamSlot = 14;

    /// <summary>The IWICStream::InitializeFromMemory slot after IStream and the first two WIC initializers.</summary>
    private const int InitializeFromMemorySlot = 16;

    /// <summary>The IWICBitmapDecoder::Initialize slot.</summary>
    private const int InitializeDecoderSlot = 4;

    /// <summary>The IWICBitmapDecoder::GetFrame slot.</summary>
    private const int GetFrameSlot = 13;

    /// <summary>The IWICBitmapSource::GetSize slot, inherited by frame and converter objects.</summary>
    private const int GetSizeSlot = 3;

    /// <summary>The IWICBitmapSource::CopyPixels slot.</summary>
    private const int CopyPixelsSlot = 7;

    /// <summary>The IWICFormatConverter::Initialize slot immediately after IWICBitmapSource.</summary>
    private const int InitializeConverterSlot = 8;

    /// <summary>WICDecodeMetadataCacheOnDemand avoids reading unrelated metadata for a dimension probe.</summary>
    private const uint MetadataOnDemand = 0;

    /// <summary>WICBitmapDitherTypeNone, for direct conversion to straight RGBA.</summary>
    private const uint NoDither = 0;

    /// <summary>WICBitmapPaletteTypeCustom, unused because the output is not indexed.</summary>
    private const uint CustomPalette = 0;

    /// <summary>The factory that creates a WIC stream without loading a codec.</summary>
    private static readonly Guid FactoryClass = new("cacaf262-9370-4615-a13b-9f5539da4c0a");

    /// <summary>The IWICImagingFactory interface identifier.</summary>
    private static readonly Guid FactoryInterface = new("ec5ec8a9-c395-4314-9c77-54d7a935ff70");

    /// <summary>The IWICBitmapDecoder interface identifier.</summary>
    private static readonly Guid DecoderInterface = new("9edde9e7-8dee-47ea-99df-e6faf2ed44bf");

    /// <summary>The Microsoft default pixel converter class.</summary>
    private static readonly Guid ConverterClass = new("1a3f11dc-b514-4b17-8c5f-2154513852f1");

    /// <summary>The IWICFormatConverter interface identifier.</summary>
    private static readonly Guid ConverterInterface = new("00000301-a8f2-4877-ba0a-fd2b6645fb94");

    /// <summary>Creates an IWICStream over memory that remains pinned for the stream's lifetime.</summary>
    /// <param name="bytes">The encoded image address.</param>
    /// <param name="length">The exact number of accessible input bytes.</param>
    /// <param name="stream">Receives the reference, to be released by the caller.</param>
    /// <returns>The WIC or COM status.</returns>
    internal static int OpenStream(byte* bytes, uint length, void** stream)
    {
        void* factory = null;
        try
        {
            var status = WicCom.Create(FactoryClass, FactoryInterface, &factory);
            if (status < 0)
            {
                return status;
            }

            status = ((delegate* unmanaged[Stdcall]<void*, void**, int>)NativeCom.Slot(factory, CreateStreamSlot))(factory, stream);
            return status < 0
                ? status
                : ((delegate* unmanaged[Stdcall]<void*, byte*, uint, int>)NativeCom.Slot(*stream, InitializeFromMemorySlot))(*stream, bytes, length);
        }
        finally
        {
            NativeCom.Release(factory);
        }
    }

    /// <summary>Activates the exact codec class and acquires its first physical frame.</summary>
    /// <param name="classId">The built-in decoder class.</param>
    /// <param name="stream">The encoded image stream.</param>
    /// <param name="decoder">Receives the decoder reference. The caller releases it even if reading failed.</param>
    /// <param name="frame">Receives the first frame reference when available.</param>
    /// <returns>The WIC or COM status.</returns>
    internal static int OpenFirstFrame(Guid classId, void* stream, void** decoder, void** frame)
    {
        var status = WicCom.Create(classId, DecoderInterface, decoder);
        if (status < 0)
        {
            return status;
        }

        status = ((delegate* unmanaged[Stdcall]<void*, void*, uint, int>)NativeCom.Slot(*decoder, InitializeDecoderSlot))(*decoder, stream, MetadataOnDemand);
        return status < 0
            ? status
            : ((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)NativeCom.Slot(*decoder, GetFrameSlot))(*decoder, 0, frame);
    }

    /// <summary>Reads IWICBitmapSource dimensions in pixels.</summary>
    /// <param name="frame">The source or decoded frame.</param>
    /// <param name="width">Receives the number of columns.</param>
    /// <param name="height">Receives the number of rows.</param>
    /// <returns>The WIC status.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetSize(void* frame, out uint width, out uint height)
    {
        Unsafe.SkipInit(out width);
        Unsafe.SkipInit(out height);
        fixed (uint* columns = &width)
        {
            fixed (uint* rows = &height)
            {
                return ((delegate* unmanaged[Stdcall]<void*, uint*, uint*, int>)NativeCom.Slot(frame, GetSizeSlot))(frame, columns, rows);
            }
        }
    }

    /// <summary>Converts the source through Microsoft's converter and copies the complete bitmap into the given span.</summary>
    /// <param name="frame">The decoded frame.</param>
    /// <param name="stride">The packed RGBA row width in bytes.</param>
    /// <param name="destination">Exactly the caller's writable frame extent.</param>
    /// <param name="cancellationToken">Cancels between initializing the converter and copying pixels.</param>
    /// <returns>The WIC or COM status.</returns>
    internal static int CopyRgba(void* frame, uint stride, Span<byte> destination, CancellationToken cancellationToken)
    {
        void* converter = null;
        try
        {
            var status = WicCom.Create(ConverterClass, ConverterInterface, &converter);
            if (status < 0)
            {
                return status;
            }

            var format = WicFormats.Rgba;
            var initialize = (delegate* unmanaged[Stdcall]<void*, void*, Guid*, uint, void*, double, uint, int>)NativeCom.Slot(converter, InitializeConverterSlot);
            status = initialize(converter, frame, &format, NoDither, null, 0, CustomPalette);
            if (status < 0)
            {
                return status;
            }

            cancellationToken.ThrowIfCancellationRequested();
            fixed (byte* pixels = destination)
            {
                return ((delegate* unmanaged[Stdcall]<void*, void*, uint, uint, byte*, int>)NativeCom.Slot(converter, CopyPixelsSlot))(converter, null, stride, (uint)destination.Length, pixels);
            }
        }
        finally
        {
            NativeCom.Release(converter);
        }
    }
}
