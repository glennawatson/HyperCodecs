// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Platform.Video.MediaFoundation;

/// <summary>One Media Foundation video decoder: a transform that takes coded pictures and gives NV12 pictures. It is used by one thread at a time.</summary>
[DebuggerDisplay("VideoTransform: {OutputWidth}x{OutputHeight}")]
internal sealed unsafe class VideoTransform : IDisposable
{
    /// <summary>The message that throws away the pictures the transform holds (<c>MFT_MESSAGE_COMMAND_FLUSH</c>).</summary>
    internal const int MessageFlush = 0;

    /// <summary>The message that makes the transform give every picture it holds (<c>MFT_MESSAGE_COMMAND_DRAIN</c>).</summary>
    internal const int MessageDrain = 1;

    /// <summary>The result a transform gives when it needs more input before it can give output.</summary>
    internal const int NeedMoreInput = unchecked((int)0xC00D6D72);

    /// <summary>The result a transform gives when its output type must be chosen again.</summary>
    internal const int StreamChange = unchecked((int)0xC00D6D61);

    /// <summary>The result a transform gives when it cannot take more input until output is read.</summary>
    internal const int NotAccepting = unchecked((int)0xC00D36B5);

    /// <summary>The version of Media Foundation the code was written for.</summary>
    private const uint MediaFoundationVersion = 0x0002_0070;

    /// <summary>The flags that list only software transforms in this process that work on the calling thread, best first: <c>SYNCMFT | LOCALMFT | SORTANDFILTER</c>.</summary>
    private const uint SynchronisationLocalSorted = 0x1 | 0x10 | 0x40;

    /// <summary>The multithreaded COM apartment.</summary>
    private const uint MultiThreaded = 0;

    /// <summary>The message that says pictures are about to be sent (<c>MFT_MESSAGE_NOTIFY_BEGIN_STREAMING</c>).</summary>
    private const int MessageBeginStreaming = 0x1000_0000;

    /// <summary>The message that says the first picture is about to be sent (<c>MFT_MESSAGE_NOTIFY_START_OF_STREAM</c>).</summary>
    private const int MessageStartOfStream = 0x1000_0003;

    /// <summary>The value of the interlace attribute for pictures that are not interlaced (<c>MFVideoInterlace_Progressive</c>).</summary>
    private const uint Progressive = 2;

    /// <summary>The <c>IMFActivate::ActivateObject</c> slot.</summary>
    private const int ActivateObjectSlot = 33;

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

    /// <summary>The number of bits a frame's width is shifted up in the 64 bit frame size attribute.</summary>
    private const int WidthShift = 32;

    /// <summary>The IMFTransform.</summary>
    private readonly ComHandle _transform;

    /// <summary>Whether Media Foundation was started for this transform.</summary>
    private bool _started;

    /// <summary>Initializes a new instance of the <see cref="VideoTransform"/> class.</summary>
    /// <param name="transform">The IMFTransform, whose reference the new object takes over.</param>
    private VideoTransform(ComHandle transform)
    {
        _transform = transform;
        _started = true;
    }

    /// <summary>Gets the width of the pictures the transform gives, which may be a little more than the display width.</summary>
    internal int OutputWidth { get; private set; }

    /// <summary>Gets the height of the pictures the transform gives, which may be a little more than the display height.</summary>
    internal int OutputHeight { get; private set; }

    /// <summary>Gets the distance between the starts of two rows of the pictures the transform gives, in bytes.</summary>
    internal int OutputStride { get; private set; }

    /// <summary>Gets the size of the memory the transform needs for a picture it gives, in bytes.</summary>
    internal int OutputSize { get; private set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _transform.Dispose();
        if (!_started)
        {
            return;
        }

        _ = NativeMethods.MediaFoundationShutdown();
        _started = false;
    }

    /// <summary>Finds a software decoder for a coding, gives it the coded picture size and asks for NV12 pictures.</summary>
    /// <param name="subtype">The coding, <c>MFVideoFormat_H264</c> or <c>MFVideoFormat_HEVC</c>.</param>
    /// <param name="width">The width of the pictures in pixels.</param>
    /// <param name="height">The height of the pictures in pixels.</param>
    /// <param name="failure">Receives why no transform was made, when none was.</param>
    /// <returns>The transform, or <see langword="null"/> when this computer has no decoder for the coding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static VideoTransform? Open(Guid subtype, int width, int height, out DecoderFailure failure) =>
        Open(subtype, width, height, MediaFoundationVersion, out failure);

    /// <summary>Starts the given version of Media Foundation, finds a software decoder for a coding, gives it the coded picture size and asks for NV12 pictures.</summary>
    /// <param name="subtype">The coding, <c>MFVideoFormat_H264</c> or <c>MFVideoFormat_HEVC</c>.</param>
    /// <param name="width">The width of the pictures in pixels.</param>
    /// <param name="height">The height of the pictures in pixels.</param>
    /// <param name="version">The version of Media Foundation to start.</param>
    /// <param name="failure">Receives why no transform was made, when none was.</param>
    /// <returns>The transform, or <see langword="null"/> when Media Foundation does not start or this computer has no decoder for the coding.</returns>
    internal static VideoTransform? Open(Guid subtype, int width, int height, uint version, out DecoderFailure failure)
    {
        _ = NativeMethods.ComInitializeExtended(0, MultiThreaded);
        var started = NativeMethods.MediaFoundationStartup(version, 0);
        if (started < 0)
        {
            failure = new("Media Foundation did not start", started);
            return null;
        }

        var transform = Activate(subtype, out failure);
        if (transform is null)
        {
            _ = NativeMethods.MediaFoundationShutdown();
            return null;
        }

        return Wrap(transform, subtype, width, height, out failure);
    }

