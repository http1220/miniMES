using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Logic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace UnitTests
{
    public class DashboardHttpServerApiTests
    {
        private const string ExampleKey = "change-me-dashboard-http-test-key";
        private const string ServerTimeJson = @"""serverTimeUtc"":""2026-11-24T01:02:03.456Z""";
        private static readonly DateTime ServerTime = new DateTime(2026, 11, 24, 1, 2, 3, 456, DateTimeKind.Utc);

        [Fact]
        public async Task Status_ParsesStatesAndUtcHeartbeat()
        {
            var handler = Respond(200, "{" + ServerTimeJson + @",
                ""database"":""connected"",""collector"":""running"",""lastHeartbeatUtc"":""2026-11-24T01:02:02.123Z""}");
            using (var api = CreateApi(handler))
            {
                var result = await api.GetStatusAsync(CancellationToken.None);
                AssertSuccess(result);
                AssertUtc(ServerTime, result.Value.ServerTimeUtc);
                Assert.Equal("connected", result.Value.Database);
                Assert.Equal("running", result.Value.Collector);
                AssertUtc(ServerTime.AddMilliseconds(-1333), result.Value.LastHeartbeatUtc.Value);
                AssertRequest(handler, HttpMethod.Get, "/api/v1/status");
            }
        }

        [Fact]
        public async Task Equipment_ParsesSamplesAndMissingValues()
        {
            var handler = Respond(200, "{" + ServerTimeJson + @", ""equipment"":[
                {""equipmentId"":1,""name"":""Equipment 1"",""connection"":""connected"",""statusCode"":2,
                 ""temperature"":45.5,""vibration"":0.125,""lastSampleAtUtc"":""2026-11-24T01:02:03.456Z""},
                {""equipmentId"":2,""name"":""Equipment 2"",""connection"":""lost"",""statusCode"":null,
                 ""temperature"":null,""vibration"":null,""lastSampleAtUtc"":null}]}");
            using (var api = CreateApi(handler))
            {
                var result = await api.GetEquipmentLatestAsync(CancellationToken.None);
                AssertSuccess(result);
                AssertUtc(ServerTime, result.Value.ServerTimeUtc);
                Assert.Collection(result.Value.Equipment, item =>
                {
                    Assert.Equal(1, item.EquipmentId);
                    Assert.Equal("Equipment 1", item.Name);
                    Assert.Equal("connected", item.Connection);
                    Assert.Equal((byte)2, item.StatusCode);
                    Assert.Equal(45.5, item.Temperature);
                    Assert.Equal(0.125, item.Vibration);
                    AssertUtc(ServerTime, item.LastSampleAtUtc.Value);
                }, item =>
                {
                    Assert.Equal(2, item.EquipmentId);
                    Assert.Equal("lost", item.Connection);
                    Assert.Null(item.StatusCode);
                    Assert.Null(item.Temperature);
                    Assert.Null(item.Vibration);
                    Assert.Null(item.LastSampleAtUtc);
                });
                AssertRequest(handler, HttpMethod.Get, "/api/v1/equipment/latest");
            }
        }

        [Fact]
        public async Task Alarms_ParsesAcknowledgedAndUnacknowledgedEntries()
        {
            var handler = Respond(200, "{" + ServerTimeJson + @", ""alarms"":[
                {""alarmId"":42,""equipmentId"":1,""cause"":3,""raisedAtUtc"":""2026-11-24T01:02:03.456Z"",
                 ""acknowledgedAtUtc"":""2026-11-24T01:02:03.456Z"",""acknowledgedByUserId"":7,
                 ""acknowledgedByName"":""Operator"",""faultId"":5},
                {""alarmId"":41,""equipmentId"":2,""cause"":1,""raisedAtUtc"":""2026-11-24T01:02:01.456Z"",
                 ""acknowledgedAtUtc"":null,""acknowledgedByUserId"":null,""acknowledgedByName"":null,""faultId"":null}]}");
            using (var api = CreateApi(handler))
            {
                var result = await api.GetActiveAlarmsAsync(CancellationToken.None);
                AssertSuccess(result);
                AssertUtc(ServerTime, result.Value.ServerTimeUtc);
                Assert.Collection(result.Value.Alarms, alarm =>
                {
                    Assert.Equal(42, alarm.AlarmId);
                    Assert.Equal(1, alarm.EquipmentId);
                    Assert.Equal(3, alarm.Cause);
                    AssertUtc(ServerTime, alarm.RaisedAtUtc);
                    AssertUtc(ServerTime, alarm.AcknowledgedAtUtc.Value);
                    Assert.Equal(7, alarm.AcknowledgedByUserId);
                    Assert.Equal("Operator", alarm.AcknowledgedByName);
                    Assert.Equal(5, alarm.FaultId);
                }, alarm =>
                {
                    AssertUtc(ServerTime.AddSeconds(-2), alarm.RaisedAtUtc);
                    Assert.Null(alarm.AcknowledgedAtUtc);
                    Assert.Null(alarm.AcknowledgedByUserId);
                    Assert.Null(alarm.AcknowledgedByName);
                    Assert.Null(alarm.FaultId);
                });
                AssertRequest(handler, HttpMethod.Get, "/api/v1/alarms?active=true");
            }
        }

        [Fact]
        public async Task Users_UsesActiveQueryAndParsesUsers()
        {
            var handler = Respond(200, "{" + ServerTimeJson + @", ""users"":[{""userId"":7,""name"":""Operator""}]}");
            using (var api = CreateApi(handler))
            {
                var result = await api.GetActiveUsersAsync(CancellationToken.None);
                AssertSuccess(result);
                AssertUtc(ServerTime, result.Value.ServerTimeUtc);
                var user = Assert.Single(result.Value.Users);
                Assert.Equal(7, user.UserId);
                Assert.Equal("Operator", user.Name);
                AssertRequest(handler, HttpMethod.Get, "/api/v1/users?active=true");
            }
        }

        [Fact]
        public async Task Acknowledge_SendsUserIdAndParsesAcknowledgingUserId()
        {
            var handler = Respond(200, "{" + ServerTimeJson + @",
                ""acknowledgedBy"":7,""acknowledgedAtUtc"":""2026-11-24T01:02:03.456Z""}");
            using (var api = CreateApi(handler))
            {
                var result = await api.AcknowledgeAlarmAsync(42, 7, CancellationToken.None);
                AssertSuccess(result);
                AssertUtc(ServerTime, result.Value.ServerTimeUtc);
                AssertUtc(ServerTime, result.Value.AcknowledgedAtUtc);
                Assert.Equal(7, result.Value.AcknowledgedBy);
                AssertRequest(handler, HttpMethod.Post, "/api/v1/alarms/42/acknowledge");
                Assert.Equal("application/json", handler.RequestMediaType);
                Assert.True(JToken.DeepEquals(JObject.Parse(@"{""userId"":7}"), JObject.Parse(handler.RequestBody)));
            }
        }

        [Theory]
        [InlineData(400, ApiOutcome.BadRequest, "user_required")]
        [InlineData(401, ApiOutcome.Unauthorized, "unauthorized")]
        [InlineData(403, ApiOutcome.Forbidden, "forbidden")]
        [InlineData(404, ApiOutcome.NotFound, "not_found")]
        [InlineData(409, ApiOutcome.Conflict, "already_acknowledged")]
        [InlineData(500, ApiOutcome.ServerError, "internal")]
        [InlineData(502, ApiOutcome.ServerError, null)]
        [InlineData(503, ApiOutcome.DatabaseUnavailable, "database_unavailable")]
        public async Task Failures_ClassifyStatusAndKeepFullBodyOnlyFor400And409(int status,
            ApiOutcome outcome, string errorCode)
        {
            var body = new JObject();
            if (errorCode != null)
                body["error"] = errorCode;
            if (status == 409)
                body["acknowledgedBy"] = 7;
            var handler = Respond(status, body.ToString());
            using (var api = CreateApi(handler))
            {
                var result = await api.AcknowledgeAlarmAsync(42, 0, CancellationToken.None);
                Assert.Equal(outcome, result.Outcome);
                Assert.Equal((HttpStatusCode)status, result.Status);
                Assert.Equal(errorCode, result.ErrorCode);
                Assert.Null(result.Value);
                if (status == 400 || status == 409)
                    Assert.True(JToken.DeepEquals(body, result.ErrorBody));
                else
                    Assert.Null(result.ErrorBody);
            }
        }

        [Theory]
        [InlineData(200, "{}")]
        [InlineData(200, "null")]
        [InlineData(200, "{")]
        [InlineData(200, @"{""serverTimeUtc"":""invalid""}")]
        [InlineData(500, "<html>")]
        public async Task InvalidPayload_ReturnsServerErrorWithStatus(int status, string body)
        {
            using (var api = CreateApi(Respond(status, body)))
            {
                var result = await api.GetStatusAsync(CancellationToken.None);
                Assert.Equal(ApiOutcome.ServerError, result.Outcome);
                Assert.Equal((HttpStatusCode)status, result.Status);
                Assert.Null(result.ErrorCode);
                Assert.Null(result.ErrorBody);
            }
        }

        [Fact]
        public async Task DateFields_NormalizeOffsetToUtcAndAllowNullHeartbeat()
        {
            var handler = Respond(200, @"{""serverTimeUtc"":""2026-11-24T10:02:03.456+09:00"",
                ""database"":""checking"",""collector"":""checking"",""lastHeartbeatUtc"":null}");
            using (var api = CreateApi(handler))
            {
                var result = await api.GetStatusAsync(CancellationToken.None);
                AssertSuccess(result);
                AssertUtc(ServerTime, result.Value.ServerTimeUtc);
                Assert.Null(result.Value.LastHeartbeatUtc);
            }
        }

        [Fact]
        public async Task ReflectedKey_IsAbsentFromResultIncludingErrorFields()
        {
            var reflectedKey = ExampleKey.Replace("change", "\\u0063hange");
            var handler = Respond(409, @"{""error"":""" + reflectedKey + @""",""detail"":{""key"":""" + reflectedKey + @"""}}");
            using (var api = CreateApi(handler))
            {
                var result = await api.AcknowledgeAlarmAsync(42, 7, CancellationToken.None);
                Assert.Equal(ApiOutcome.Conflict, result.Outcome);
                Assert.DoesNotContain(ExampleKey, api.ToString());
                Assert.DoesNotContain(ExampleKey, result.ToString());
                Assert.DoesNotContain(ExampleKey, JsonConvert.SerializeObject(result));
                Assert.Null(result.ErrorCode);
                Assert.Null(result.ErrorBody);
            }
        }

        [Fact]
        public void InvalidHeader_DoesNotExposeKeyInException()
        {
            var error = Assert.Throws<ArgumentException>(() =>
                new HttpServerApi(new Uri("https://dashboard.example.test"), ExampleKey + "\r\n",
                    TimeSpan.FromSeconds(1)));
            Assert.DoesNotContain(ExampleKey, error.ToString());
        }

        [Fact]
        public async Task DeadlineCancellation_ReturnsTimeout()
        {
            var handler = new RecordingHandler(WaitUntilCanceledAsync);
            using (var api = CreateApi(handler, TimeSpan.FromMilliseconds(100)))
            {
                var result = await api.GetStatusAsync(CancellationToken.None);
                Assert.Equal(ApiOutcome.Timeout, result.Outcome);
                Assert.Null(result.Status);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task TransportFailure_ClassifiesConnectionAndCertificateErrors(bool certificate)
        {
            var error = certificate
                ? new HttpRequestException(ExampleKey, new AuthenticationException(ExampleKey))
                : new HttpRequestException(ExampleKey, new WebException(ExampleKey, WebExceptionStatus.ConnectFailure));
            using (var api = CreateApi(new RecordingHandler(token => Task.FromException<HttpResponseMessage>(error))))
            {
                var result = await api.GetStatusAsync(CancellationToken.None);
                Assert.Equal(certificate ? ApiOutcome.CertificateFailed : ApiOutcome.ConnectionFailed, result.Outcome);
                Assert.Null(result.Status);
                Assert.DoesNotContain(ExampleKey, JsonConvert.SerializeObject(result));
            }
        }

        [Fact]
        public async Task CallerCancellation_PropagatesOperationCanceledException()
        {
            var handler = new RecordingHandler(WaitUntilCanceledAsync);
            using (var caller = new CancellationTokenSource())
            using (var api = CreateApi(handler))
            {
                var request = api.GetStatusAsync(caller.Token);
                Assert.Equal("/api/v1/status", handler.RequestPath);
                caller.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
            }
        }

        private static async Task<HttpResponseMessage> WaitUntilCanceledAsync(CancellationToken token)
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        }

        private static void AssertSuccess<T>(ApiResult<T> result)
        {
            Assert.Equal(ApiOutcome.Success, result.Outcome);
            Assert.Equal(HttpStatusCode.OK, result.Status);
            Assert.Null(result.ErrorCode);
            Assert.Null(result.ErrorBody);
        }

        private static void AssertUtc(DateTime expected, DateTime actual)
        {
            Assert.Equal(expected, actual);
            Assert.Equal(DateTimeKind.Utc, actual.Kind);
        }

        private static void AssertRequest(RecordingHandler handler, HttpMethod method, string path)
        {
            Assert.Equal(method, handler.RequestMethod);
            Assert.Equal(path, handler.RequestPath);
            Assert.Equal(ExampleKey, handler.RequestApiKey);
        }

        private static HttpServerApi CreateApi(RecordingHandler handler, TimeSpan? timeout = null)
        {
            return new HttpServerApi(new Uri("https://dashboard.example.test/prefix/"), ExampleKey,
                timeout ?? TimeSpan.FromSeconds(5), handler);
        }

        private static RecordingHandler Respond(int status, string body)
        {
            return new RecordingHandler(token => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            }));
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly Func<CancellationToken, Task<HttpResponseMessage>> respond;

            public RecordingHandler(Func<CancellationToken, Task<HttpResponseMessage>> respond)
            {
                this.respond = respond;
            }

            public HttpMethod RequestMethod { get; private set; }
            public string RequestPath { get; private set; }
            public string RequestApiKey { get; private set; }
            public string RequestBody { get; private set; }
            public string RequestMediaType { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestMethod = request.Method;
                RequestPath = request.RequestUri.PathAndQuery;
                RequestApiKey = request.Headers.GetValues("X-Api-Key").Single();
                if (request.Content != null)
                {
                    RequestBody = await request.Content.ReadAsStringAsync();
                    RequestMediaType = request.Content.Headers.ContentType.MediaType;
                }
                return await respond(cancellationToken);
            }
        }
    }
}
