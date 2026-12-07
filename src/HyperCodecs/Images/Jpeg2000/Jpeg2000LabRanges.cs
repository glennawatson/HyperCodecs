// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the three resolved integer-to-CIELab channels.</summary>
/// <param name="Lightness">The L* channel.</param>
/// <param name="A">The a* channel.</param>
/// <param name="B">The b* channel.</param>
internal readonly record struct Jpeg2000LabRanges(Jpeg2000LabRange Lightness, Jpeg2000LabRange A, Jpeg2000LabRange B);
