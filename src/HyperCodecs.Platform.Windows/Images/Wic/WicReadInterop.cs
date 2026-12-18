// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using NativeCom = HyperCodecs.Platform.Video.MediaFoundation.Com;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Calls the input-side WIC COM interfaces defined in the Windows SDK's wincodec.h.</summary>
internal static unsafe class WicReadInterop
{
    /// <summary>What the backend attempts to get a stream over the input.</summary>
    private const string OpenStreamOperation = "opening the encoded input";

    /// <summary>What the backend attempts to get the first frame.</summary>
    private const string OpenFrameOperation = "opening the first frame";

    /// <summary>What the backend attempts to read the size of a frame.</summary>
    private const string SizeOperation = "reading the packed frame dimensions";

    /// <summary>What the backend attempts to copy the pixels.</summary>
    private const string CopyOperation = "copying straight RGBA pixels";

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
    /// <exception cref="IOException">Windows could not make the stream.</exception>
    internal static void OpenStream(byte* bytes, uint length, void** stream)
    {
        void* factory = null;
        try
        {
            WicCom.Create(FactoryClass, FactoryInterface, &factory, OpenStreamOperation);
            InitializeStream(factory, bytes, length, stream);
        }
        finally
        {
            NativeCom.Release(factory);
        }
    }

    /// <summary>Makes an IWICStream from a factory and points it at memory.</summary>
    /// <param name="factory">The IWICImagingFactory.</param>
    /// <param name="bytes">The encoded image address.</param>
    /// <param name="length">The exact number of accessible input bytes.</param>
    /// <param name="stream">Receives the reference, to be released by the caller.</param>
    /// <exception cref="IOException">Windows could not make the stream.</exception>
    internal static void InitializeStream(void* factory, byte* bytes, uint length, void** stream)
    {
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)NativeCom.Slot(factory, CreateStreamSlot))(factory, stream), OpenStreamOperation);
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, byte*, uint, int>)NativeCom.Slot(*stream, InitializeFromMemorySlot))(*stream, bytes, length), OpenStreamOperation);
    }

    /// <summary>Activates the exact codec class and acquires its first physical frame.</summary>
    /// <param name="classIdentifier">The built-in decoder class.</param>
    /// <param name="stream">The encoded image stream.</param>
    /// <param name="decoder">Receives the decoder reference. The caller releases it even if reading failed.</param>
    /// <param name="frame">Receives the first frame reference when available.</param>
    /// <exception cref="IOException">Windows could not open the frame.</exception>
    internal static void OpenFirstFrame(Guid classIdentifier, void* stream, void** decoder, void** frame)
    {
        WicCom.Create(classIdentifier, DecoderInterface, decoder, OpenFrameOperation);
        InitializeFirstFrame(*decoder, stream, frame);
    }

    /// <summary>Points a decoder at a stream and acquires its first physical frame.</summary>
    /// <param name="decoder">The IWICBitmapDecoder.</param>
    /// <param name="stream">The encoded image stream.</param>
    /// <param name="frame">Receives the first frame reference when available.</param>
    /// <exception cref="IOException">Windows could not open the frame.</exception>
    internal static void InitializeFirstFrame(void* decoder, void* stream, void** frame)
    {
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, void*, uint, int>)NativeCom.Slot(decoder, InitializeDecoderSlot))(decoder, stream, MetadataOnDemand), OpenFrameOperation);
        WicCom.Check(((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)NativeCom.Slot(decoder, GetFrameSlot))(decoder, 0, frame), OpenFrameOperation);
    }

    /// <summary>Reads IWICBitmapSource dimensions in pixels.</summary>
    /// <param name="frame">The source or decoded frame.</param>
    /// <param name="width">Receives the number of columns.</param>
    /// <param name="height">Receives the number of rows.</param>
    /// <exception cref="IOException">Windows could not read the dimensions.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GetSize(void* frame, out uint width, out uint height)
    {
        Unsafe.SkipInit(out width);
        Unsafe.SkipInit(out height);
        fixed (uint* columns = &width)
        {
            fixed (uint* rows = &height)
            {
                WicCom.Check(((delegate* unmanaged[Stdcall]<void*, uint*, uint*, int>)NativeCom.Slot(frame, GetSizeSlot))(frame, columns, rows), SizeOperation);
            }
        }
    }

    /// <summary>Converts the source through Microsoft's converter and copies the complete bitmap into the given span.</summary>
    /// <param name="frame">The decoded frame.</param>
    /// <param name="stride">The packed RGBA row width in bytes.</param>
    /// <param name="destination">Exactly the caller's writable frame extent.</param>
    /// <param name="cancellationToken">Cancels between initializing the converter and copying pixels.</param>
    /// <exception cref="IOException">Windows could not convert or copy the pixels.</exception>
    internal static void CopyRedGreenBlueAlpha(void* frame, uint stride, Span<byte> destination, CancellationToken cancellationToken)
    {
        void* converter = null;
        try
        {
            WicCom.Create(ConverterClass, ConverterInterface, &converter, CopyOperation);
            var format = WicFormats.RedGreenBlueAlpha;
            var initialize = (delegate* unmanaged[Stdcall]<void*, void*, Guid*, uint, void*, double, uint, int>)NativeCom.Slot(converter, InitializeConverterSlot);
            var converted = initialize(converter, frame, &format, NoDither, null, 0, CustomPalette);
            WicCom.Check(converted, CopyOperation);
            cancellationToken.ThrowIfCancellationRequested();
            fixed (byte* pixels = destination)
            {
                var copy = (delegate* unmanaged[Stdcall]<void*, void*, uint, uint, byte*, int>)NativeCom.Slot(converter, CopyPixelsSlot);
                WicCom.Check(copy(converter, null, stride, (uint)destination.Length, pixels), CopyOperation);
            }
        }
        finally
        {
            NativeCom.Release(converter);
        }
    }
}
