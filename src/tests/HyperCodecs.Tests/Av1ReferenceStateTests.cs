// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Checks how the AV1 reference slots share and hand out their buffers.</summary>
public sealed class Av1ReferenceStateTests
{
    /// <summary>The number of luma samples in the test pictures.</summary>
    private const int Area = 16;

    /// <summary>The order hint of the stored test picture.</summary>
    private const int Hint = 3;

    /// <summary>Checks that reading an empty slot is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EmptySlot_ThrowsInvalidData()
    {
        var state = new Av1ReferenceState(Area);
        await Assert.That(() => state.Read(0)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a stored picture is read back from every slot that shares it, and that its buffer is not offered as a spare.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Refresh_SharedPicture_IsReadFromEverySlot()
    {
        const int Mask = 0b101;
        const int Third = 2;
        var state = new Av1ReferenceState(Area);
        var buffer = state.FindSpare();
        state.Rent(buffer).Fill(1);
        state.Refresh(Mask, new(buffer, default, Hint, true, true));
        await Assert.That(state.Read(0).ToArray().All(static sample => sample == 1)).IsTrue();
        await Assert.That(state.Read(Third).Length).IsEqualTo(Area);
        await Assert.That(state.FindSpare()).IsNotEqualTo(buffer);
    }
}
