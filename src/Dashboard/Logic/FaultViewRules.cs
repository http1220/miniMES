using System;
using System.Globalization;
using Core;

namespace Dashboard.Logic
{
    public static class FaultViewRules
    {
        public static FaultStatus ParseStatus(string status)
        {
            switch (status)
            {
                case "registered": return FaultStatus.Registered;
                case "in_progress": return FaultStatus.InProgress;
                case "closed": return FaultStatus.Closed;
                case "cancelled": return FaultStatus.Cancelled;
                default: throw new ArgumentException("Unknown fault status.");
            }
        }
        public static string StatusCode(FaultStatus status)
        {
            switch (status)
            {
                case FaultStatus.Registered: return "registered";
                case FaultStatus.InProgress: return "in_progress";
                case FaultStatus.Closed: return "closed";
                case FaultStatus.Cancelled: return "cancelled";
                default: throw new ArgumentException("Unknown fault status.");
            }
        }
        public static string StatusText(string status)
        {
            switch (status)
            {
                case "registered": return "등록";
                case "in_progress": return "조치 중";
                case "closed": return "종결";
                case "cancelled": return "취소";
                default: return "알 수 없음";
            }
        }
        public static string UtcText(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        public static DateTime KstToUtc(DateTime kst) => DateTime.SpecifyKind(kst, DateTimeKind.Unspecified).AddHours(-9).SpecifyUtc();
        private static DateTime SpecifyUtc(this DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
        public static string ValidatePeriod(DateTime from, DateTime to, DateTime? now)
        {
            if (!now.HasValue) return "Server 시각을 확인 중입니다.";
            if (from >= to) return "시작은 종료보다 앞서야 합니다.";
            if (to - from > TimeSpan.FromDays(14)) return "조회 기간은 최대 14일입니다.";
            if (to > now.Value) return "종료는 Server 현재 시각 이하여야 합니다.";
            return null;
        }
        public static string ResultMessage<T>(ApiResult<T> result)
        {
            if (result == null) return "요청이 취소됐습니다.";
            if (result.Outcome == ApiOutcome.Success) return "저장했습니다.";
            switch (result.ErrorCode)
            {
                case "version_conflict": case "status_mismatch": return "다른 사용자가 먼저 수정함. 최신 값을 확인하세요. 입력은 보존했습니다.";
                case "already_registered": return "이미 등록된 고장입니다.";
                case "fault_closed": return "종결된 고장은 수정할 수 없습니다.";
                case "reason_required": return "전환 사유를 입력하세요.";
                case "invalid_recovery_time": return "복구 시각은 발생부터 Server 현재 시각 사이여야 합니다.";
                case "invalid_transition": return "허용되지 않은 상태 전환입니다.";
                case "invalid_cause_category": return "원인 분류를 선택하세요.";
                case "user_required": return "작업자를 선택하세요.";
                case "invalid_field": return "입력 형식과 길이를 확인하세요.";
            }
            switch (result.Outcome)
            {
                case ApiOutcome.NotFound: return "대상이 없습니다.";
                case ApiOutcome.Unauthorized: case ApiOutcome.Forbidden: return "인증 실패(설정 확인)";
                case ApiOutcome.DatabaseUnavailable: return "DB 연결 끊김";
                default: return "요청에 실패했습니다. 연결 상태를 확인하고 다시 시도하세요.";
            }
        }
        public static string MetricText(double? value, UnavailableDto unavailable, bool percent = false) => value.HasValue
            ? (percent ? (value.Value * 100).ToString("F2", CultureInfo.InvariantCulture) + "%" : value.Value.ToString("F2", CultureInfo.InvariantCulture))
            : "산출 불가: " + ReasonText(unavailable?.Reason) + (string.IsNullOrEmpty(unavailable?.Detail) ? "" : " (" + unavailable.Detail + ")");
        private static string ReasonText(string reason)
        {
            switch (reason)
            {
                case "no_faults": return "고장 없음";
                case "no_closed_faults": return "종결 고장 없음";
                case "zero_observed_time": return "관측 시간 없음";
                case "structure_error": return "시스템 구조 오류";
                case "child_unavailable": return "하위 지표 산출 불가";
                default: return "정보 없음";
            }
        }
    }
}
