using System.Net;
using Newtonsoft.Json.Linq;

namespace Dashboard.Logic
{
    public enum ApiOutcome
    {
        Success,
        BadRequest,
        Unauthorized,
        Forbidden,
        NotFound,
        Conflict,
        ServerError,
        DatabaseUnavailable,
        Timeout,
        ConnectionFailed,
        CertificateFailed
    }

    public sealed class ApiResult<T>
    {
        public ApiResult(ApiOutcome outcome, T value = default(T), string errorCode = null,
            JObject errorBody = null, HttpStatusCode? status = null)
        {
            Outcome = outcome;
            Value = value;
            ErrorCode = errorCode;
            ErrorBody = errorBody;
            Status = status;
        }

        public ApiOutcome Outcome { get; }
        public T Value { get; }
        public string ErrorCode { get; }
        public JObject ErrorBody { get; }
        public HttpStatusCode? Status { get; }
    }
}
