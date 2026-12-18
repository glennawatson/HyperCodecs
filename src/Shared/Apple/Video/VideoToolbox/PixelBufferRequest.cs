// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Platform.Video.VideoToolbox;

/// <summary>Builds the CoreFoundation dictionary that asks VideoToolbox for pictures in the NV12 layout, with a luma plane and one plane of interleaved colour.</summary>
internal static unsafe class PixelBufferRequest
{
    /// <summary>The four character code <c>420v</c>: NV12 with video range samples (<c>kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange</c>).</summary>
    internal const uint VideoRangeNv12 = 0x3432_3076;

    /// <summary>The four character code <c>420f</c>: NV12 with full range samples (<c>kCVPixelFormatType_420YpCbCr8BiPlanarFullRange</c>).</summary>
    internal const uint FullRangeNv12 = 0x3432_3066;

    /// <summary>The kind of number that is a 32 bit signed integer (<c>kCFNumberSInt32Type</c>).</summary>
    private const int SignedInt32 = 3;

    /// <summary>The number of pairs in the dictionary.</summary>
    private const int PairCount = 1;

    /// <summary>The name of the exported key that names the pixel layout.</summary>
    private const string PixelFormatKeyName = "kCVPixelBufferPixelFormatTypeKey";

    /// <summary>The name of the exported table that tells dictionaries how to treat keys.</summary>
    private const string KeyCallbacksName = "kCFTypeDictionaryKeyCallBacks";

    /// <summary>The name of the exported table that tells dictionaries how to treat values.</summary>
    private const string ValueCallbacksName = "kCFTypeDictionaryValueCallBacks";

    /// <summary>Makes the request.</summary>
    /// <returns>The dictionary.</returns>
    internal static CoreFoundationHandle Create()
    {
        var format = stackalloc int[1];
        format[0] = (int)VideoRangeNv12;

        // A 32 bit number is a tagged pointer on Apple's 64 bit systems, so making it cannot fail.
        using CoreFoundationHandle number = new(NativeMethods.CoreFoundationNumberCreate(null, SignedInt32, format));
        var keys = stackalloc void*[PairCount];
        keys[0] = (void*)AppleSymbols.Value(NativeMethods.CoreVideo, PixelFormatKeyName);
        var values = stackalloc void*[PairCount];
        values[0] = number.Pointer;
        return new(NativeMethods.CoreFoundationDictionaryCreate(
            null,
            keys,
            values,
            PairCount,
            (void*)AppleSymbols.Address(NativeMethods.CoreFoundation, KeyCallbacksName),
            (void*)AppleSymbols.Address(NativeMethods.CoreFoundation, ValueCallbacksName)));
    }
}
