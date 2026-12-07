// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A tile using every legal tile-part ordinal.</summary>
/// <param name="Data">The generated codestream.</param>
/// <param name="Last">The last SOT offset.</param>
internal readonly record struct Jpeg2000TilePartInputLongSequence(byte[] Data, int Last);
