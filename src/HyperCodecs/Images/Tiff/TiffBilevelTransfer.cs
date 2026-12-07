// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Locates a packed TIFF segment and describes the bit conversion needed by its samples.</summary>
/// <param name="Rectangle">The visible rectangle within the page.</param>
/// <param name="SourceStride">The byte count of an encoded segment row.</param>
/// <param name="TargetStride">The byte count of a full page row.</param>
/// <param name="Invert">Whether a zero input sample means white.</param>
/// <param name="Reverse">Whether the input is low-bit first.</param>
internal readonly record struct TiffBilevelTransfer(TiffSegmentRectangle Rectangle, int SourceStride, int TargetStride, bool Invert, bool Reverse);
