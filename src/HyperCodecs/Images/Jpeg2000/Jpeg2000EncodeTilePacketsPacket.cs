// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies one precinct packet address across all quality layers.</summary>
/// <param name="FirstBand">The first nonempty subband.</param>
/// <param name="BandCount">The number of nonempty subbands.</param>
/// <param name="FirstBlock">The first code-block.</param>
/// <param name="BlockCount">The number of code-blocks.</param>
internal readonly record struct Jpeg2000EncodeTilePacketsPacket(int FirstBand, int BandCount, int FirstBlock, int BlockCount);
