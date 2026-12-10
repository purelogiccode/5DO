using System.Collections.Generic;
using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Input;

namespace FiveDo.Tests.Frontend;

public sealed class MovieEditorTests
{
    [Fact]
    public void RowCaption_ListsEveryPressedPlayer()
    {
        var controllers = new ControllerState[PbusEncoder.MaxControllers];
        controllers[0] = ControllerState.Empty.With(ControllerButton.A);
        controllers[1] = ControllerState.Empty.With(ControllerButton.B);

        var row = new MovieFrameRow(7, controllers);

        Assert.Contains("P1 A", row.Caption, System.StringComparison.Ordinal);
        Assert.Contains("P2 B", row.Caption, System.StringComparison.Ordinal);
        Assert.Equal(ControllerButton.A, row.GetPlayer(0).Buttons);
        Assert.Equal(ControllerButton.B, row.GetPlayer(1).Buttons);
    }

    [Fact]
    public void Row_HandlesShortAndOutOfRangeControllerLists()
    {
        var row = new MovieFrameRow(0, new List<ControllerState> { ControllerState.Empty.With(ControllerButton.C) });

        Assert.Equal(ControllerButton.C, row.GetPlayer(0).Buttons);
        Assert.Equal(ControllerState.Empty, row.GetPlayer(1));
        Assert.Equal(ControllerState.Empty, row.GetPlayer(-1));
        Assert.Equal(ControllerState.Empty, row.GetPlayer(PbusEncoder.MaxControllers));
    }
}
