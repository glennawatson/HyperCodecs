// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Tests;

/// <summary>An <c>IWICBitmapSource</c> made in test code: it reports the size the test chose and refuses to say what its pixel format is, so a format converter cannot be set up on it.</summary>
internal sealed unsafe class FakeBitmapSource : IDisposable
{
    /// <summary>The methods of <c>IWICBitmapSource</c>.</summary>
    private const int SlotCount = 8;

    /// <summary>The <c>IWICBitmapSource::GetSize</c> slot.</summary>
    private const int GetSizeSlot = 3;

    /// <summary>The <c>IWICBitmapSource::GetPixelFormat</c> slot.</summary>
    private const int GetPixelFormatSlot = 4;

    /// <summary>The <c>E_FAIL</c> HRESULT.</summary>
    private const int Failed = unchecked((int)0x80004005);

    /// <summary>The COM object the code under test is given.</summary>
    private readonly FakeCom _com;

    /// <summary>Initializes a new instance of the <see cref="FakeBitmapSource"/> class.</summary>
    /// <param name="width">The width the source reports.</param>
    /// <param name="height">The height the source reports.</param>
    internal FakeBitmapSource(uint width, uint height)
    {
        Width = width;
        Height = height;
        _com = new(SlotCount);
        _com.SetSlot(GetSizeSlot, (delegate* unmanaged[Stdcall]<void*, uint*, uint*, int>)&GetSizeThunk);
        _com.SetSlot(GetPixelFormatSlot, (delegate* unmanaged[Stdcall]<void*, void*, int>)&GetPixelFormatThunk);
    }

    /// <summary>Gets the pointer a COM caller is given.</summary>
    internal void* Pointer => _com.PointerFor(this);

    /// <summary>Gets the width the source reports.</summary>
    internal uint Width { get; }

    /// <summary>Gets the height the source reports.</summary>
    internal uint Height { get; }

    /// <summary>Frees the object's memory.</summary>
    public void Dispose() => _com.Dispose();

    /// <summary>Reports the size.</summary>
    /// <param name="self">The object.</param>
    /// <param name="width">Receives the width.</param>
    /// <param name="height">Receives the height.</param>
    /// <returns>A success.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetSizeThunk(void* self, uint* width, uint* height)
    {
        var source = FakeCom.Owner<FakeBitmapSource>(self);
        *width = source.Width;
        *height = source.Height;
        return 0;
    }

    /// <summary>Refuses to say what the pixel format is.</summary>
    /// <param name="self">The object.</param>
    /// <param name="format">Receives nothing.</param>
    /// <returns>A failure.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetPixelFormatThunk(void* self, void* format)
    {
        _ = self;
        _ = format;
        return Failed;
    }
}
#endif
