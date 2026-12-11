// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Tests;

/// <summary>A generated packed row for the unpacking tests.</summary>
/// <param name="Packed">The packed bytes.</param>
/// <param name="Bits">The bits per sample.</param>
/// <param name="Count">The samples in the row.</param>
[DebuggerDisplay("PackedSampleRow {Count} samples of {Bits} bits")]
public sealed record PackedSampleRow(byte[] Packed, int Bits, int Count);
