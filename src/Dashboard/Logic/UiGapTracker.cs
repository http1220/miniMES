using System;

namespace Dashboard.Logic
{
    public sealed class UiGapTracker
    {
        private readonly TimeSpan windowLength;
        private readonly Action<UiGapWindowReport> report;
        private TimeSpan windowStart;
        private TimeSpan? lastTick;
        private TimeSpan maxInterval;
        private int tickCount;

        public UiGapTracker(TimeSpan windowLength, Action<UiGapWindowReport> report)
        {
            if (windowLength <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(windowLength));
            this.windowLength = windowLength;
            this.report = report ?? throw new ArgumentNullException(nameof(report));
        }

        public TimeSpan OverallMax { get; private set; }

        public void Tick(TimeSpan nowMonotonic)
        {
            if (nowMonotonic <= lastTick)
                return;

            if (tickCount == 0)
            {
                windowStart = nowMonotonic;
                lastTick = nowMonotonic;
                tickCount = 1;
                return;
            }

            var interval = nowMonotonic - lastTick.Value;
            var elapsed = nowMonotonic - windowStart;
            UiGapWindowReport closedWindow = null;
            if (elapsed >= windowLength)
            {
                closedWindow = new UiGapWindowReport(windowStart, windowStart + windowLength, maxInterval, tickCount);

                // Windows are half-open. Skip empty windows and assign the entire gap to the ending tick's window.
                windowStart = nowMonotonic - TimeSpan.FromTicks(elapsed.Ticks % windowLength.Ticks);
                maxInterval = TimeSpan.Zero;
                tickCount = 0;
            }

            lastTick = nowMonotonic;
            tickCount++;
            if (interval > maxInterval)
                maxInterval = interval;
            if (interval > OverallMax)
                OverallMax = interval;

            if (closedWindow != null)
                report(closedWindow);
        }

        public void Flush()
        {
            if (tickCount == 0)
                return;

            // The last observed tick closes a partial window. A later tick starts a new series.
            var closedWindow = new UiGapWindowReport(windowStart, lastTick.Value, maxInterval, tickCount);
            tickCount = 0;
            maxInterval = TimeSpan.Zero;
            report(closedWindow);
        }
    }

    public sealed class UiGapWindowReport
    {
        internal UiGapWindowReport(TimeSpan windowStart, TimeSpan windowEnd, TimeSpan maxInterval, int tickCount)
        {
            WindowStart = windowStart;
            WindowEnd = windowEnd;
            MaxInterval = maxInterval;
            TickCount = tickCount;
        }

        public TimeSpan WindowStart { get; }
        public TimeSpan WindowEnd { get; }
        public TimeSpan MaxInterval { get; }
        public int TickCount { get; }
    }
}
