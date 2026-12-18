// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Icc;

/// <summary>Describes an ICC v2 red-green-blue display with a transform into media-relative D50 XYZ.</summary>
/// <param name="Description">The nonempty invariant ASCII name, without an embedded null.</param>
/// <param name="Copyright">The ASCII copyright information, without an embedded null.</param>
/// <param name="CreationTime">The profile creation time, written in UTC at whole-second precision.</param>
/// <param name="MediaWhitePoint">The media white point used for absolute colorimetry.</param>
/// <param name="Red">The red tone response and matrix column.</param>
/// <param name="Green">The green tone response and matrix column.</param>
/// <param name="Blue">The blue tone response and matrix column.</param>
[DebuggerDisplay("{Description,nq}")]
public sealed record IccRedGreenBlueDisplayProfile(
    string Description,
    string Copyright,
    DateTimeOffset CreationTime,
    IccXyz MediaWhitePoint,
    IccRedGreenBlueDisplayChannel Red,
    IccRedGreenBlueDisplayChannel Green,
    IccRedGreenBlueDisplayChannel Blue);
