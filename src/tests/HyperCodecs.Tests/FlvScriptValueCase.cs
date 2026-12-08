// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A script data value placed before a width property, and whether the reader still reaches the width.</summary>
/// <param name="Value">The encoded value, type byte first.</param>
/// <param name="ReachesWidth">Whether the width after the value is read.</param>
public sealed record FlvScriptValueCase(byte[] Value, bool ReachesWidth);
