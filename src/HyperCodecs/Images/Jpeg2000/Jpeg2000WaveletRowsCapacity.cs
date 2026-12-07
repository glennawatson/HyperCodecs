// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The reusable storage lengths of the filter workspace.</summary>
/// <param name="Samples">The number of cached coefficients and samples.</param>
/// <param name="Tags">The number of cached row coordinates.</param>
/// <param name="Line">The horizontal line scratch length.</param>
internal readonly record struct Jpeg2000WaveletRowsCapacity(int Samples, int Tags, int Line);
