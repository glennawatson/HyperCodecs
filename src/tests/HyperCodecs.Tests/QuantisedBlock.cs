// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A block of coefficients with the quantisation steps that go with it.</summary>
/// <param name="Coefficients">The coefficients in natural order.</param>
/// <param name="Steps">The quantisation steps in natural order.</param>
internal readonly record struct QuantisedBlock(int[] Coefficients, ushort[] Steps);