    /// <summary>Gives a decoder the coded picture size and asks for NV12 pictures.</summary>
    /// <param name="transform">The IMFTransform, whose reference the new object takes over.</param>
    /// <param name="subtype">The coding.</param>
    /// <param name="width">The width of the pictures in pixels.</param>
    /// <param name="height">The height of the pictures in pixels.</param>
    /// <param name="failure">Receives why the decoder was refused, when it was.</param>
    /// <returns>The transform, or <see langword="null"/> when the decoder does not take the coding or give NV12.</returns>
    internal static VideoTransform? Wrap(ComHandle transform, Guid subtype, int width, int height, out DecoderFailure failure)
    {
        VideoTransform result = new(transform);
        if (result.Initialise(subtype, width, height, out failure))
        {
            return result;
        }

        result.Dispose();
        return null;
    }

    /// <summary>Makes the transform of the first activation object that can, and lets go of every activation object.</summary>
    /// <param name="activates">The activation objects.</param>
    /// <param name="count">The number of activation objects.</param>
    /// <param name="made">Receives the HRESULT of the last try to make a transform.</param>
    /// <returns>The transform, or null.</returns>
    internal static ComHandle? ActivateFirst(void** activates, uint count, out int made)
    {
        ComHandle? transform = null;
        made = 0;
        for (uint index = 0; index < count; index++)
        {
            transform ??= ActivateTransform(activates[index], out made);
            Com.Release(activates[index]);
        }

        return transform;
    }

    /// <summary>Sends a control message to the transform.</summary>
    /// <param name="message">The message, one of the <c>MFT_MESSAGE_TYPE</c> values.</param>
    internal void Message(int message) =>
        _ = ((delegate* unmanaged[Stdcall]<void*, int, nuint, int>)Com.Slot(_transform.Pointer, ProcessMessageSlot))(_transform.Pointer, message, 0);

    /// <summary>Gives the transform a coded picture.</summary>
    /// <param name="sample">The sample holding the picture.</param>
    /// <returns>An HRESULT.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Input(void* sample) =>
        ((delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)Com.Slot(_transform.Pointer, ProcessInputSlot))(_transform.Pointer, 0, sample, 0);

    /// <summary>Asks the transform for a decoded picture.</summary>
    /// <param name="buffer">Where the picture goes.</param>
    /// <returns>An HRESULT.</returns>
    internal int Output(ref OutputDataBuffer buffer)
    {
        uint status;
        fixed (OutputDataBuffer* pointer = &buffer)
        {
            return ((delegate* unmanaged[Stdcall]<void*, uint, uint, OutputDataBuffer*, uint*, int>)Com.Slot(_transform.Pointer, ProcessOutputSlot))(_transform.Pointer, 0, 1, pointer, &status);
        }
    }

    /// <summary>Chooses the NV12 output type again, after the transform says the stream changed, and reads the new geometry.</summary>
    /// <returns><see langword="true"/> when an NV12 output type was set.</returns>
    internal bool ChooseOutput()
    {
        uint index = 0;
        while (true)
        {
            void* type;
            if (((delegate* unmanaged[Stdcall]<void*, uint, uint, void**, int>)Com.Slot(_transform.Pointer, GetOutputAvailableTypeSlot))(_transform.Pointer, 0, index, &type) < 0)
            {
                return false;
            }

            var isNv12 = Com.TryGetGuid(type, MediaFoundationIdentifiers.SubtypeKey, out var subtype) && subtype == MediaFoundationIdentifiers.Nv12Subtype;
            var set = isNv12 && ((delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)Com.Slot(_transform.Pointer, SetOutputTypeSlot))(_transform.Pointer, 0, type, 0) >= 0;
            Com.Release(type);
            if (set)
            {
                return ReadOutputGeometry();
            }

            index++;
        }
    }

    /// <summary>Lists the software decoders for a coding. A failed listing leaves the list empty.</summary>
    /// <param name="input">The coding to decode.</param>
    /// <param name="activates">Receives the activation objects, or null.</param>
    /// <param name="count">Receives the number of activation objects.</param>
    /// <returns>An HRESULT.</returns>
    private static int List(RegisterTypeInfo* input, out void** activates, out uint count)
    {
        void** listed = null;
        uint listedCount = 0;
        var result = NativeMethods.MediaFoundationTransformEnumerateExtended(MediaFoundationIdentifiers.VideoDecoderCategory, SynchronisationLocalSorted, input, null, &listed, &listedCount);
        activates = listed;
        count = listedCount;
        return result;
    }

