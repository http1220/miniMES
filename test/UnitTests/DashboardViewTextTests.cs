using System;
using Dashboard.Logic;
using Newtonsoft.Json.Linq;
using Xunit;

namespace UnitTests
{
    public class DashboardViewTextTests
    {
        [Theory]
        [InlineData(FailureCauses.None, false, "")]
        [InlineData(FailureCauses.ServerDown, false, "Server 연결 끊김")]
        [InlineData(FailureCauses.ServerDown, true, "Server 연결 끊김 (인증서 오류)")]
        [InlineData(FailureCauses.AuthFailed, false, "인증 실패 (설정 확인)")]
        [InlineData(FailureCauses.DatabaseDown, false, "DB 연결 끊김")]
        [InlineData(FailureCauses.CollectorStopped, false, "수집기 정지")]
        [InlineData(FailureCauses.Checking, true, "확인 중")]
        [InlineData(FailureCauses.ServerDown | FailureCauses.AuthFailed | FailureCauses.DatabaseDown |
            FailureCauses.CollectorStopped | FailureCauses.Checking, false,
            "Server 연결 끊김 · 인증 실패 (설정 확인) · DB 연결 끊김 · 수집기 정지 · 확인 중")]
        public void CauseText_UsesRequestedPhrasesAndOrder(FailureCauses causes, bool certificateFailure, string expected)
        {
            Assert.Equal(expected, ViewText.CauseText(causes, certificateFailure));
        }

        [Theory]
        [InlineData((byte)0, "정지")]
        [InlineData((byte)1, "가동")]
        [InlineData((byte)2, "이상")]
        [InlineData((byte)3, "—")]
        [InlineData(null, "—")]
        public void StatusCodeText_HandlesKnownAndMissingValues(byte? code, string expected)
        {
            Assert.Equal(expected, ViewText.StatusCodeText(code));
        }

        [Theory]
        [InlineData(1, "통신 이상")]
        [InlineData(2, "온도 초과")]
        [InlineData(3, "진동 초과")]
        [InlineData(4, "알 수 없음(4)")]
        public void AlarmCauseText_HandlesKnownAndUnknownCauses(int cause, string expected)
        {
            Assert.Equal(expected, ViewText.AlarmCauseText(cause));
        }

        [Theory]
        [InlineData("connected", "정상")]
        [InlineData("lost", "통신 이상")]
        [InlineData("LOST", "—")]
        [InlineData(null, "—")]
        public void ConnectionText_HandlesContractValues(string connection, string expected)
        {
            Assert.Equal(expected, ViewText.ConnectionText(connection));
        }

        [Fact]
        public void KstText_UsesFixedOffsetAcrossMidnightAndTruncatesMilliseconds()
        {
            var utc = new DateTime(2026, 12, 31, 23, 59, 59, 999, DateTimeKind.Utc);
            Assert.Equal("2027-01-01 08:59:59", ViewText.KstText(utc));
            Assert.Equal("—", ViewText.KstText(null));
        }

        [Theory]
        [InlineData(DateTimeKind.Local)]
        [InlineData(DateTimeKind.Unspecified)]
        public void KstText_RejectsNonUtcValues(DateTimeKind kind)
        {
            var date = new DateTime(2026, 11, 24, 0, 0, 0, kind);
            Assert.Throws<ArgumentException>(() => ViewText.KstText(date));
        }

        [Theory]
        [InlineData(ApiOutcome.Success, null, "확인했습니다.")]
        [InlineData(ApiOutcome.BadRequest, "user_required", "작업자를 선택하세요.")]
        [InlineData(ApiOutcome.NotFound, null, "알람을 찾을 수 없습니다. 목록을 갱신합니다.")]
        [InlineData(ApiOutcome.Unauthorized, null, "인증 실패 (설정 확인)")]
        [InlineData(ApiOutcome.Forbidden, null, "인증 실패 (설정 확인)")]
        [InlineData(ApiOutcome.Timeout, null, "처리하지 못했습니다. 잠시 후 다시 시도하세요.")]
        [InlineData(ApiOutcome.ConnectionFailed, null, "처리하지 못했습니다. 잠시 후 다시 시도하세요.")]
        [InlineData(ApiOutcome.CertificateFailed, null, "처리하지 못했습니다. 잠시 후 다시 시도하세요.")]
        [InlineData(ApiOutcome.ServerError, null, "처리하지 못했습니다. 잠시 후 다시 시도하세요.")]
        [InlineData(ApiOutcome.DatabaseUnavailable, null, "처리하지 못했습니다. 잠시 후 다시 시도하세요.")]
        [InlineData(ApiOutcome.BadRequest, "unknown", "처리하지 못했습니다. 잠시 후 다시 시도하세요.")]
        [InlineData(ApiOutcome.Conflict, "unknown", "처리하지 못했습니다. 잠시 후 다시 시도하세요.")]
        public void AckResultMessage_UsesFixedMessages(ApiOutcome outcome, string errorCode, string expected)
        {
            var result = new ApiResult<AcknowledgeDto>(outcome, errorCode: errorCode,
                errorBody: new JObject { ["detail"] = "unexpected input" });
            Assert.Equal(expected, ViewText.AckResultMessage(result, null));
        }

        [Theory]
        [InlineData("작업자 A", "이미 확인됨 (확인자: 작업자 A)")]
        [InlineData(null, "이미 확인됨 (확인자: ID 42)")]
        public void AckResultMessage_UsesNameOrIdForAlreadyAcknowledged(string name, string expected)
        {
            var result = new ApiResult<AcknowledgeDto>(ApiOutcome.Conflict, errorCode: "already_acknowledged",
                errorBody: new JObject { ["acknowledgedBy"] = 42 });
            Assert.Equal(expected, ViewText.AckResultMessage(result, name));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"acknowledgedBy\":null}")]
        [InlineData("{\"acknowledgedBy\":\"unexpected input\"}")]
        [InlineData("{\"acknowledgedBy\":2147483648}")]
        public void AckResultMessage_OmitsMalformedAcknowledgingUserId(string json)
        {
            var result = new ApiResult<AcknowledgeDto>(ApiOutcome.Conflict, errorCode: "already_acknowledged",
                errorBody: json == null ? null : JObject.Parse(json));
            Assert.Equal("이미 확인됨 (확인자: —)", ViewText.AckResultMessage(result, null));
        }
    }
}
