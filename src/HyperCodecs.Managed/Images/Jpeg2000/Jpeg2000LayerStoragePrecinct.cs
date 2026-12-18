// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The persistent packet state of a precinct.</summary>
/// <param name="Address">The precinct coordinates.</param>
/// <param name="FirstBlock">The first code-block state across its subbands.</param>
/// <param name="FirstNode">The start of the inclusion and zero-plane trees.</param>
internal readonly record struct Jpeg2000LayerStoragePrecinct(Jpeg2000LayerStorageAddress Address, int FirstBlock, int FirstNode);
