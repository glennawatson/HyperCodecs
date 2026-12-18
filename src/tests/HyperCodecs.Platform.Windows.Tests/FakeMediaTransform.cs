// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Platform.Video.MediaFoundation;
using NativeCom = HyperCodecs.Platform.Video.MediaFoundation.Com;

namespace HyperCodecs.Tests;

/// <summary>An <c>IMFTransform</c> made in test code, whose answers the tests choose, so every way a decoder can answer is reached on any Windows or Wine machine.</summary>
internal sealed unsafe class FakeMediaTransform : IDisposable
{
    /// <summary>The words in the object's memory: the table and the handle.</summary>
    private const int HeaderWords = 2;

    /// <summary>The methods of <c>IMFTransform</c>.</summary>
    private const int SlotCount = 26;

    /// <summary>The <c>IUnknown::Release</c> slot.</summary>
    private const int ReleaseSlot = 2;

    /// <summary>The <c>IMFTransform::GetOutputStreamInfo</c> slot.</summary>
    private const int GetOutputStreamInfoSlot = 7;

    /// <summary>The <c>IMFTransform::GetOutputAvailableType</c> slot.</summary>
    private const int GetOutputAvailableTypeSlot = 14;

    /// <summary>The <c>IMFTransform::SetInputType</c> slot.</summary>
    private const int SetInputTypeSlot = 15;

    /// <summary>The <c>IMFTransform::SetOutputType</c> slot.</summary>
    private const int SetOutputTypeSlot = 16;

    /// <summary>The <c>IMFTransform::GetOutputCurrentType</c> slot.</summary>
    private const int GetOutputCurrentTypeSlot = 18;

    /// <summary>The <c>IMFTransform::ProcessMessage</c> slot.</summary>
    private const int ProcessMessageSlot = 23;

    /// <summary>The <c>IMFTransform::ProcessInput</c> slot.</summary>
    private const int ProcessInputSlot = 24;

    /// <summary>The <c>IMFTransform::ProcessOutput</c> slot.</summary>
    private const int ProcessOutputSlot = 25;

    /// <summary>The <c>IMFSample::RemoveAllBuffers</c> slot.</summary>
    private const int RemoveAllBuffersSlot = 44;

    /// <summary>The HRESULT that says a transform has no more types to offer.</summary>
    private const int NoMoreTypes = unchecked((int)0xC00D36B9);

    /// <summary>The number of bits a frame's width is shifted up in the 64 bit frame size attribute.</summary>
    private const int WidthShift = 32;

    /// <summary>The pointer to the table of function pointers.</summary>
    private readonly nint _table;

    /// <summary>The memory the COM caller is given a pointer to.</summary>
    private readonly nint _memory;

    /// <summary>The handle that lets the functions find this object again.</summary>
    private readonly GCHandle _handle;

    /// <summary>Set to 1 once the memory has been freed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="FakeMediaTransform"/> class.</summary>
    internal FakeMediaTransform()
    {
        _handle = GCHandle.Alloc(this);
        _table = (nint)NativeMemory.AllocZeroed((nuint)(SlotCount * sizeof(nint)));
        _memory = (nint)NativeMemory.Alloc((nuint)(HeaderWords * sizeof(nint)));
        ((nint*)_memory)[0] = _table;
        ((nint*)_memory)[1] = GCHandle.ToIntPtr(_handle);
        SetSlot(ReleaseSlot, (delegate* unmanaged[Stdcall]<void*, uint>)&ReleaseThunk);
        SetSlot(GetOutputStreamInfoSlot, (delegate* unmanaged[Stdcall]<void*, uint, OutputStreamInfo*, int>)&GetOutputStreamInfoThunk);
        SetSlot(GetOutputAvailableTypeSlot, (delegate* unmanaged[Stdcall]<void*, uint, uint, void**, int>)&GetOutputAvailableTypeThunk);
        SetSlot(SetInputTypeSlot, (delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)&SetInputTypeThunk);
        SetSlot(SetOutputTypeSlot, (delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)&SetOutputTypeThunk);
        SetSlot(GetOutputCurrentTypeSlot, (delegate* unmanaged[Stdcall]<void*, uint, void**, int>)&GetOutputCurrentTypeThunk);
        SetSlot(ProcessMessageSlot, (delegate* unmanaged[Stdcall]<void*, int, nuint, int>)&ProcessMessageThunk);
        SetSlot(ProcessInputSlot, (delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)&ProcessInputThunk);
        SetSlot(ProcessOutputSlot, (delegate* unmanaged[Stdcall]<void*, uint, uint, OutputDataBuffer*, uint*, int>)&ProcessOutputThunk);
    }

    /// <summary>Gets the pointer a COM caller is given.</summary>
    internal void* Pointer => (void*)_memory;

    /// <summary>Gets or sets the HRESULT <c>SetInputType</c> gives.</summary>
    internal int InputTypeResult { get; set; }

