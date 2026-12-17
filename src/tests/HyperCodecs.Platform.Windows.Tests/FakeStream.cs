// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Tests;

/// <summary>An <c>IStream</c> made in test code that reports the length the test chose and gives the answers the test chose when it is read.</summary>
internal sealed unsafe class FakeStream : IDisposable
{
    /// <summary>The methods of <c>IStream</c> up to <c>Seek</c>.</summary>
    private const int SlotCount = 6;

    /// <summary>The <c>ISequentialStream::Read</c> slot.</summary>
    private const int ReadSlot = 3;

    /// <summary>The <c>IStream::Seek</c> slot.</summary>
    private const int SeekSlot = 5;

    /// <summary>The <c>STREAM_SEEK_END</c> origin.</summary>
    private const uint SeekEnd = 2;

    /// <summary>The COM object the code under test is given.</summary>
    private readonly FakeCom _com;

    /// <summary>Initializes a new instance of the <see cref="FakeStream"/> class.</summary>
    internal FakeStream()
    {
        _com = new(SlotCount);
        _com.SetSlot(ReadSlot, (delegate* unmanaged[Stdcall]<void*, byte*, uint, uint*, int>)&ReadThunk);
        _com.SetSlot(SeekSlot, (delegate* unmanaged[Stdcall]<void*, long, uint, ulong*, int>)&SeekThunk);
    }

    /// <summary>Gets the pointer a COM caller is given.</summary>
    internal void* Pointer => _com.PointerFor(this);

    /// <summary>Gets or sets the length the stream reports when it is asked for its end.</summary>
    internal ulong Length { get; set; }

    /// <summary>Gets or sets the HRESULT a seek to the end gives.</summary>
    internal int SeekEndResult { get; set; }

    /// <summary>Gets or sets the HRESULT a seek to the start gives.</summary>
    internal int SeekStartResult { get; set; }

    /// <summary>Gets or sets the HRESULT a read gives.</summary>
    internal int ReadResult { get; set; }

    /// <summary>Gets or sets the number of bytes a read says it gave.</summary>
    internal uint BytesRead { get; set; }

    /// <summary>Frees the object's memory.</summary>
    public void Dispose() => _com.Dispose();

    /// <summary>Gives the answer the test chose.</summary>
    /// <param name="self">The object.</param>
    /// <param name="buffer">The bytes to fill, which are left as they were.</param>
    /// <param name="count">The number of bytes asked for, which is ignored.</param>
    /// <param name="read">Receives the number of bytes the test chose.</param>
    /// <returns>The HRESULT the test chose.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int ReadThunk(void* self, byte* buffer, uint count, uint* read)
    {
        _ = buffer;
        _ = count;
        var stream = FakeCom.Owner<FakeStream>(self);
        *read = stream.BytesRead;
        return stream.ReadResult;
    }

    /// <summary>Gives the answer the test chose.</summary>
    /// <param name="self">The object.</param>
    /// <param name="distance">The distance to move, which is ignored.</param>
    /// <param name="origin">Where the distance is measured from.</param>
    /// <param name="position">Receives the length for a seek to the end, or is null.</param>
    /// <returns>The HRESULT the test chose.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int SeekThunk(void* self, long distance, uint origin, ulong* position)
    {
        _ = distance;
        var stream = FakeCom.Owner<FakeStream>(self);
        if (origin != SeekEnd)
        {
            return stream.SeekStartResult;
        }

        *position = stream.Length;
        return stream.SeekEndResult;
    }
}
#endif
