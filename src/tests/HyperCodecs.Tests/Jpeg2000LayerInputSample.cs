// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The rewritten codestream and offsets useful for negative tests.</summary>
/// <param name="Data">The layered codestream.</param>
/// <param name="Layers">The offset of the layer count in COD.</param>
/// <param name="InitialPacket">The first nonempty packet.</param>
/// <param name="RefinementPacket">The packet containing the remaining passes.</param>
internal readonly record struct Jpeg2000LayerInputSample(byte[] Data, int Layers, int InitialPacket, int RefinementPacket);
