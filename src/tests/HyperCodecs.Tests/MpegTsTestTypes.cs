// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Stream types and header bits the transport stream tests use.</summary>
internal static class MpegTsTestTypes
{
    /// <summary>The H.264 stream type.</summary>
    internal const int H264 = 0x1B;

    /// <summary>The AAC stream type.</summary>
    internal const int AudioDataTransportStreamAac = 0x0F;

    /// <summary>The flag of a packet header's second byte that marks a payload start.</summary>
    internal const byte StartFlag = 0x40;

    /// <summary>The bits a byte holds.</summary>
    internal const int ByteBits = 8;
}
