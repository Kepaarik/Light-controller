namespace LightSpace.Engine.Output;

/// <summary>
/// Снимок диагностики вывода на одно устройство.
/// </summary>
/// <param name="SentFrames">Сколько кадров ушло на устройство.</param>
/// <param name="IsFailing">Последняя команда не дошла до устройства.</param>
/// <param name="FailingSince">С какого момента команды подряд не доходят; null — последняя дошла.</param>
public sealed record OutputDiagnostics(long SentFrames, bool IsFailing, DateTime? FailingSince);
