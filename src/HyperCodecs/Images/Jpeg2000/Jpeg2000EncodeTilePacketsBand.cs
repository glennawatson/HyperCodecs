// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies the code-blocks and persistent tree states of one packet subband.</summary>
/// <param name="Grid">The code-block grid.</param>
/// <param name="FirstBlock">The first block in this subband.</param>
/// <param name="FirstNode">The first inclusion node.</param>
/// <param name="Nodes">The number of nodes in each of the two trees.</param>
/// <param name="NominalPlanes">The nominal magnitude depth.</param>
internal readonly record struct Jpeg2000EncodeTilePacketsBand(ImageSize Grid, int FirstBlock, int FirstNode, int Nodes, int NominalPlanes);
