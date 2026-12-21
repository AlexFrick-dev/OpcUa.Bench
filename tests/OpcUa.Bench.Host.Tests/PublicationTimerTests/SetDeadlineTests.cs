using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.PublicationTimerTests;

/// <summary>
/// PublicationTimer создаётся отключённым. SetDeadline задаёт или заменяет срок
/// однократного пробуждения. Обработчик вызывается не раньше этого срока.
/// Срок отсчитывается от создания часов, даже если таймер создан позже.
/// При задержке 1,5 мс пробуждение через 1 мс было бы преждевременным.
/// Если срок уже наступил, пробуждение не требует дальнейшего продвижения времени.
/// SetDeadline не вызывает обработчик синхронно даже при немедленном пробуждении.
/// </summary>
public sealed class SetDeadlineTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);
    private readonly FakeTimeProvider timeFake = new();
    private readonly Channel<TimeSpan> wakeups = Channel.CreateUnbounded<TimeSpan>();

    private PublicationTimer CreateTimer(PublicationClock clock) =>
        clock.CreateTimer(() => wakeups.Writer.TryWrite(clock.Elapsed));

    private Task<TimeSpan> ReadWakeupAsync() =>
        wakeups.Reader.ReadAsync().AsTask().WaitAsync(TestTimeout);

    [Fact]
    public void TimerIsDisabledOnCreation()
    {
        var clock = new PublicationClock(timeFake);
        var callbackCount = 0;

        using var timer = clock.CreateTimer(() => callbackCount++);

        timeFake.Advance(TimeSpan.FromDays(1));

        Assert.Equal(0, callbackCount);
    }

    [Fact]
    public async Task SetDeadlineUsesTimeRelativeToClockCreation()
    {
        timeFake.Advance(TimeSpan.FromHours(1));
        var clock = new PublicationClock(timeFake);
        timeFake.Advance(TimeSpan.FromMilliseconds(50));
        using var timer = CreateTimer(clock);
        timeFake.Advance(TimeSpan.FromMilliseconds(25));

        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timeFake.Advance(TimeSpan.FromMilliseconds(25));

        Assert.Equal(TimeSpan.FromMilliseconds(100), await ReadWakeupAsync());
    }

    [Fact]
    public void SetDeadlineDoesNotTriggerBeforeDeadline()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);

        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timeFake.Advance(TimeSpan.FromMilliseconds(99));

        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task SetDeadlineTriggersWhenDeadlineIsReached()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        var deadline = TimeSpan.FromMilliseconds(100);

        timer.SetDeadline(deadline);
        timeFake.Advance(deadline);

        Assert.Equal(deadline, await ReadWakeupAsync());
    }

    [Fact]
    public async Task SetDeadlineTriggersOnlyOnce()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        var deadline = TimeSpan.FromMilliseconds(100);

        timer.SetDeadline(deadline);
        timeFake.Advance(deadline);
        Assert.Equal(deadline, await ReadWakeupAsync());

        timeFake.Advance(deadline);
        timeFake.Advance(deadline);
        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task SetDeadlineDoesNotRoundDownFractionalMilliseconds()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        var deadline = TimeSpan.FromMilliseconds(100);
        timeFake.Advance(TimeSpan.FromMilliseconds(98.5));

        timer.SetDeadline(deadline);
        timeFake.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(wakeups.Reader.TryPeek(out _));

        timeFake.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(await ReadWakeupAsync() >= deadline);
    }

    [Fact]
    public async Task SetDeadlineTriggersImmediatelyWhenDeadlineEqualsElapsed()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        var deadline = TimeSpan.FromMilliseconds(100);
        timeFake.Advance(deadline);

        timer.SetDeadline(deadline);

        Assert.Equal(deadline, await ReadWakeupAsync());
    }

    [Fact]
    public async Task SetDeadlineTriggersImmediatelyWhenDeadlineHasPassed()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        timeFake.Advance(TimeSpan.FromMilliseconds(110));

        timer.SetDeadline(TimeSpan.FromMilliseconds(100));

        Assert.Equal(TimeSpan.FromMilliseconds(110), await ReadWakeupAsync());
    }

    [Fact]
    public async Task SetDeadlineDoesNotInvokeCallbackSynchronously()
    {
        var clock = new PublicationClock(timeFake);
        var calledInline = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var callerThread = Environment.CurrentManagedThreadId;
        var settingDeadline = false;
        using var timer = clock.CreateTimer(() =>
            calledInline.TrySetResult(Environment.CurrentManagedThreadId == callerThread && settingDeadline));

        settingDeadline = true;
        timer.SetDeadline(TimeSpan.Zero);
        settingDeadline = false;

        Assert.False(await calledInline.Task.WaitAsync(TestTimeout));
    }
}
