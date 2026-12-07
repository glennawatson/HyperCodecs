// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The fields of a JPEG XS packet header.</summary>
/// <param name="Raw">Whether bit-plane counts use raw coding.</param>
/// <param name="DataBytes">The coefficient subpacket length.</param>
/// <param name="CountBytes">The bit-plane count subpacket length.</param>
/// <param name="SignBytes">The sign subpacket length.</param>
internal readonly record struct JpegXsPacketLengths(bool Raw, int DataBytes, int CountBytes, int SignBytes);
