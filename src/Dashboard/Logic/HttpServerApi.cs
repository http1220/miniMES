using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace Dashboard.Logic
{
    public sealed class HttpServerApi : IServerApi, IDisposable
    {
        private const string ApiPath = "/api/v1/";
        private readonly HttpClient client;
        private readonly TimeSpan requestTimeout;
        private readonly string apiKey;
        private readonly string escapedApiKey;

        private static readonly JsonSerializerSettings ResponseSettings = new JsonSerializerSettings
        {
            DateParseHandling = DateParseHandling.None,
            Converters =
            {
                new IsoDateTimeConverter
                {
                    Culture = CultureInfo.InvariantCulture,
                    DateTimeStyles = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
                }
            }
        };

        public HttpServerApi(Uri baseUrl, string apiKey, TimeSpan requestTimeout, HttpMessageHandler handler = null)
        {
            if (baseUrl == null || !baseUrl.IsAbsoluteUri || baseUrl.Scheme != Uri.UriSchemeHttps
                || string.IsNullOrEmpty(baseUrl.Host))
                throw new ArgumentException("Server base URL must be absolute HTTPS with a host.", nameof(baseUrl));
            if (string.IsNullOrWhiteSpace(apiKey) || apiKey.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new ArgumentException("API key is invalid as an HTTP header.", nameof(apiKey));
            if (requestTimeout <= TimeSpan.Zero || requestTimeout.TotalMilliseconds > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(requestTimeout));

            this.requestTimeout = requestTimeout;
            this.apiKey = apiKey;
            var quotedKey = JsonConvert.ToString(apiKey);
            escapedApiKey = quotedKey.Substring(1, quotedKey.Length - 2);

            client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false });
            try
            {
                client.BaseAddress = baseUrl;
                client.Timeout = Timeout.InfiniteTimeSpan;
                client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
            }
            catch (FormatException)
            {
                client.Dispose();
                throw new ArgumentException("API key is invalid as an HTTP header.", nameof(apiKey));
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        public Task<ApiResult<StatusDto>> GetStatusAsync(CancellationToken cancellationToken)
        {
            return SendAsync<StatusDto>(HttpMethod.Get, "status", null, cancellationToken);
        }

        public Task<ApiResult<EquipmentLatestDto>> GetEquipmentLatestAsync(CancellationToken cancellationToken)
        {
            return SendAsync<EquipmentLatestDto>(HttpMethod.Get, "equipment/latest", null, cancellationToken);
        }

        public Task<ApiResult<AlarmsDto>> GetActiveAlarmsAsync(CancellationToken cancellationToken)
        {
            return SendAsync<AlarmsDto>(HttpMethod.Get, "alarms?active=true", null, cancellationToken);
        }

        public Task<ApiResult<UsersDto>> GetActiveUsersAsync(CancellationToken cancellationToken)
        {
            return SendAsync<UsersDto>(HttpMethod.Get, "users?active=true", null, cancellationToken);
        }

        public Task<ApiResult<AcknowledgeDto>> AcknowledgeAlarmAsync(int alarmId, int userId,
            CancellationToken cancellationToken)
        {
            var path = "alarms/" + alarmId.ToString(CultureInfo.InvariantCulture) + "/acknowledge";
            return SendAsync<AcknowledgeDto>(HttpMethod.Post, path, new { userId }, cancellationToken);
        }

        public Task<ApiResult<FaultsDto>> GetFaultsAsync(string status, CancellationToken ct) =>
            SendAsync<FaultsDto>(HttpMethod.Get, "faults" + (string.IsNullOrEmpty(status) ? "" : "?status=" + Uri.EscapeDataString(status)), null, ct);
        public Task<ApiResult<FaultDto>> GetFaultAsync(int id, CancellationToken ct) =>
            SendAsync<FaultDto>(HttpMethod.Get, "faults/" + id.ToString(CultureInfo.InvariantCulture), null, ct);
        public Task<ApiResult<FaultWriteDto>> RegisterFaultAsync(int alarmId, int category, string cause, string action, CancellationToken ct) =>
            SendAsync<FaultWriteDto>(HttpMethod.Post, "alarms/" + alarmId.ToString(CultureInfo.InvariantCulture) + "/fault",
                new { causeCategory = category, causeText = cause, actionText = action }, ct);
        public Task<ApiResult<FaultWriteDto>> TransitionFaultAsync(int id, int userId, string expectedStatus, string newStatus, string reason, string recoveredAtUtc, CancellationToken ct) =>
            SendAsync<FaultWriteDto>(HttpMethod.Post, "faults/" + id.ToString(CultureInfo.InvariantCulture) + "/transitions",
                new { userId, expectedStatus, newStatus, reason, recoveredAtUtc }, ct);
        public Task<ApiResult<FaultWriteDto>> SaveFaultTextsAsync(int id, string version, int category, string cause, string action, CancellationToken ct) =>
            SendAsync<FaultWriteDto>(HttpMethod.Put, "faults/" + id.ToString(CultureInfo.InvariantCulture) + "/texts",
                new { expectedVersion = version, causeCategory = category, causeText = cause, actionText = action }, ct);
        private static string PeriodQuery(string fromUtc, string toUtc) =>
            "?fromUtc=" + Uri.EscapeDataString(fromUtc) + "&toUtc=" + Uri.EscapeDataString(toUtc);
        public Task<ApiResult<MetricsDto>> GetMetricsAsync(string fromUtc, string toUtc, CancellationToken ct) =>
            SendAsync<MetricsDto>(HttpMethod.Get, "metrics" + PeriodQuery(fromUtc, toUtc), null, ct);
        public Task<ApiResult<SystemAvailabilityDto>> GetSystemAvailabilityAsync(int id, string fromUtc, string toUtc, CancellationToken ct) =>
            SendAsync<SystemAvailabilityDto>(HttpMethod.Get, "systems/" + id.ToString(CultureInfo.InvariantCulture) + "/availability" + PeriodQuery(fromUtc, toUtc), null, ct);

        private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string path, object payload,
            CancellationToken cancellationToken) where T : class
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (var request = new HttpRequestMessage(method, new Uri(ApiPath + path, UriKind.Relative)))
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                if (payload != null)
                    request.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");

                deadline.CancelAfter(requestTimeout);
                try
                {
                    // Buffer the response under the same deadline as the request.
                    using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead,
                        deadline.Token).ConfigureAwait(false))
                    {
                        var result = await ReadResultAsync<T>(response).ConfigureAwait(false);
                        deadline.Token.ThrowIfCancellationRequested();
                        return result;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException) when (deadline.IsCancellationRequested)
                {
                    return new ApiResult<T>(ApiOutcome.Timeout);
                }
                catch (Exception error) when (error is HttpRequestException || error is WebException
                    || error is AuthenticationException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (deadline.IsCancellationRequested)
                        return new ApiResult<T>(ApiOutcome.Timeout);
                    return new ApiResult<T>(IsCertificateFailure(error)
                        ? ApiOutcome.CertificateFailed
                        : ApiOutcome.ConnectionFailed);
                }
            }
        }

        private async Task<ApiResult<T>> ReadResultAsync<T>(HttpResponseMessage response) where T : class
        {
            var status = response.StatusCode;
            try
            {
                var body = response.Content == null
                    ? null
                    : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    var value = body == null ? null : JsonConvert.DeserializeObject<T>(body, ResponseSettings);
                    return value == null ? new ApiResult<T>(ApiOutcome.ServerError, status: status)
                        : new ApiResult<T>(ApiOutcome.Success, value, status: status);
                }

                var document = body == null ? null : JsonConvert.DeserializeObject<JObject>(body, ResponseSettings);
                if (document != null)
                {
                    // Check the parsed body as well so escaped characters cannot hide a reflected key.
                    var normalized = document.ToString(Formatting.None);
                    var error = document["error"];
                    var code = error?.Type == JTokenType.String ? (string)error : null;
                    if (normalized.IndexOf(apiKey, StringComparison.Ordinal) < 0
                        && normalized.IndexOf(escapedApiKey, StringComparison.Ordinal) < 0
                        && (code == null || code.IndexOf(apiKey, StringComparison.Ordinal) < 0))
                    {
                        return new ApiResult<T>(Classify(status), errorCode: code,
                            errorBody: status == HttpStatusCode.BadRequest || status == HttpStatusCode.Conflict
                                ? document : null, status: status);
                    }
                }
            }
            catch (Exception error) when (error is JsonException || error is FormatException
                || error is InvalidOperationException)
            {
                // Malformed JSON or an unsupported charset does not change a known HTTP error status.
            }
            return new ApiResult<T>(Classify(status), status: status);
        }

        private static ApiOutcome Classify(HttpStatusCode status)
        {
            switch (status)
            {
                case HttpStatusCode.BadRequest: return ApiOutcome.BadRequest;
                case HttpStatusCode.Unauthorized: return ApiOutcome.Unauthorized;
                case HttpStatusCode.Forbidden: return ApiOutcome.Forbidden;
                case HttpStatusCode.NotFound: return ApiOutcome.NotFound;
                case HttpStatusCode.Conflict: return ApiOutcome.Conflict;
                case HttpStatusCode.ServiceUnavailable: return ApiOutcome.DatabaseUnavailable;
                default: return ApiOutcome.ServerError;
            }
        }

        private static bool IsCertificateFailure(Exception error)
        {
            for (var current = error; current != null; current = current.InnerException)
            {
                if (current is AuthenticationException ||
                    current is WebException web && (web.Status == WebExceptionStatus.TrustFailure
                        || web.Status == WebExceptionStatus.SecureChannelFailure))
                    return true;
            }
            return false;
        }

        public void Dispose()
        {
            client.Dispose();
        }
    }
}
