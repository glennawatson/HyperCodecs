// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The little-endian U-VLC components of one exponent residual (T.814 Table 3).</summary>
/// <param name="Prefix">The prefix codeword.</param>
/// <param name="PrefixLength">The prefix length in bits.</param>
/// <param name="Suffix">The suffix value.</param>
/// <param name="SuffixLength">The suffix length in bits.</param>
/// <param name="Extension">The extension value.</param>
/// <param name="ExtensionLength">The extension length in bits.</param>
internal readonly record struct Jpeg2000HighThroughputResidualCode(int Prefix, int PrefixLength, int Suffix, int SuffixLength, int Extension, int ExtensionLength);
