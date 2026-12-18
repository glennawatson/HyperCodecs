// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The location and length of an image codestream.</summary>
/// <param name="Offset">The start of a contiguous codestream, or -1 for a split codestream.</param>
/// <param name="Length">The codestream length in bytes.</param>
internal readonly record struct JpegXlContainerData(int Offset, int Length);