    /// <summary>Gets the subtypes of the output types the transform offers, in order; an empty one is a type with no subtype.</summary>
    internal List<Guid> OutputSubtypes { get; } = [];

    /// <summary>Gets or sets the HRESULT <c>SetOutputType</c> gives.</summary>
    internal int SetOutputTypeResult { get; set; }

    /// <summary>Gets or sets the HRESULT <c>GetOutputCurrentType</c> gives.</summary>
    internal int CurrentTypeResult { get; set; }

    /// <summary>Gets or sets a value indicating whether the current output type holds a frame size.</summary>
    internal bool CurrentHasSize { get; set; } = true;

    /// <summary>Gets or sets the width of the current output type.</summary>
    internal int CurrentWidth { get; set; }

    /// <summary>Gets or sets the height of the current output type.</summary>
    internal int CurrentHeight { get; set; }

    /// <summary>Gets or sets the stride of the current output type, or 0 to leave it out; a negative stride is stored as the unsigned value a bottom-up image has.</summary>
    internal int CurrentStride { get; set; }

    /// <summary>Gets or sets the HRESULT <c>GetOutputStreamInfo</c> gives.</summary>
    internal int StreamInfoResult { get; set; }

    /// <summary>Gets or sets the memory size <c>GetOutputStreamInfo</c> reports.</summary>
    internal uint StreamInfoSize { get; set; }

    /// <summary>Gets the HRESULTs <c>ProcessInput</c> gives, in order; a call with none left succeeds.</summary>
    internal Queue<int> InputResults { get; } = [];

    /// <summary>Gets the answers <c>ProcessOutput</c> gives, in order; a call with none left says it needs more input.</summary>
    internal Queue<FakeOutputStep> OutputSteps { get; } = [];

    /// <summary>Gets the messages the transform was sent.</summary>
    internal List<int> Messages { get; } = [];

    /// <summary>Gets the number of coded pictures the transform was given.</summary>
    internal int InputCount { get; private set; }

    /// <summary>Gets the number of times the transform was released.</summary>
    internal int ReleaseCount { get; private set; }

    /// <summary>Gets a value indicating whether every output request asked for the first stream, with a sample and no status flags.</summary>
    internal bool OutputRequestsWereWellFormed { get; private set; } = true;

