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
/// Пробуждение сохраняется, если срок наступил во время установки таймера.
/// Повторная установка заменяет ожидаемый срок и сохраняет одно пробуждение.
/// После срабатывания таймер можно установить снова.
/// Обработчик прежнего срока, уже попавший в очередь, не отменяет новое пробуждение.
/// </summary>
public sealed class SetDeadlineTests
{
    private sealed class SetupTimeProviderFake : FakeTimeProvider
    {
        public TimeSpan AdvanceAfterNextRead { get; set; }

        public override long GetTimestamp()
        {
            long timestamp = base.GetTimestamp();
            if (AdvanceAfterNextRead > TimeSpan.Zero)
            {
                var delay = AdvanceAfterNextRead;
                AdvanceAfterNextRead = TimeSpan.Zero;
                Advance(delay);
            }
            return timestamp;
        }
    }

    private sealed class QueuedTimeProviderFake : FakeTimeProvider
    {
        private readonly Queue<Action> callbacks = new();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(s => callbacks.Enqueue(() => callback(s)), state, dueTime, period);

        public void RunNextCallback() => callbacks.Dequeue()();
    }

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

    [Fact]
    public async Task SetDeadlineDoesNotLoseWakeupWhenDeadlineIsReachedDuringSetup()
    {
        var setupTimeFake = new SetupTimeProviderFake();
        var clock = new PublicationClock(setupTimeFake);
        using var timer = CreateTimer(clock);
        setupTimeFake.Advance(TimeSpan.FromMilliseconds(75));

        // Первое чтение вернёт 75 мс, но к моменту установки таймера уже будет 100 мс.
        setupTimeFake.AdvanceAfterNextRead = TimeSpan.FromMilliseconds(25);
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));

        Assert.Equal(TimeSpan.FromMilliseconds(100), await ReadWakeupAsync());
    }

    [Fact]
    public async Task SetDeadlineReplacesDeadlineWithEarlierOne()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        timer.SetDeadline(TimeSpan.FromMilliseconds(150));
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timeFake.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(TimeSpan.FromMilliseconds(100), await ReadWakeupAsync());

        timeFake.Advance(TimeSpan.FromMilliseconds(50));
        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task SetDeadlineReplacesDeadlineWithLaterOne()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        timer.SetDeadline(TimeSpan.FromMilliseconds(150));
        timeFake.Advance(TimeSpan.FromMilliseconds(50));
        Assert.False(wakeups.Reader.TryPeek(out _));

        timeFake.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(TimeSpan.FromMilliseconds(150), await ReadWakeupAsync());
    }

    [Fact]
    public async Task SetDeadlineWithSameDeadlineTriggersOnlyOnce()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        var deadline = TimeSpan.FromMilliseconds(100);
        timer.SetDeadline(deadline);
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        timer.SetDeadline(deadline);
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        Assert.Equal(deadline, await ReadWakeupAsync());
        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task SetDeadlineSchedulesNextWakeupAfterPreviousOne()
    {
        var clock = new PublicationClock(timeFake);
        using var timer = CreateTimer(clock);
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timeFake.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(TimeSpan.FromMilliseconds(100), await ReadWakeupAsync());

        timer.SetDeadline(TimeSpan.FromMilliseconds(150));
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        Assert.Equal(TimeSpan.FromMilliseconds(150), await ReadWakeupAsync());
    }

    [Fact]
    public async Task PreviousQueuedCallbackDoesNotCancelNewDeadline()
    {
        var queuedTimeFake = new QueuedTimeProviderFake();
        var clock = new PublicationClock(queuedTimeFake);
        using var timer = CreateTimer(clock);
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        queuedTimeFake.Advance(TimeSpan.FromMilliseconds(100));

        queuedTimeFake.Advance(TimeSpan.FromMilliseconds(1));
        var newDeadline = TimeSpan.FromMilliseconds(200);
        timer.SetDeadline(newDeadline);
        queuedTimeFake.Advance(TimeSpan.FromMilliseconds(1));
        queuedTimeFake.RunNextCallback();

        queuedTimeFake.Advance(TimeSpan.FromMilliseconds(98));
        queuedTimeFake.RunNextCallback();

        // Уведомление по прежнему сроку допустимо, но новое пробуждение обязательно.
        var wakeup = await ReadWakeupAsync();
        if (wakeup < newDeadline)
            wakeup = await ReadWakeupAsync();
        Assert.Equal(newDeadline, wakeup);
    }
}
