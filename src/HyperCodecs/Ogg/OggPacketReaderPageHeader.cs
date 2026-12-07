// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Ogg;

/// <summary>The fields of a page header the reader needs.</summary>
/// <param name="Offset">The file offset of the page.</param>
/// <param name="HeaderLength">The bytes of the header including its segment table.</param>
/// <param name="BodyLength">The bytes of the body.</param>
/// <param name="Flags">The page flags.</param>
/// <param name="Granule">The granule position, or -1.</param>
/// <param name="Serial">The number of the stream.</param>
/// <param name="Segments">The number of segments.</param>
internal readonly record struct OggPacketReaderPageHeader(long Offset, int HeaderLength, int BodyLength, int Flags, long Granule, uint Serial, int Segments);
