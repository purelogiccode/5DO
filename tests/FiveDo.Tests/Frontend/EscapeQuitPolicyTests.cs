using FiveDo.Frontend.Avalonia;

namespace FiveDo.Tests.Frontend;

public sealed class EscapeQuitPolicyTests
{
    [Fact]
    public void FirstEscapePausesSecondStopsGameAndThirdQuits()
    {
        var policy = new EscapeQuitPolicy();

        Assert.Equal(
            EscapeAction.PauseGame,
            policy.Next(running: true, libraryVisible: false));
        Assert.True(policy.IsArmed);
        Assert.Equal(
            EscapeAction.StopGameAndShowLibrary,
            policy.Next(running: false, libraryVisible: false));
        Assert.Equal(
            EscapeAction.QuitApplication,
            policy.Next(running: false, libraryVisible: true));
        Assert.False(policy.IsArmed);
    }

    [Fact]
    public void EscapeWhileAlreadyPaused_ArmsThenStopsThenQuits()
    {
        var policy = new EscapeQuitPolicy();

        Assert.Equal(
            EscapeAction.PauseGame,
            policy.Next(running: false, libraryVisible: false));
        Assert.True(policy.IsArmed);
        Assert.Equal(
            EscapeAction.StopGameAndShowLibrary,
            policy.Next(running: false, libraryVisible: false));
        Assert.Equal(
            EscapeAction.QuitApplication,
            policy.Next(running: false, libraryVisible: true));
    }

    [Fact]
    public void Disarm_RequiresAFreshPauseBeforeQuitting()
    {
        var policy = new EscapeQuitPolicy();

        Assert.Equal(
            EscapeAction.PauseGame,
            policy.Next(running: true, libraryVisible: false));
        policy.Disarm();
        Assert.Equal(
            EscapeAction.PauseGame,
            policy.Next(running: false, libraryVisible: false));
        Assert.True(policy.IsArmed);
        Assert.Equal(
            EscapeAction.StopGameAndShowLibrary,
            policy.Next(running: false, libraryVisible: false));
        Assert.Equal(
            EscapeAction.QuitApplication,
            policy.Next(running: false, libraryVisible: true));
    }

    [Fact]
    public void EscapeWhileRunningStaysInThePauseStep()
    {
        var policy = new EscapeQuitPolicy();

        Assert.Equal(
            EscapeAction.PauseGame,
            policy.Next(running: true, libraryVisible: false));
        Assert.Equal(
            EscapeAction.PauseGame,
            policy.Next(running: true, libraryVisible: false));
        Assert.True(policy.IsArmed);
        Assert.Equal(
            EscapeAction.StopGameAndShowLibrary,
            policy.Next(running: false, libraryVisible: false));
    }

    [Fact]
    public void EscapeInLibraryWithoutTheSequence_DoesNothing()
    {
        var policy = new EscapeQuitPolicy();

        Assert.Equal(
            EscapeAction.None,
            policy.Next(running: false, libraryVisible: true));
        Assert.False(policy.IsArmed);
    }

    [Fact]
    public void EscapeWhileStopIsInProgress_DoesNotQuitBeforeTheLibraryOpens()
    {
        var policy = new EscapeQuitPolicy();

        Assert.Equal(
            EscapeAction.PauseGame,
            policy.Next(running: true, libraryVisible: false));
        Assert.Equal(
            EscapeAction.StopGameAndShowLibrary,
            policy.Next(running: false, libraryVisible: false));
        Assert.Equal(
            EscapeAction.None,
            policy.Next(running: false, libraryVisible: false));
        Assert.Equal(
            EscapeAction.QuitApplication,
            policy.Next(running: false, libraryVisible: true));
    }
}
