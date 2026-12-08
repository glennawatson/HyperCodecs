// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A reconstructed progressive 4:2:2 test frame.</summary>
/// <param name="Width">The displayed luma width.</param>
/// <param name="Height">The displayed frame height.</param>
/// <param name="Luma">The reconstructed luma plane.</param>
/// <param name="ChromaBlue">The reconstructed blue chroma plane.</param>
/// <param name="ChromaRed">The reconstructed red chroma plane.</param>
internal sealed record ProResTestFrame(int Width, int Height, ushort[] Luma, ushort[] ChromaBlue, ushort[] ChromaRed);
