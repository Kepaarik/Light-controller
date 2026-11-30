using System.Diagnostics;
using System.Globalization;
using LightSpace.App.Services;
using LightSpace.Core;

namespace LightSpace.Tests;

/// <summary>
/// Журнал: у каждой строки дата, время и источник; сообщения Trace попадают в журнал приложения;
/// у каждого устройства свой журнал, и строки поиска не смешиваются со строками устройств.
/// </summary>
public sealed class FileLogTests
{
    [Fact]
    public void LineStartsWithDateTimeAndSource()
    {
        var before = DateTime.Now;
        var line = new LogLine(1, DateTime.Now, 7, DeviceLog.SearchSourceId, "Поиск", "лента найдена").ToString();
        var after = DateTime.Now;

        var time = DateTime.ParseExact(line[..23], "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

        Assert.InRange(time, before.AddMilliseconds(-1), after.AddMilliseconds(1));
        Assert.Contains(" [Поиск] ", line);
        Assert.EndsWith(" лента найдена", line);
    }

    [Fact]
    public void TraceMessagesGoToAppLog()
    {
        var marker = Guid.NewGuid().ToString();
        var listener = new FileLog.LogTraceListener();

        listener.WriteLine($"сообщение {marker}");
        listener.TraceEvent(null, "test", TraceEventType.Warning, 0, $"предупреждение {marker}");

        var app = DeviceLog.GetText(DeviceLog.AppSourceId);

        Assert.Contains($"сообщение {marker}", app);
        Assert.Contains($"предупреждение: предупреждение {marker}", app);
        Assert.DoesNotContain(marker, DeviceLog.GetText(DeviceLog.SearchSourceId));
    }

    [Fact]
    public void EachDeviceHasItsOwnLog()
    {
        var first = $"test:{Guid.NewGuid()}";
        var second = $"test:{Guid.NewGuid()}";

        DeviceLog.WriteSearch($"поиск {first}");
        DeviceLog.WriteDevice(first, "Первая", "команда первой");
        DeviceLog.WriteDevice(second, "Вторая", "команда второй");
        DeviceLog.WriteDevice(first, "Первая заново", "ещё команда первой");

        var sources = DeviceLog.GetSources();

        Assert.Contains((first, "Первая заново"), sources);
        Assert.Contains((second, "Вторая"), sources);

        Assert.Contains("команда первой", DeviceLog.GetText(first));
        Assert.Contains("ещё команда первой", DeviceLog.GetText(first));
        Assert.DoesNotContain("второй", DeviceLog.GetText(first));
        Assert.DoesNotContain("первой", DeviceLog.GetText(second));
        Assert.Contains($"поиск {first}", DeviceLog.GetText(DeviceLog.SearchSourceId));
    }
}
