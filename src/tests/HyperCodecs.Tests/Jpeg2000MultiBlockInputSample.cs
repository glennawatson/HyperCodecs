// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>The generated codestream and its only nonempty rectangle.</summary>
/// <param name="Data">The encoded codestream.</param>
/// <param name="Size">The dimensions of the complete tile.</param>
/// <param name="X">The column of the contributing block's left edge.</param>
/// <param name="Y">The row of the contributing block's top edge.</param>
/// <param name="PacketOffset">The start of the packet header.</param>
internal sealed record Jpeg2000MultiBlockInputSample(byte[] Data, ImageSize Size, int X, int Y, int PacketOffset);
