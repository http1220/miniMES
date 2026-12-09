using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Logic;
using Newtonsoft.Json.Linq;
using Xunit;

namespace UnitTests
{
    public class DashboardFaultViewRulesTests
    {
        [Theory]
        [InlineData("registered")]
        [InlineData("in_progress")]
        [InlineData("closed")]
        [InlineData("cancelled")]
        public void Status_RoundTrips(string value) => Assert.Equal(value, FaultViewRules.StatusCode(FaultViewRules.ParseStatus(value)));
        [Fact]
        public void KstAndWireTime_PreserveMillisecondsAcrossDateBoundary()
        {
            var utc = FaultViewRules.KstToUtc(new DateTime(2026, 12, 9, 0, 0, 0, 120));
            Assert.Equal(DateTimeKind.Utc, utc.Kind);
            Assert.Equal("2026-12-08T15:00:00.120Z", FaultViewRules.UtcText(utc));
        }
        [Fact]
        public void Period_RequiresServerTimeAndRejectsFutureAndOver14Days()
        {
            var now = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
            Assert.Null(FaultViewRules.ValidatePeriod(now.AddDays(-14), now, now));
            Assert.NotNull(FaultViewRules.ValidatePeriod(now.AddDays(-14).AddMilliseconds(-1), now, now));
            Assert.NotNull(FaultViewRules.ValidatePeriod(now, now.AddMilliseconds(1), now));
            Assert.NotNull(FaultViewRules.ValidatePeriod(now, now, now));
            Assert.NotNull(FaultViewRules.ValidatePeriod(now.AddHours(-1), now, null));
        }
        [Fact]
        public void Unavailable_IsNotDisplayedAsZero()
        {
            Assert.Contains("고장 없음", FaultViewRules.MetricText(null, new UnavailableDto { Reason = "no_faults" }));
            Assert.Equal("0.00%", FaultViewRules.MetricText(0, null, true));
        }
        [Fact]
        public void Conflict_InformsUserAndPreservesInput()
        {
            Assert.Contains("입력은 보존", FaultViewRules.ResultMessage(new ApiResult<FaultWriteDto>(ApiOutcome.Conflict, errorCode: "version_conflict")));
        }
        [Fact]
        public async Task FaultList_ParsesRowsWithoutPerRowServerTime()
        {
            using (var api = Create(new Handler((request, body) =>
            {
                Assert.Equal("/api/v1/faults?status=in_progress", request.RequestUri.PathAndQuery);
                return "{\"serverTimeUtc\":\"2026-12-09T00:00:00.000Z\",\"faults\":[{\"faultId\":3,\"status\":\"in_progress\",\"version\":\"AAAAAAAAAAE=\"}]}";
            })))
            {
                var result = await api.GetFaultsAsync("in_progress", CancellationToken.None);
                Assert.Equal(ApiOutcome.Success, result.Outcome);
                Assert.Equal(3, result.Value.Faults[0].FaultId);
            }
        }
        [Fact]
        public async Task Save_PreservesBase64VersionAndUsesPut()
        {
            using (var api = Create(new Handler((request, body) =>
            {
                Assert.Equal(HttpMethod.Put, request.Method);
                Assert.Equal("/api/v1/faults/3/texts", request.RequestUri.AbsolutePath);
                var json = JObject.Parse(body);
                Assert.Equal("AAAAAAAAAAE=", (string)json["expectedVersion"]);
                Assert.Equal("원인", (string)json["causeText"]);
                Assert.Equal(6, (int)json["causeCategory"]);
                Assert.Null(json["userId"]);
                return Success;
            }))) await api.SaveFaultTextsAsync(3, "AAAAAAAAAAE=", 6, "원인", "조치", CancellationToken.None);
        }
        [Fact]
        public async Task Transition_UsesExactUtcStringAndExpectedState()
        {
            using (var api = Create(new Handler((request, body) =>
            {
                var json = JObject.Parse(body);
                Assert.Contains("2026-12-09T00:00:00.120Z", body);
                Assert.Equal("in_progress", (string)json["expectedStatus"]);
                Assert.Equal(2, (int)json["userId"]);
                return Success;
            }))) await api.TransitionFaultAsync(3, 2, "in_progress", "closed", null, "2026-12-09T00:00:00.120Z", CancellationToken.None);
        }
        [Fact]
        public async Task Registration_SendsCategoryAndTextsWithoutWorkerOrVersion()
        {
            using (var api = Create(new Handler((request, body) =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("/api/v1/alarms/8/fault", request.RequestUri.AbsolutePath);
                var json = JObject.Parse(body);
                Assert.Equal(2, (int)json["causeCategory"]);
                Assert.Null(json["userId"]);
                Assert.Null(json["expectedVersion"]);
                return Success;
            }))) await api.RegisterFaultAsync(8, 2, "재료", "교체", CancellationToken.None);
        }
        [Fact]
        public async Task Metrics_UsesUtcPeriodAndParsesUnavailableValues()
        {
            using (var api = Create(new Handler((request, body) =>
            {
                var query = Uri.UnescapeDataString(request.RequestUri.Query);
                Assert.Contains("fromUtc=2026-12-08T00:00:00.000Z", query);
                Assert.Contains("toUtc=2026-12-09T00:00:00.000Z", query);
                return "{\"serverTimeUtc\":\"2026-12-09T00:00:00.000Z\",\"equipment\":[{\"equipmentId\":1,\"mtbfSeconds\":null,\"unavailable\":{\"mtbf\":{\"reason\":\"no_faults\"}}}]}";
            })))
            {
                var result = await api.GetMetricsAsync("2026-12-08T00:00:00.000Z", "2026-12-09T00:00:00.000Z", CancellationToken.None);
                Assert.Equal(ApiOutcome.Success, result.Outcome);
                Assert.Null(result.Value.Equipment[0].MtbfSeconds);
                Assert.Equal("no_faults", result.Value.Equipment[0].Unavailable.Mtbf.Reason);
            }
        }
        [Fact]
        public async Task SystemAvailability_UsesSelectedSystemId()
        {
            using (var api = Create(new Handler((request, body) =>
            {
                Assert.Equal("/api/v1/systems/12/availability", request.RequestUri.AbsolutePath);
                return "{\"serverTimeUtc\":\"2026-12-09T00:00:00.000Z\",\"systemId\":12,\"availability\":null,\"unavailable\":{\"reason\":\"structure_error\"}}";
            })))
            {
                var result = await api.GetSystemAvailabilityAsync(12, "from", "to", CancellationToken.None);
                Assert.Equal(ApiOutcome.Success, result.Outcome);
                Assert.Equal("structure_error", result.Value.Unavailable.Reason);
            }
        }
        private const string Success = "{\"serverTimeUtc\":\"2026-12-09T00:00:00.000Z\",\"version\":\"AAAAAAAAAAI=\"}";
        private static HttpServerApi Create(HttpMessageHandler handler) => new HttpServerApi(new Uri("https://localhost:5443"), "change-me-dashboard-unit-test-key", TimeSpan.FromSeconds(5), handler);
        private sealed class Handler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, string, string> respond;
            public Handler(Func<HttpRequestMessage, string, string> respond) { this.respond = respond; }
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var body = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(respond(request, body), Encoding.UTF8, "application/json") };
            }
        }
    }
}
