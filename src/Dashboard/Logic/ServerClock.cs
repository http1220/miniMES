using System;

namespace Dashboard.Logic
{
    public sealed class ServerClock
    {
        private readonly object sync = new object();
        private DateTime? referenceUtc;
        private TimeSpan referenceMonotonic;

        public void Update(DateTime serverUtc, TimeSpan monotonic)
        {
            if (serverUtc.Kind != DateTimeKind.Utc)
                throw new ArgumentException("Server time must be UTC.", nameof(serverUtc));

            lock (sync)
            {
                if (referenceUtc.HasValue && monotonic < referenceMonotonic)
                    return;

                referenceUtc = serverUtc;
                referenceMonotonic = monotonic;
            }
        }

        public DateTime? Now(TimeSpan monotonic)
        {
            lock (sync)
            {
                if (!referenceUtc.HasValue)
                    return null;

                var projected = referenceUtc.Value + (monotonic - referenceMonotonic);
                return new DateTime(projected.Ticks - projected.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
            }
        }
    }
}
