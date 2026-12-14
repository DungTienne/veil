namespace Veil.App.Tests.ViewModels.Rules;

/// <summary>A clock whose timers fire only when the test moves it forward (the Microsoft fake is not in the package list).</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private long _now;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>Gets the number of timers that are waiting.</summary>
    public int PendingTimers
    {
        get
        {
            lock (_timers)
            {
                return _timers.Count(timer => timer.IsArmed);
            }
        }
    }

    /// <inheritdoc />
    public override long GetTimestamp() => Interlocked.Read(ref _now);

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        lock (_timers)
        {
            _timers.Add(timer);
        }

        timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>Moves the clock forward and runs the timers that fall due, earliest first.</summary>
    /// <param name="amount">How far to move it.</param>
    public void Advance(TimeSpan amount)
    {
        long target = GetTimestamp() + amount.Ticks;
        while (true)
        {
            ManualTimer? next;
            lock (_timers)
            {
                next = _timers.Where(timer => timer.IsArmed && timer.DueAt <= target).MinBy(timer => timer.DueAt);
            }

            if (next is null)
            {
                break;
            }

            Interlocked.Exchange(ref _now, Math.Max(GetTimestamp(), next.DueAt));
            next.Fire();
        }

        Interlocked.Exchange(ref _now, target);
    }

    private void Remove(ManualTimer timer)
    {
        lock (_timers)
        {
            _timers.Remove(timer);
        }
    }

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        private long _period = Timeout.Infinite;

        public bool IsArmed { get; private set; }

        public long DueAt { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                IsArmed = false;
                return true;
            }

            IsArmed = true;
            DueAt = owner.GetTimestamp() + dueTime.Ticks;
            _period = period == Timeout.InfiniteTimeSpan ? Timeout.Infinite : period.Ticks;
            return true;
        }

        public void Fire()
        {
            if (_period == Timeout.Infinite)
            {
                IsArmed = false;
            }
            else
            {
                DueAt += _period;
            }

            callback(state);
        }

        public void Dispose()
        {
            IsArmed = false;
            owner.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
