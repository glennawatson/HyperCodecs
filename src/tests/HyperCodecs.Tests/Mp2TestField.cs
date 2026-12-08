// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One coded value of a frame that a test writes by hand.</summary>
/// <param name="Value">The value, in the low bits.</param>
/// <param name="Bits">The bits the value takes.</param>
internal readonly record struct Mp2TestField(uint Value, int Bits);
