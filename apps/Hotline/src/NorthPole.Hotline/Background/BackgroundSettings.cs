namespace NorthPole.Hotline.Background;

/// <summary>
/// The background report settings that the presenters can change while the app runs. They start
/// from <see cref="HotlineOptions"/> and return to it when the app restarts.
/// </summary>
public sealed class BackgroundSettings
{
    private readonly Lock _lock = new();
    private bool _isEnabled;
    private ReportDelayRange _delayRange;
    private TaskCompletionSource _changed = NewChangeSource();

    public BackgroundSettings(bool isEnabled, ReportDelayRange delayRange)
    {
        ArgumentNullException.ThrowIfNull(delayRange);

        _isEnabled = isEnabled;
        _delayRange = delayRange;
    }

    public bool IsEnabled
    {
        get
        {
            lock (_lock)
            {
                return _isEnabled;
            }
        }
    }

    public ReportDelayRange DelayRange
    {
        get
        {
            lock (_lock)
            {
                return _delayRange;
            }
        }
    }

    /// <summary>
    /// Returns a task that completes at the next change. Get the task before reading the
    /// settings, so a change between the read and the wait is not missed.
    /// </summary>
    public Task WaitForChange()
    {
        lock (_lock)
        {
            return _changed.Task;
        }
    }

    /// <summary>Starts the background reports. Does nothing when they already run.</summary>
    public void Start() => Change(() => _isEnabled = true);

    /// <summary>Stops the background reports. Does nothing when they are already stopped.</summary>
    public void Stop() => Change(() => _isEnabled = false);

    /// <summary>Changes the delay between two background reports.</summary>
    public void SetDelayRange(ReportDelayRange delayRange)
    {
        ArgumentNullException.ThrowIfNull(delayRange);

        Change(() => _delayRange = delayRange);
    }

    private void Change(Action change)
    {
        TaskCompletionSource changed;
        lock (_lock)
        {
            change();
            changed = _changed;
            _changed = NewChangeSource();
        }

        changed.SetResult();
    }

    // Continuations run asynchronously, so a waiting loop never runs inside the lock or on the
    // request thread that made the change.
    private static TaskCompletionSource NewChangeSource() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
