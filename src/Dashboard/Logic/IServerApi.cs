using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Logic
{
    public interface IServerApi
    {
        Task<ApiResult<FaultsDto>> GetFaultsAsync(string status, CancellationToken ct);
        Task<ApiResult<FaultDto>> GetFaultAsync(int id, CancellationToken ct);
        Task<ApiResult<FaultWriteDto>> RegisterFaultAsync(int alarmId, int category, string cause, string action, CancellationToken ct);
        Task<ApiResult<FaultWriteDto>> TransitionFaultAsync(int id, int userId, string expectedStatus, string newStatus, string reason, string recoveredAtUtc, CancellationToken ct);
        Task<ApiResult<FaultWriteDto>> SaveFaultTextsAsync(int id, string version, int category, string cause, string action, CancellationToken ct);
        Task<ApiResult<MetricsDto>> GetMetricsAsync(string fromUtc, string toUtc, CancellationToken ct);
        Task<ApiResult<SystemAvailabilityDto>> GetSystemAvailabilityAsync(int id, string fromUtc, string toUtc, CancellationToken ct);
        Task<ApiResult<StatusDto>> GetStatusAsync(CancellationToken cancellationToken);
        Task<ApiResult<EquipmentLatestDto>> GetEquipmentLatestAsync(CancellationToken cancellationToken);
        Task<ApiResult<AlarmsDto>> GetActiveAlarmsAsync(CancellationToken cancellationToken);
        Task<ApiResult<UsersDto>> GetActiveUsersAsync(CancellationToken cancellationToken);
        Task<ApiResult<AcknowledgeDto>> AcknowledgeAlarmAsync(int alarmId, int userId,
            CancellationToken cancellationToken);
    }
}
