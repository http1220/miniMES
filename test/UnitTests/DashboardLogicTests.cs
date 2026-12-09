using System;
using System.Collections.Generic;
using System.Threading;
using Dashboard.Logic;
using Xunit;

namespace UnitTests
{
    public class FailureCauseJudgeTests
    {
        [Fact]
        public void BeforeFirstStatus_IsChecking()
        {
            Assert.Equal(FailureCauses.Checking, FailureCauseJudge.Judge(null));
            Assert.False(FailureCauseJudge.IsCertificateFailure(null));
        }

        [Theory]
        [InlineData(ApiOutcome.Unauthorized, FailureCauses.AuthFailed)]
        [InlineData(ApiOutcome.Forbidden, FailureCauses.AuthFailed)]
        [InlineData(ApiOutcome.BadRequest, FailureCauses.ServerDown)]
        [InlineData(ApiOutcome.NotFound, FailureCauses.ServerDown)]
        [InlineData(ApiOutcome.Conflict, FailureCauses.ServerDown)]
        [InlineData(ApiOutcome.ServerError, FailureCauses.ServerDown)]
        [InlineData(ApiOutcome.DatabaseUnavailable, FailureCauses.ServerDown)]
        [InlineData(ApiOutcome.Timeout, FailureCauses.ServerDown)]
        [InlineData(ApiOutcome.ConnectionFailed, FailureCauses.ServerDown)]
        [InlineData(ApiOutcome.CertificateFailed, FailureCauses.ServerDown)]
        public void FailedStatus_HidesDatabaseAndCollectorCauses(ApiOutcome outcome, FailureCauses expected)
        {
            var result = new ApiResult<StatusDto>(outcome, new StatusDto
            {
                Database = "disconnected",
                Collector = "stopped"
            });

            Assert.Equal(expected, FailureCauseJudge.Judge(result));
            Assert.Equal(outcome == ApiOutcome.CertificateFailed, FailureCauseJudge.IsCertificateFailure(result));
        }

        [Theory]
        [InlineData("connected", "running", FailureCauses.None)]
        [InlineData("disconnected", "running", FailureCauses.DatabaseDown)]
        [InlineData("connected", "stopped", FailureCauses.CollectorStopped)]
        [InlineData("disconnected", "stopped", FailureCauses.DatabaseDown | FailureCauses.CollectorStopped)]
        [InlineData("checking", "checking", FailureCauses.Checking)]
        [InlineData("checking", "running", FailureCauses.Checking)]
        [InlineData("connected", "checking", FailureCauses.Checking)]
        [InlineData("disconnected", "checking", FailureCauses.DatabaseDown | FailureCauses.Checking)]
        [InlineData("checking", "stopped", FailureCauses.CollectorStopped | FailureCauses.Checking)]
        [InlineData("unknown", "running", FailureCauses.Checking)]
        [InlineData("connected", "unknown", FailureCauses.Checking)]
        [InlineData(null, null, FailureCauses.Checking)]
        public void SuccessfulStatus_CombinesIndependentCauses(string database, string collector, FailureCauses expected)
        {
            var result = new ApiResult<StatusDto>(ApiOutcome.Success, new StatusDto
            {
                Database = database,
                Collector = collector
            });

            Assert.Equal(expected, FailureCauseJudge.Judge(result));
            Assert.False(FailureCauseJudge.IsCertificateFailure(result));
        }
    }

    public class UiGapTrackerTests
    {
        [Fact]
        public void Tick_ReportsOneSecondGapInRegularInputSeries()
        {
            var reports = new List<UiGapWindowReport>();
            var tracker = new UiGapTracker(Ms(2000), reports.Add);
            var now = 0;
            tracker.Tick(Ms(now));
            foreach (var interval in new[] { 100, 100, 100, 1000, 100, 100, 100, 100, 100, 100, 100 })
            {
                now += interval;
                tracker.Tick(Ms(now));
            }

            AssertWindow(Assert.Single(reports), 0, 2000, 1000, 11);
            Assert.Equal(Ms(1000), tracker.OverallMax);
        }

        [Fact]
        public void Tick_AtExactBoundaryAssignsGapToNewWindow()
        {
            var reports = new List<UiGapWindowReport>();
            var tracker = new UiGapTracker(Ms(1000), reports.Add);
            tracker.Tick(Ms(50));
            tracker.Tick(Ms(150));
            tracker.Tick(Ms(1050));
            tracker.Tick(Ms(1150));
            tracker.Tick(Ms(2050));

            Assert.Collection(reports,
                window => AssertWindow(window, 50, 1050, 100, 2),
                window => AssertWindow(window, 1050, 2050, 900, 2));
        }

        [Fact]
        public void Tick_IgnoresDuplicateAndRegressingTimes()
        {
            var reports = new List<UiGapWindowReport>();
            var tracker = new UiGapTracker(Ms(1000), reports.Add);
            tracker.Tick(Ms(100));
            tracker.Tick(Ms(200));
            tracker.Tick(Ms(200));
            tracker.Tick(Ms(50));
            tracker.Tick(Ms(300));
            tracker.Flush();

            AssertWindow(Assert.Single(reports), 100, 300, 100, 3);
        }

        [Fact]
        public void Flush_ClosesAtLastTickOnceAndKeepsOverallMaximum()
        {
            var reports = new List<UiGapWindowReport>();
            var tracker = new UiGapTracker(Ms(1000), reports.Add);
            tracker.Flush();
            Assert.Empty(reports);

            tracker.Tick(Ms(100));
            tracker.Tick(Ms(300));
            tracker.Flush();
            tracker.Tick(Ms(300));
            tracker.Tick(Ms(200));
            tracker.Flush();
            tracker.Tick(Ms(5000));
            tracker.Flush();

            Assert.Collection(reports,
                window => AssertWindow(window, 100, 300, 200, 2),
                window => AssertWindow(window, 5000, 5000, 0, 1));
            Assert.Equal(Ms(200), tracker.OverallMax);
        }

