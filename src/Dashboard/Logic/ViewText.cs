using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Dashboard.Logic
{
    public static class ViewText
    {
        public static string CauseText(FailureCauses causes, bool certificateFailure)
        {
            var messages = new List<string>();
            if (causes.HasFlag(FailureCauses.ServerDown))
                messages.Add(certificateFailure ? "Server 연결 끊김 (인증서 오류)" : "Server 연결 끊김");
            if (causes.HasFlag(FailureCauses.AuthFailed))
                messages.Add("인증 실패 (설정 확인)");
            if (causes.HasFlag(FailureCauses.DatabaseDown))
                messages.Add("DB 연결 끊김");
            if (causes.HasFlag(FailureCauses.CollectorStopped))
                messages.Add("수집기 정지");
            if (causes.HasFlag(FailureCauses.Checking))
                messages.Add("확인 중");
            return string.Join(" · ", messages);
        }

        public static string StatusCodeText(byte? code)
        {
            switch (code)
            {
                case 0: return "정지";
                case 1: return "가동";
                case 2: return "이상";
                default: return "—";
            }
        }

        public static string AlarmCauseText(int cause)
        {
            switch (cause)
            {
                case 1: return "통신 이상";
                case 2: return "온도 초과";
                case 3: return "진동 초과";
                default: return "알 수 없음(" + cause.ToString(CultureInfo.InvariantCulture) + ")";
            }
        }

        public static string ConnectionText(string connection)
        {
            switch (connection)
            {
                case "connected": return "정상";
                case "lost": return "통신 이상";
                default: return "—";
            }
        }

        public static string KstText(DateTime? utc)
        {
            if (!utc.HasValue)
                return "—";
            if (utc.Value.Kind != DateTimeKind.Utc)
                throw new ArgumentException("Time must be UTC.", nameof(utc));
            return utc.Value.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        public static string AckResultMessage(ApiResult<AcknowledgeDto> result, string userNameOrNull)
        {
            switch (result.Outcome)
            {
                case ApiOutcome.Success:
                    return "확인했습니다.";
                case ApiOutcome.Conflict when result.ErrorCode == "already_acknowledged":
                    var userId = AcknowledgedBy(result);
                    var user = userNameOrNull ?? (userId.HasValue
                        ? "ID " + userId.Value.ToString(CultureInfo.InvariantCulture) : "—");
                    return "이미 확인됨 (확인자: " + user + ")";
                case ApiOutcome.BadRequest when result.ErrorCode == "user_required":
                    return "작업자를 선택하세요.";
                case ApiOutcome.NotFound:
                    return "알람을 찾을 수 없습니다. 목록을 갱신합니다.";
                case ApiOutcome.Unauthorized:
                case ApiOutcome.Forbidden:
                    return "인증 실패 (설정 확인)";
                default:
                    return "처리하지 못했습니다. 잠시 후 다시 시도하세요.";
            }
        }

        internal static int? AcknowledgedBy(ApiResult<AcknowledgeDto> result)
        {
            var id = result.ErrorBody?["acknowledgedBy"];
            if (id?.Type == JTokenType.Integer && int.TryParse(id.ToString(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var userId))
                return userId;
            return null;
        }
    }
}
