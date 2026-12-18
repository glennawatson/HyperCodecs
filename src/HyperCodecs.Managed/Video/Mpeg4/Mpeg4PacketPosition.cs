// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Where the video packet that is being decoded starts, which limits what its macroblocks predict from.</summary>
/// <param name="Column">The macroblock column the packet starts at.</param>
/// <param name="Row">The macroblock row the packet starts at.</param>
/// <param name="IsFirstRow">Whether the macroblock being decoded is still on the packet's first row.</param>
internal readonly record struct Mpeg4PacketPosition(int Column, int Row, bool IsFirstRow);
