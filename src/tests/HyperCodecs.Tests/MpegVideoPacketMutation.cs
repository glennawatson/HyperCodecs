// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Identifies one picture and the mutation applied to it.</summary>
/// <param name="Picture">The index of the picture in the clip.</param>
/// <param name="Length">The new length before wrapping.</param>
/// <param name="Bit">The bit to flip before wrapping.</param>
internal readonly record struct MpegVideoPacketMutation(int Picture, int Length, int Bit);
