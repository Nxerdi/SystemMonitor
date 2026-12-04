using System.Diagnostics;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class OverlayBridgeTests
{
    [Fact]
    public void DefaultsAreUnknownAndNoVersionsPending()
    {
        var bridge = new OverlayBridge();
        Assert.Null(bridge.HotkeyRegistered);
        Assert.Equal(0, bridge.HotkeyError);
        Assert.Equal(0, bridge.RequestedVersion);
        Assert.Equal(0, bridge.AppliedVersion);
    }

    [Fact]
    public async Task WaitCompletesWhenAppliedVersionCatchesUp()
    {
        var bridge = new OverlayBridge();
        bridge.ConfigChanged += () => { };
        bridge.NotifyConfigChanged();
        var wait = bridge.WaitAppliedAsync(TimeSpan.FromSeconds(5));
        Assert.False(wait.IsCompleted);
        bridge.MarkApplied(bridge.RequestedVersion);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(bridge.RequestedVersion, bridge.AppliedVersion);
    }

    [Fact]
    public async Task WaitReturnsOnTimeoutWithoutAcknowledgingRequest()
    {
        var bridge = new OverlayBridge();
        bridge.ConfigChanged += () => { };
        bridge.NotifyConfigChanged();
        var elapsed = Stopwatch.StartNew();
        await bridge.WaitAppliedAsync(TimeSpan.FromMilliseconds(60)).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(50));
        Assert.Equal(0, bridge.AppliedVersion);
        Assert.Equal(1, bridge.RequestedVersion);
    }

    [Fact]
    public void WaitCompletesImmediatelyWhenNothingIsPending()
    {
        var bridge = new OverlayBridge();
        Assert.True(bridge.WaitAppliedAsync(TimeSpan.FromSeconds(5)).IsCompletedSuccessfully);
        bridge.ConfigChanged += () => bridge.MarkApplied(bridge.RequestedVersion);
        bridge.NotifyConfigChanged();
        Assert.True(bridge.WaitAppliedAsync(TimeSpan.FromSeconds(5)).IsCompletedSuccessfully);
    }

    [Fact]
    public void NotificationWithoutSubscribersCompletesImmediately()
    {
        var bridge = new OverlayBridge();
        bridge.NotifyConfigChanged();
        Assert.Equal(1, bridge.RequestedVersion);
        Assert.Equal(1, bridge.AppliedVersion);
        Assert.True(bridge.WaitAppliedAsync(TimeSpan.FromSeconds(5)).IsCompletedSuccessfully);
    }

    [Fact]
    public async Task MultipleNotificationsCanBeAcknowledgedByOneApply()
    {
        var bridge = new OverlayBridge();
        bridge.ConfigChanged += () => { };
        bridge.NotifyConfigChanged();
        var first = bridge.RequestedVersion;
        bridge.NotifyConfigChanged();
        bridge.NotifyConfigChanged();
        Assert.Equal(first + 2, bridge.RequestedVersion);
        var wait = bridge.WaitAppliedAsync(TimeSpan.FromSeconds(5));
        bridge.MarkApplied(first);
        Assert.False(wait.IsCompleted);
        bridge.MarkApplied(bridge.RequestedVersion);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));
        bridge.MarkApplied(first);
        Assert.Equal(bridge.RequestedVersion, bridge.AppliedVersion);
    }

    [Fact]
    public async Task WaitTracksOnlyTheVersionPendingAtItsStart()
    {
        var bridge = new OverlayBridge();
        bridge.ConfigChanged += () => { };
        bridge.NotifyConfigChanged();
        var first = bridge.RequestedVersion;
        var wait = bridge.WaitAppliedAsync(TimeSpan.FromSeconds(5));
        bridge.NotifyConfigChanged();
        bridge.MarkApplied(first);
        await wait.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(bridge.AppliedVersion < bridge.RequestedVersion);
    }

    [Fact]
    public async Task HotkeyStatusRoundTripsAcrossThreadsAndClearsError()
    {
        var bridge = new OverlayBridge();
        await Task.Run(() => bridge.SetHotkeyStatus(false, 1409));
        Assert.False(bridge.HotkeyRegistered);
        Assert.Equal(1409, bridge.HotkeyError);
        await Task.Run(() => bridge.SetHotkeyStatus(true));
        Assert.True(bridge.HotkeyRegistered);
        Assert.Equal(0, bridge.HotkeyError);
        bridge.SetHotkeyStatus(false, 1409);
        bridge.SetHotkeyStatus(null);
        Assert.Null(bridge.HotkeyRegistered);
        Assert.Equal(0, bridge.HotkeyError);
    }
}
