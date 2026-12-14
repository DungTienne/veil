namespace Veil.App.Tests.ViewModels.Review;

/// <summary>
/// A clock that only moves when the test says so: timers fire when <see cref="Advance"/> passes their due time. The
/// Microsoft fake is not in the package list; <c>Task.Delay</c> with a time provider needs timers, which the small clock of
/// the clean files tests does not have.
/// </summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly Lock _lock = new();
    private readonly List<ManualTimer> _timers = [];
    private long _ticks;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override long GetTimestamp()
    {
        lock (_lock)
        {
            return _ticks;
        }
    }

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>Moves the clock forward and runs the timers that become due, on the calling thread.</summary>
    /// <param name="amount">How far to move the clock.</param>
    public void Advance(TimeSpan amount)
    {
        long target;
        lock (_lock)
        {
            target = _ticks + amount.Ticks;
        }

        while (true)
        {
            ManualTimer? due;
            lock (_lock)
            {
                due = _timers.Where(timer => timer.DueTicks is { } ticks && ticks <= target).MinBy(timer => timer.DueTicks);
                if (due is null)
                {
                    _ticks = target;
                    return;
                }

                _ticks = Math.Max(_ticks, due.DueTicks!.Value);
                due.Fired();
            }

            due.Run();
        }
    }

    private void Register(ManualTimer timer)
    {
        lock (_lock)
        {
            if (!_timers.Contains(timer))
            {
                _timers.Add(timer);
            }
        }
    }

    private void Unregister(ManualTimer timer)
    {
        lock (_lock)
        {
            _timers.Remove(timer);
        }
    }

    private long Now()
    {
        lock (_lock)
        {
            return _ticks;
        }
    }

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan _period = Timeout.InfiniteTimeSpan;

        public long? DueTicks { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _period = period;
            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                DueTicks = null;
                owner.Unregister(this);
                return true;
            }

            DueTicks = owner.Now() + dueTime.Ticks;
            owner.Register(this);
            return true;
        }

        // Called with the lock held: a periodic timer is due again, a one-shot timer is done.
        public void Fired()
        {
            if (_period == Timeout.InfiniteTimeSpan || _period == TimeSpan.Zero)
            {
                DueTicks = null;
                owner.Unregister(this);
            }
            else
            {
                DueTicks += _period.Ticks;
            }
        }

        public void Run() => callback(state);

        public void Dispose() => owner.Unregister(this);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
