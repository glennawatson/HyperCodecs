// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>Where the data packets of an ASF file lie.</summary>
/// <param name="Start">The file offset of the first data packet.</param>
/// <param name="End">The file offset the packets end by: the end of the data object, or of the file when the object claims more.</param>
/// <param name="PacketCount">The packets the data object says it holds, or 0 when it does not say.</param>
internal readonly record struct AsfDataRange(long Start, long End, long PacketCount);
