using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.Scheduling.PublicationClockTests;

/// <summary>
/// Для нулевой отметки GetTimestamp возвращает время создания часов в UTC.
/// Для прошлых и будущих отметок метод прибавляет переданное смещение ко времени создания часов.
/// Результат может достигать DateTimeOffset.MaxValue. При превышении этой границы
/// или отрицательном смещении метод выбрасывает ArgumentOutOfRangeException.
/// Коррекция системного времени не меняет метку UTC для заданного смещения.
/// </summary>
public sealed class GetTimestampTests
{
    [Fact]
    public void GetTimestampAtZeroReturnsClockCreationTime()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var timeFake = new FakeTimeProvider(start);

        var clock = new PublicationClock(timeFake);
        timeFake.Advance(TimeSpan.FromHours(1));

        Assert.Equal(start, clock.GetTimestamp(TimeSpan.Zero));
    }

    [Fact]
    public void GetTimestampForPastTimeReturnsSampleTime()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var timeFake = new FakeTimeProvider(start);
        var clock = new PublicationClock(timeFake);
        timeFake.Advance(TimeSpan.FromMilliseconds(110));

        var timestamp = clock.GetTimestamp(TimeSpan.FromMilliseconds(80));

        Assert.Equal(start.AddMilliseconds(80), timestamp);
        Assert.Equal(TimeSpan.Zero, timestamp.Offset);
    }

    [Fact]
    public void GetTimestampAcceptsFutureTime()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var timeFake = new FakeTimeProvider(start);
        var clock = new PublicationClock(timeFake);
        timeFake.Advance(TimeSpan.FromMilliseconds(75));

        var timestamp = clock.GetTimestamp(TimeSpan.FromMilliseconds(80));

        Assert.Equal(start.AddMilliseconds(80), timestamp);
    }

    [Fact]
    public void GetTimestampRejectsNegativeElapsedTime()
    {
        var timeFake = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var clock = new PublicationClock(timeFake);

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.GetTimestamp(TimeSpan.FromTicks(-1)));
    }

    [Fact]
    public void GetTimestampCanReturnDateTimeOffsetMaxValue()
    {
        var timeFake = new FakeTimeProvider(DateTimeOffset.MaxValue.AddTicks(-1));
        var clock = new PublicationClock(timeFake);

        var timestamp = clock.GetTimestamp(TimeSpan.FromTicks(1));

        Assert.Equal(DateTimeOffset.MaxValue, timestamp);
    }

    [Fact]
    public void GetTimestampRejectsOneTickBeyondDateTimeOffsetMaxValue()
    {
        var timeFake = new FakeTimeProvider(DateTimeOffset.MaxValue.AddTicks(-1));
        var clock = new PublicationClock(timeFake);

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.GetTimestamp(TimeSpan.FromTicks(2)));
    }

    [Fact]
    public void UtcCorrectionDoesNotChangeTimestampForSameElapsedTime()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var timeFake = new FakeTimeProvider(start);
        var clock = new PublicationClock(timeFake);
        timeFake.Advance(TimeSpan.FromMilliseconds(110));
        var elapsed = TimeSpan.FromMilliseconds(80);
        var beforeCorrection = clock.GetTimestamp(elapsed);

        timeFake.AdjustTime(start.AddSeconds(-2));

        Assert.Equal(beforeCorrection, clock.GetTimestamp(elapsed));
    }
}
