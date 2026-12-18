// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The location of a TIFF directory and its link to the next page.</summary>
/// <param name="Header">The file layout.</param>
/// <param name="EntriesOffset">The location of the first entry in the input span.</param>
/// <param name="EntryCount">The number of directory entries.</param>
/// <param name="NextOffset">The next directory's offset, or zero for the final directory.</param>
internal readonly record struct TiffDirectory(TiffDirectoryHeader Header, int EntriesOffset, int EntryCount, ulong NextOffset);