    /// <summary>Makes the best decoder for a coding.</summary>
    /// <param name="subtype">The coding.</param>
    /// <param name="failure">Receives why no transform was made, when none was.</param>
    /// <returns>The transform, or null.</returns>
    private static ComHandle? Activate(Guid subtype, out DecoderFailure failure)
    {
        var input = new RegisterTypeInfo(MediaFoundationIdentifiers.VideoType, subtype);
        var listed = List(&input, out var activates, out var count);
        if (activates is null || count == 0)
        {
            failure = new("Windows lists no software decoder for the coding", listed);
            return null;
        }

        var transform = ActivateFirst(activates, count, out var made);
        NativeMethods.ComTaskMemoryFree(activates);
        failure = new("A listed decoder could not be started", made);
        return transform;
    }

    /// <summary>Makes the transform an activation object stands for.</summary>
    /// <param name="activate">The activation object.</param>
    /// <param name="result">Receives the HRESULT of making it.</param>
    /// <returns>The transform, or null.</returns>
    private static ComHandle? ActivateTransform(void* activate, out int result)
    {
        var interfaceIdentifier = MediaFoundationIdentifiers.TransformInterface;
        void* made;
        result = ((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Com.Slot(activate, ActivateObjectSlot))(activate, &interfaceIdentifier, &made);
        return result >= 0 ? new ComHandle(made) : null;
    }

    /// <summary>Throws when a Media Foundation call failed.</summary>
    /// <param name="result">The HRESULT of the call.</param>
    /// <exception cref="InvalidDataException">The result is a failure.</exception>
    private static void Check(int result)
    {
        if (result < 0)
        {
            throw new InvalidDataException($"Media Foundation refused a call (0x{result:X8}).") { HResult = result };
        }
    }

    /// <summary>Sets up the decoder.</summary>
    /// <param name="subtype">The coding.</param>
    /// <param name="width">The width of the pictures.</param>
    /// <param name="height">The height of the pictures.</param>
    /// <param name="failure">Receives why setting up failed, when it did.</param>
    /// <returns><see langword="true"/> when the decoder takes the coding and gives NV12.</returns>
    private bool Initialise(Guid subtype, int width, int height, out DecoderFailure failure)
    {
        try
        {
            SetInput(subtype, width, height);
        }
        catch (InvalidDataException exception)
        {
            failure = new("The decoder did not accept the picture type", exception.HResult);
            return false;
        }

        if (!ChooseOutput())
        {
            failure = new("The decoder offers no NV12 output", 0);
            return false;
        }

        Message(MessageBeginStreaming);
        Message(MessageStartOfStream);
        failure = default;
        return true;
    }

    /// <summary>Tells the decoder what it will be given.</summary>
    /// <param name="subtype">The coding.</param>
    /// <param name="width">The width of the pictures.</param>
    /// <param name="height">The height of the pictures.</param>
    /// <exception cref="InvalidDataException">The decoder did not accept the type.</exception>
    private void SetInput(Guid subtype, int width, int height)
    {
        void* type;
        Check(NativeMethods.MediaFoundationCreateMediaType(&type));
        using ComHandle typeHandle = new(type);
        Check(Com.SetGuid(type, MediaFoundationIdentifiers.MajorTypeKey, MediaFoundationIdentifiers.VideoType));
        Check(Com.SetGuid(type, MediaFoundationIdentifiers.SubtypeKey, subtype));
        Check(Com.SetUInt64(type, MediaFoundationIdentifiers.FrameSizeKey, ((ulong)(uint)width << WidthShift) | (uint)height));
        Check(Com.SetUInt32(type, MediaFoundationIdentifiers.InterlaceModeKey, Progressive));
        Check(((delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)Com.Slot(_transform.Pointer, SetInputTypeSlot))(_transform.Pointer, 0, type, 0));
    }

    /// <summary>Reads the size, row distance and memory size of the pictures the decoder gives.</summary>
    /// <returns><see langword="true"/> when the output type could be read.</returns>
    private bool ReadOutputGeometry()
    {
        void* type;
        if (((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)Com.Slot(_transform.Pointer, GetOutputCurrentTypeSlot))(_transform.Pointer, 0, &type) < 0)
        {
            return false;
        }

        var hasSize = Com.TryGetUInt64(type, MediaFoundationIdentifiers.FrameSizeKey, out var packed);
        OutputWidth = (int)(packed >> WidthShift);
        OutputHeight = (int)(packed & uint.MaxValue);
        OutputStride = Com.TryGetUInt32(type, MediaFoundationIdentifiers.DefaultStrideKey, out var stride) && (int)stride > 0 ? (int)stride : OutputWidth;
        Com.Release(type);
        OutputStreamInfo info;
        var read = ((delegate* unmanaged[Stdcall]<void*, uint, OutputStreamInfo*, int>)Com.Slot(_transform.Pointer, GetOutputStreamInfoSlot))(_transform.Pointer, 0, &info) >= 0;
        OutputSize = read ? (int)info.Size : 0;
        return hasSize && read && OutputWidth > 0 && OutputHeight > 0;
    }
}
