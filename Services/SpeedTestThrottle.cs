namespace ClassIslandWeather.Services;

/// <summary>
/// 测速频率限制：所有带认证/无认证测速共享同一个 5 秒冷却时间。
/// 冷却从一次测速返回结果后开始计时，而不是从开始请求时计时。
/// </summary>
public sealed class SpeedTestThrottle
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly object _sync = new();
    private DateTimeOffset _lastCompletedAt = DateTimeOffset.MinValue;
    private bool _isRunning;

    /// <summary>
    /// 尝试开始一次测速。
    /// </summary>
    public bool TryBegin(out TimeSpan remaining, out bool alreadyRunning)
    {
        lock (_sync)
        {
            alreadyRunning = _isRunning;
            if (_isRunning)
            {
                remaining = TimeSpan.Zero;
                return false;
            }

            var elapsed = DateTimeOffset.Now - _lastCompletedAt;
            if (elapsed < Interval)
            {
                remaining = Interval - elapsed;
                return false;
            }

            _isRunning = true;
            remaining = TimeSpan.Zero;
            return true;
        }
    }

    /// <summary>测速返回结果后调用，开始计算 5 秒冷却。</summary>
    public void Complete()
    {
        lock (_sync)
        {
            _isRunning = false;
            _lastCompletedAt = DateTimeOffset.Now;
        }
    }

    public static string BuildLimitMessage(TimeSpan remaining, bool alreadyRunning) =>
        alreadyRunning
            ? "已有测速任务正在运行，请等待完成后再试。"
            : $"测速过于频繁，请等待 {Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds))} 秒后再试。";

    public bool IsRunning
    {
        get
        {
            lock (_sync)
                return _isRunning;
        }
    }
}
