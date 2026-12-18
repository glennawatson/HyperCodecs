// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXt;

/// <summary>A box fragment stored in one APP11 segment.</summary>
/// <param name="Sequence">The nonzero sequence number.</param>
/// <param name="PayloadLength">The declared byte length of the complete payload.</param>
/// <param name="UsesExtendedLength">Whether the header uses the 64-bit length form.</param>
/// <param name="Payload">The payload bytes in this segment.</param>
internal readonly record struct JpegXtPacket(uint Sequence, int PayloadLength, bool UsesExtendedLength, ReadOnlyMemory<byte> Payload);