    /// <summary>Frees the object's memory.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // The memory stays for the life of the process: a handle that a test did not dispose is released by its finalizer later, and that call must find a live object.
    }

    /// <summary>Finds the object a function was called on.</summary>
    /// <param name="self">The pointer the COM caller used.</param>
    /// <returns>The object.</returns>
    private static FakeMediaTransform From(void* self) => (FakeMediaTransform)RequiredState.Value(GCHandle.FromIntPtr(((nint*)self)[1]).Target);

    /// <summary>Counts a release.</summary>
    /// <param name="self">The object.</param>
    /// <returns>The remaining references, which is always 0.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint ReleaseThunk(void* self)
    {
        From(self).ReleaseCount++;
        return 0;
    }

    /// <summary>Gives the stream information.</summary>
    /// <param name="self">The object.</param>
    /// <param name="stream">The stream, which is ignored.</param>
    /// <param name="information">Receives the information.</param>
    /// <returns>An HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetOutputStreamInfoThunk(void* self, uint stream, OutputStreamInfo* information)
    {
        _ = stream;
        var transform = From(self);
        *information = new(0, transform.StreamInfoSize, 0);
        return transform.StreamInfoResult;
    }

    /// <summary>Offers an output type.</summary>
    /// <param name="self">The object.</param>
    /// <param name="stream">The stream, which is ignored.</param>
    /// <param name="index">The place of the type in the list.</param>
    /// <param name="type">Receives the media type.</param>
    /// <returns>An HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetOutputAvailableTypeThunk(void* self, uint stream, uint index, void** type)
    {
        _ = stream;
        var transform = From(self);
        if (index >= transform.OutputSubtypes.Count)
        {
            return NoMoreTypes;
        }

        var created = NativeMethods.MediaFoundationCreateMediaType(type);
        var subtype = transform.OutputSubtypes[(int)index];

        // An empty subtype stands for an output type that does not say what it holds.
        return created < 0 || subtype == Guid.Empty ? created : NativeCom.SetGuid(*type, MediaFoundationIdentifiers.SubtypeKey, subtype);
    }

    /// <summary>Takes an input type.</summary>
    /// <param name="self">The object.</param>
    /// <param name="stream">The stream, which is ignored.</param>
    /// <param name="type">The type, which is ignored.</param>
    /// <param name="flags">The flags, which are ignored.</param>
    /// <returns>An HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int SetInputTypeThunk(void* self, uint stream, void* type, uint flags)
    {
        _ = stream;
        _ = type;
        _ = flags;
        return From(self).InputTypeResult;
    }

    /// <summary>Takes an output type.</summary>
    /// <param name="self">The object.</param>
    /// <param name="stream">The stream, which is ignored.</param>
    /// <param name="type">The type, which is ignored.</param>
    /// <param name="flags">The flags, which are ignored.</param>
    /// <returns>An HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int SetOutputTypeThunk(void* self, uint stream, void* type, uint flags)
    {
        _ = stream;
        _ = type;
        _ = flags;
        return From(self).SetOutputTypeResult;
    }

    /// <summary>Gives the current output type, with the size and stride the test chose.</summary>
    /// <param name="self">The object.</param>
    /// <param name="stream">The stream, which is ignored.</param>
    /// <param name="type">Receives the media type.</param>
    /// <returns>An HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetOutputCurrentTypeThunk(void* self, uint stream, void** type)
    {
        _ = stream;
        var transform = From(self);
        if (transform.CurrentTypeResult < 0)
        {
            return transform.CurrentTypeResult;
        }

        var created = NativeMethods.MediaFoundationCreateMediaType(type);
        if (created < 0)
        {
            return created;
        }

        if (transform.CurrentHasSize)
        {
            _ = NativeCom.SetUInt64(*type, MediaFoundationIdentifiers.FrameSizeKey, ((ulong)(uint)transform.CurrentWidth << WidthShift) | (uint)transform.CurrentHeight);
        }

        if (transform.CurrentStride != 0)
        {
            _ = NativeCom.SetUInt32(*type, MediaFoundationIdentifiers.DefaultStrideKey, unchecked((uint)transform.CurrentStride));
        }

        return 0;
    }

    /// <summary>Takes a message.</summary>
    /// <param name="self">The object.</param>
    /// <param name="message">The message.</param>
    /// <param name="parameter">The parameter, which is ignored.</param>
    /// <returns>An HRESULT, which is always a success.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int ProcessMessageThunk(void* self, int message, nuint parameter)
    {
        _ = parameter;
        From(self).Messages.Add(message);
        return 0;
    }

    /// <summary>Takes a coded picture.</summary>
    /// <param name="self">The object.</param>
    /// <param name="stream">The stream, which is ignored.</param>
    /// <param name="sample">The sample, which is ignored.</param>
    /// <param name="flags">The flags, which are ignored.</param>
    /// <returns>An HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int ProcessInputThunk(void* self, uint stream, void* sample, uint flags)
    {
        _ = stream;
        _ = sample;
        _ = flags;
        var transform = From(self);
        transform.InputCount++;
        return transform.InputResults.TryDequeue(out var result) ? result : 0;
    }

    /// <summary>Gives a picture, or the answer the test queued.</summary>
    /// <param name="self">The object.</param>
    /// <param name="flags">The flags, which are ignored.</param>
    /// <param name="count">The number of output buffers, which must be 1.</param>
    /// <param name="buffers">The output buffers.</param>
    /// <param name="status">Receives the status, which is left as it was.</param>
    /// <returns>An HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int ProcessOutputThunk(void* self, uint flags, uint count, OutputDataBuffer* buffers, uint* status)
    {
        _ = flags;
        _ = status;
        var transform = From(self);
        transform.OutputRequestsWereWellFormed &= count == 1 && buffers->StreamIdentifier == 0 && buffers->HasSample && buffers->Status == 0;
        if (!transform.OutputSteps.TryDequeue(out var step))
        {
            return VideoTransform.NeedMoreInput;
        }

        if (step.StripBuffers)
        {
            RemoveBuffers(buffers->Sample);
        }
        else if (step.Result >= 0)
        {
            Fill(buffers->Sample, step);
        }

        return step.Result;
    }

    /// <summary>Takes every buffer out of a sample (<c>IMFSample::RemoveAllBuffers</c>).</summary>
    /// <param name="sample">The sample.</param>
    private static void RemoveBuffers(void* sample) =>
        _ = ((delegate* unmanaged[Stdcall]<void*, int>)NativeCom.Slot(sample, RemoveAllBuffersSlot))(sample);

    /// <summary>Puts a picture in the sample the decoder supplied.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="step">The step that holds the picture and its time.</param>
    private static void Fill(void* sample, FakeOutputStep step)
    {
        void* buffer;
        _ = NativeCom.ConvertToContiguous(sample, &buffer);
        byte* data;
        uint length;
        _ = NativeCom.LockBuffer(buffer, &data, &length);
        step.Picture.CopyTo(new Span<byte>(data, step.Picture.Length));
        NativeCom.UnlockBuffer(buffer);
        NativeCom.SetLength(buffer, (uint)step.Picture.Length);
        NativeCom.Release(buffer);
        NativeCom.SetTimes(sample, step.Time, 0);
    }

    /// <summary>Puts a function in a slot of the table.</summary>
    /// <param name="slot">The place of the method in its interface.</param>
    /// <param name="function">The function, which must use the stdcall convention.</param>
    private void SetSlot(int slot, void* function) => ((nint*)_table)[slot] = (nint)function;
}
#endif
