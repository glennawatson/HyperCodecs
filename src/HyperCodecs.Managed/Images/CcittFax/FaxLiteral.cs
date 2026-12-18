// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The samples and optional exit represented by one uncompressed codeword.</summary>
/// <param name="Zeros">The number of white samples.</param>
/// <param name="Black">Whether one black sample follows the white ones.</param>
/// <param name="Exit">Whether normal coding resumes after these samples.</param>
/// <param name="NextBlack">Whether normal coding resumes with a black run.</param>
internal readonly record struct FaxLiteral(int Zeros, bool Black, bool Exit, bool NextBlack);
