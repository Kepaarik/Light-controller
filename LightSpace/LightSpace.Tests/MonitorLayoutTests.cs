using LightSpace.App.ViewModels;
using LightSpace.Core.Config;
using LightSpace.Engine.Sources;

namespace LightSpace.Tests;

/// <summary>
/// Раскладка ленты щелчками по схеме: занятые стороны задаёт пользователь, начало всегда стоит на конце ленты.
/// </summary>
public sealed class MonitorLayoutTests
{
    [Fact]
    public void FreeingFirstSideMovesStartToNextOne()
    {
        // Справа, сверху, слева — против часовой стрелки от нижнего правого угла
        var monitor = Monitor(out var layout);

        monitor.ToggleSideCommand.Execute(ScreenSide.Right);

        Assert.False(layout.UseRight);
        Assert.Equal(ScreenCorner.TopRight, layout.StartCorner);
        Assert.Equal(new[] { ScreenSide.Top, ScreenSide.Left }, Path(layout));
    }

    [Fact]
    public void OtherEndReversesStripOnSameSides()
    {
        var monitor = Monitor(out var layout);

        monitor.StartAtCommand.Execute(ScreenCorner.BottomLeft);

        Assert.True(layout.IsClockwise);
        Assert.Equal(new[] { ScreenSide.Left, ScreenSide.Top, ScreenSide.Right }, Path(layout));
    }

    [Fact]
    public void ChangedDirectionStartsFromOtherEnd()
    {
        var monitor = Monitor(out var layout);

        monitor.IsClockwise = true;

        Assert.Equal(ScreenCorner.BottomLeft, layout.StartCorner);
        Assert.Equal(new[] { ScreenSide.Left, ScreenSide.Top, ScreenSide.Right }, Path(layout));
    }

    [Fact]
    public void StartIsOfferedOnlyAtStripEnds()
    {
        var monitor = Monitor(out _);

        Assert.Equal(new[] { ScreenCorner.BottomLeft }, Offered(monitor));

        // Лента вокруг всего монитора может начинаться в любом углу, направление остаётся прежним
        monitor.ToggleSideCommand.Execute(ScreenSide.Bottom);

        Assert.Equal(new[] { ScreenCorner.TopLeft, ScreenCorner.TopRight, ScreenCorner.BottomLeft }, Offered(monitor));

        monitor.StartAtCommand.Execute(ScreenCorner.TopLeft);

        Assert.True(monitor.IsCounterClockwise);
    }

    [Fact]
    public void LastSideCannotBeFreed()
    {
        var monitor = Monitor(out var layout);

        monitor.ToggleSideCommand.Execute(ScreenSide.Left);
        monitor.ToggleSideCommand.Execute(ScreenSide.Right);

        Assert.Equal(new[] { ScreenSide.Top }, Path(layout));
        Assert.False(monitor.ToggleSideCommand.CanExecute(ScreenSide.Top));
        Assert.True(monitor.ToggleSideCommand.CanExecute(ScreenSide.Bottom));
    }

    [Fact]
    public void OppositeSidesKeepValidStart()
    {
        var monitor = Monitor(out var layout);

        monitor.ToggleSideCommand.Execute(ScreenSide.Top);

        Assert.Equal(new[] { ScreenSide.Right, ScreenSide.Left }, Path(layout));

        monitor.IsClockwise = true;

        Assert.Equal(2, Path(layout).Count);
        Assert.DoesNotContain(ScreenSide.Top, Path(layout));
    }

    [Fact]
    public void StripWithoutSidesCanBeLaidAgain()
    {
        var monitor = Monitor(out var layout);

        layout.UseLeft = layout.UseTop = layout.UseRight = layout.UseBottom = false;
        monitor.IsClockwise = true;
        monitor.ToggleSideCommand.Execute(ScreenSide.Top);

        Assert.Equal(new[] { ScreenSide.Top }, Path(layout));
        Assert.Equal(ScreenCorner.TopLeft, layout.StartCorner);
    }

    private static IEnumerable<ScreenCorner> Offered(MonitorItemViewModel monitor)
    {
        return Enum.GetValues<ScreenCorner>().Where(corner => monitor.StartAtCommand.CanExecute(corner));
    }

    /// <summary>
    /// Стороны в том порядке, в котором по ним идёт лента.
    /// </summary>
    private static List<ScreenSide> Path(ScreenLayoutConfig layout)
    {
        return ScreenEdges.Build(layout, 60, 16.0 / 9).Select(point => point!.Value.Side).Distinct().ToList();
    }

    private static MonitorItemViewModel Monitor(out ScreenLayoutConfig layout)
    {
        var config = new MonitorConfig();

        layout = config.Layout;

        return new MonitorItemViewModel(new MonitorInfo("m", 1, 0, 0, 1920, 1080, true), config,
            [new MonitorDeviceOption(null, "Без ленты", 0)], _ => { }, () => { });
    }
}
