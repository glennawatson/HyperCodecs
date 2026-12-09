// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Tracks the T.81 E.1.3 restart boundaries of one progressive scan.</summary>
/// <param name="interval">The requested number of units between markers, or zero.</param>
/// <param name="units">The number of coded units in the scan.</param>
internal ref struct JpegProgressiveInterval(int interval, int units)
{
    /// <summary>The mask for the eight restart marker numbers.</summary>
    private const int RestartMask = JpegMarker.DefineRestart7 - JpegMarker.DefineRestart0;

    /// <summary>The current interval's remaining coded units.</summary>
    private int _next = interval == 0 ? int.MaxValue : interval;

    /// <summary>The number of coded units still remaining in the scan.</summary>
    private int _remaining = units;

    /// <summary>The next restart marker number.</summary>
    private int _marker;

    /// <summary>Consumes one coded unit.</summary>
    /// <returns>Whether another interval follows this unit.</returns>
    internal bool Advance()
    {
        _next--;
        _remaining--;
        return _next == 0 && _remaining != 0;
    }

    /// <summary>Emits the pending marker and starts a new interval.</summary>
    /// <typeparam name="TSink">The symbol consumer.</typeparam>
    /// <param name="sink">The consumer to notify of the boundary.</param>
    internal void Restart<TSink>(scoped ref TSink sink)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        sink.Restart(_marker);
        _marker = (_marker + 1) & RestartMask;
        _next = interval;
    }
}
