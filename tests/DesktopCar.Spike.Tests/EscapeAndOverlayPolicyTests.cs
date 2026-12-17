using System;
using System.Drawing;
using System.IO;
using DesktopCar.Core;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class EscapeAndOverlayPolicyTests
{
    [Theory]
    [InlineData(false, false, false, false)] // Other app focused: never hijack Escape
    [InlineData(false, false, true, false)]
    [InlineData(true, false, false, true)]   // Car focused: allow Escape
    [InlineData(false, true, false, true)]   // Menu open: allow Escape
    [InlineData(true, true, false, true)]
    [InlineData(true, false, true, false)]   // Target selection owns Escape
    [InlineData(true, true, true, false)]
    public void EscapeHandlingRespectsFocusMenuAndTargetSelection(
        bool isFormFocused, bool isMenuVisible, bool isTargetSelectionActive, bool expected)
    {
        Assert.Equal(expected, PetForm.ShouldHandleEscapeKey(isFormFocused, isMenuVisible, isTargetSelectionActive));
    }

    [Fact]
    public void BubblePresenterShowsChargeAndEmotionOverlaysAndFollowsPositionUpdates()
    {
        var spikeOut = Path.GetDirectoryName(typeof(AssetCatalog).Assembly.Location)!;
        using var assets = new AssetCatalog(spikeOut);
        var topmostCalls = 0;
        using var presenter = new BubblePresenter(assets, () => topmostCalls++);

        var chargingSnap = new SimulationSnapshot(
            new PointF(300, 400), PointF.Empty, new PointF(300, 400), 0f, 0f,
            50.0, PetState.Charging, ReactionKind.None, InteractionState.Passive,
            BehaviorMode.Playful, PersonalityProfile.Balanced, PetMood.Calm,
            1f, 0f, PointF.Empty, PointF.Empty,
            null, TimeSpan.Zero, null, 0, false, BehaviorOwner.Charging, false);

        presenter.Update(chargingSnap);
        Assert.True(presenter.Window.Visible);
        Assert.Equal(1, topmostCalls);
        var firstLoc = presenter.Window.Location;

        // Same snapshot: no redundant topmost call
        presenter.Update(chargingSnap);
        Assert.Equal(1, topmostCalls);

        // Dragging moves overlay synchronously
        presenter.Update(chargingSnap with { Position = new PointF(420, 460) });
        Assert.NotEqual(firstLoc, presenter.Window.Location);

        // No active bubble and not charging hides overlay
        presenter.Update(chargingSnap with { State = PetState.Idle });
        Assert.False(presenter.Window.Visible);
    }
}
