using System.Diagnostics;
using System.Globalization;
using LightSpace.App.Services;
using LightSpace.Core;

namespace LightSpace.Tests;

/// <summary>
/// Журнал: у каждой строки дата, время и раздел; сообщения Trace попадают в раздел «Приложение»;
/// поток команд не вытесняет строки других разделов.
/// </summary>
public sealed class FileLogTests
{
    [Fact]
    public void LineStartsWithDateTimeAndCategory()
    {
        var before = DateTime.Now;
        var line = new LogLine(1, DateTime.Now, 7, LogCategory.Devices, "лента найдена").ToString();
        var after = DateTime.Now;

        var time = DateTime.ParseExact(line[..23], "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

        Assert.InRange(time, before.AddMilliseconds(-1), after.AddMilliseconds(1));
        Assert.Contains(" Устройства ", line);
        Assert.EndsWith(" лента найдена", line);
    }

    [Fact]
    public void TraceMessagesGoToAppCategory()
    {
        var marker = Guid.NewGuid().ToString();
        var listener = new FileLog.LogTraceListener();

        listener.WriteLine($"сообщение {marker}");
        listener.TraceEvent(null, "test", TraceEventType.Warning, 0, $"предупреждение {marker}");

        var app = DeviceLog.GetText(LogCategory.App);

        Assert.Contains($"сообщение {marker}", app);
        Assert.Contains($"предупреждение: предупреждение {marker}", app);
        Assert.DoesNotContain(marker, DeviceLog.GetText(LogCategory.Devices));
    }

    [Fact]
    public void CommandsDoNotPushOutDeviceLines()
    {
        var marker = Guid.NewGuid().ToString();

        DeviceLog.Write($"поиск {marker}");

        for (var i = 0; i < 5000; i++)
            DeviceLog.WriteCommand("команда");

        Assert.Contains(marker, DeviceLog.GetText(LogCategory.Devices));
        Assert.DoesNotContain(marker, DeviceLog.GetText(LogCategory.Commands));
    }
}
