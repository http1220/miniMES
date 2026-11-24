using System;

namespace Dashboard.Logic
{
    [Flags]
    public enum FailureCauses
    {
        None = 0,
        ServerDown = 1,
        AuthFailed = 2,
        DatabaseDown = 4,
        CollectorStopped = 8,
        Checking = 16
    }

    public static class FailureCauseJudge
    {
        public static FailureCauses Judge(ApiResult<StatusDto> lastStatus)
        {
            if (lastStatus == null)
                return FailureCauses.Checking;
            if (lastStatus.Outcome == ApiOutcome.Unauthorized || lastStatus.Outcome == ApiOutcome.Forbidden)
                return FailureCauses.AuthFailed;
            if (lastStatus.Outcome != ApiOutcome.Success)
                return FailureCauses.ServerDown;

            var causes = FailureCauses.None;
            var status = lastStatus.Value;
            if (status?.Database == "disconnected")
                causes |= FailureCauses.DatabaseDown;
            else if (status?.Database != "connected")
                causes |= FailureCauses.Checking;

            if (status?.Collector == "stopped")
                causes |= FailureCauses.CollectorStopped;
            else if (status?.Collector != "running")
                causes |= FailureCauses.Checking;
            return causes;
        }

        public static bool IsCertificateFailure(ApiResult<StatusDto> lastStatus)
        {
            return lastStatus?.Outcome == ApiOutcome.CertificateFailed;
        }
    }
}
