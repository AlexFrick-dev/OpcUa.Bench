namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Однократный таймер на общей шкале времени публикации.</summary>
public sealed class PublicationTimer : IDisposable
{
    internal PublicationTimer() { }

    /// <summary>Задаёт или заменяет срок пробуждения, отсчитываемый от запуска приложения.</summary>
    public void SetDeadline(TimeSpan deadline) => throw new NotImplementedException();

    /// <summary>Отменяет ожидание до следующего вызова SetDeadline.</summary>
    public void Disable() => throw new NotImplementedException();

    /// <summary>Отменяет ожидание и освобождает ресурсы таймера.</summary>
    public void Dispose() => throw new NotImplementedException();
}
