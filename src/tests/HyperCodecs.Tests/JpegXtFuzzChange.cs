// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One byte a fuzz case replaces.</summary>
/// <param name="Position">The offset to change.</param>
/// <param name="Value">The new byte.</param>
internal sealed record JpegXtFuzzChange(int Position, byte Value);
