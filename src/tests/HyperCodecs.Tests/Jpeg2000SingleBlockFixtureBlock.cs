// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>The geometry and byte ranges of the fixture's only compressed code-block.</summary>
/// <param name="Size">The original image size.</param>
/// <param name="BlockSize">The nominal code-block dimensions.</param>
/// <param name="Coding">The start of the COD payload.</param>
/// <param name="FirstTile">The SOT marker location.</param>
/// <param name="PacketStart">The packet header location.</param>
/// <param name="NominalPlanes">The QCD magnitude depth before leading zero planes.</param>
/// <param name="Contribution">The magnitude planes, coding passes and codeword byte range.</param>
internal readonly record struct Jpeg2000SingleBlockFixtureBlock(ImageSize Size, ImageSize BlockSize, int Coding, int FirstTile, int PacketStart, int NominalPlanes, Jpeg2000Packet Contribution);
