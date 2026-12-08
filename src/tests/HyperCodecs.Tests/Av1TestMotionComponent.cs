// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Describes one coded motion vector component for the AV1 test tile writer.</summary>
/// <param name="Negative">Whether the component points backwards.</param>
/// <param name="Class">The magnitude class.</param>
/// <param name="Whole">The class zero bit, or the bits below the leading one of a larger class.</param>
/// <param name="Fraction">The fraction symbol, written when the frame allows fractional motion.</param>
/// <param name="High">The high precision bit, written when the frame allows it.</param>
internal readonly record struct Av1TestMotionComponent(bool Negative, int Class, int Whole, int Fraction, int High);
