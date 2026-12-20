// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Layout of the NDK AMediaCodecBufferInfo structure.</summary>
/// <param name="Offset">Offset into the buffer.</param>
/// <param name="Size">Number of picture bytes.</param>
/// <param name="Time">Presentation time in microseconds.</param>
/// <param name="Flags">Buffer flags.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct CodecBufferInfo(int Offset, int Size, long Time, uint Flags);
