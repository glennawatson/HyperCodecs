// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Receives restart boundaries within a JPEG scan.</summary>
internal interface IJpegRestartSink
{
    /// <summary>Ends the current restart interval.</summary>
    /// <param name="index">The restart marker number modulo eight.</param>
    void Restart(int index);
}
