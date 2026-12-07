// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Parameters of the generated packet and tile-part layout.</summary>
/// <param name="FirstLayer">The first layer with a coded contribution.</param>
/// <param name="Progression">The COD packet progression.</param>
/// <param name="UseTileParts">Whether to put the refinement packet in its own tile-part.</param>
/// <param name="ZeroLengthFirst">Whether the first header adds a pass without adding any encoded bytes.</param>
internal readonly record struct Jpeg2000LayerInputOptions(int FirstLayer, Jpeg2000Progression Progression, bool UseTileParts, bool ZeroLengthFirst);