        [Fact]
        public void Tick_MultiWindowGapSkipsEmptyWindowsAndBelongsToEndingTickWindow()
        {
            var reports = new List<UiGapWindowReport>();
            var tracker = new UiGapTracker(Ms(1000), reports.Add);
            tracker.Tick(Ms(100));
            tracker.Tick(Ms(200));
            tracker.Tick(Ms(3350));
            tracker.Tick(Ms(4100));

            Assert.Collection(reports,
                window => AssertWindow(window, 100, 1100, 100, 2),
                window => AssertWindow(window, 3100, 4100, 3150, 1));
            Assert.Equal(Ms(3150), tracker.OverallMax);
        }

        private static TimeSpan Ms(int milliseconds)
        {
            return TimeSpan.FromMilliseconds(milliseconds);
        }

        private static void AssertWindow(UiGapWindowReport actual, int start, int end, int max, int ticks)
        {
            Assert.Equal(Ms(start), actual.WindowStart);
            Assert.Equal(Ms(end), actual.WindowEnd);
            Assert.Equal(Ms(max), actual.MaxInterval);
            Assert.Equal(ticks, actual.TickCount);
        }
    }

    public class SkipIfBusyGateTests
    {
        [Fact]
        public void TryEnter_SkipsWhileHeldAndEntersAfterExit()
        {
            var gate = new SkipIfBusyGate();
            Assert.True(gate.TryEnter());
            Assert.False(gate.TryEnter());
            gate.Exit();
            Assert.True(gate.TryEnter());
            gate.Exit();
        }

        [Fact]
        public void Exit_ThrowsWhenNotHeld()
        {
            var gate = new SkipIfBusyGate();
            Assert.Throws<InvalidOperationException>(() => gate.Exit());
            Assert.True(gate.TryEnter());
            gate.Exit();
            Assert.Throws<InvalidOperationException>(() => gate.Exit());
        }

        [Fact]
        public void TryEnter_TwoThreadsHaveExactlyOneWinnerInEachOf100Rounds()
        {
            const int rounds = 100;
            var gate = new SkipIfBusyGate();
            var firstWins = new bool[rounds];
            var secondWins = new bool[rounds];
            using (var barrier = new Barrier(2))
            {
                var first = new Thread(() => Compete(gate, barrier, firstWins));
                var second = new Thread(() => Compete(gate, barrier, secondWins));
                first.Start();
                second.Start();
                first.Join();
                second.Join();
            }
            for (var round = 0; round < rounds; round++)
                Assert.NotEqual(firstWins[round], secondWins[round]);
        }

        private static void Compete(SkipIfBusyGate gate, Barrier barrier, bool[] wins)
        {
            for (var round = 0; round < wins.Length; round++)
            {
                barrier.SignalAndWait();
                wins[round] = gate.TryEnter();
                barrier.SignalAndWait();
                if (wins[round])
                    gate.Exit();
                barrier.SignalAndWait();
            }
        }
    }

    public class ServerClockTests
    {
        private static readonly DateTime Baseline = new DateTime(2026, 11, 24, 1, 2, 3, DateTimeKind.Utc);

        [Fact]
        public void Now_WithoutReferenceReturnsNull()
        {
            Assert.Null(new ServerClock().Now(TimeSpan.FromSeconds(1)));
        }

        [Fact]
        public void Now_AddsElapsedTimeBeforeTruncatingToMilliseconds()
        {
            var clock = new ServerClock();
            clock.Update(Baseline.AddTicks(6500), TimeSpan.FromSeconds(4));

            var now = clock.Now(TimeSpan.FromSeconds(6) + TimeSpan.FromTicks(5500)).Value;
            Assert.Equal(Baseline.AddSeconds(2).AddMilliseconds(1), now);
            Assert.Equal(DateTimeKind.Utc, now.Kind);
        }

        [Fact]
        public void Update_ReplacesReferenceAtLaterOrEqualMonotonicTime()
        {
            var clock = new ServerClock();
            clock.Update(Baseline, TimeSpan.Zero);
            clock.Update(Baseline.AddSeconds(20), TimeSpan.FromSeconds(2));
            Assert.Equal(Baseline.AddSeconds(21), clock.Now(TimeSpan.FromSeconds(3)));
            clock.Update(Baseline.AddSeconds(30), TimeSpan.FromSeconds(2));
            Assert.Equal(Baseline.AddSeconds(31), clock.Now(TimeSpan.FromSeconds(3)));
        }

        [Fact]
        public void Update_IgnoresRegressingMonotonicReference()
        {
            var clock = new ServerClock();
            clock.Update(Baseline, TimeSpan.FromSeconds(2));
            clock.Update(Baseline.AddSeconds(50), TimeSpan.FromSeconds(1));

            Assert.Equal(Baseline.AddSeconds(1), clock.Now(TimeSpan.FromSeconds(3)));
        }

        [Theory]
        [InlineData(DateTimeKind.Local)]
        [InlineData(DateTimeKind.Unspecified)]
        public void Update_RejectsNonUtcReference(DateTimeKind kind)
        {
            var clock = new ServerClock();
            Assert.Throws<ArgumentException>(() => clock.Update(DateTime.SpecifyKind(Baseline, kind), TimeSpan.Zero));
            Assert.Null(clock.Now(TimeSpan.Zero));
        }
    }
}
