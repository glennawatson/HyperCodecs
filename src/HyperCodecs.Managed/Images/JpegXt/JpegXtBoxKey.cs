// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXt;

/// <summary>Identifies one logical box in a JPEG XT image.</summary>
/// <param name="Type">The four-byte box type.</param>
/// <param name="Instance">The nonzero box instance number.</param>
internal readonly record struct JpegXtBoxKey(JpegXtBoxType Type, ushort Instance);
