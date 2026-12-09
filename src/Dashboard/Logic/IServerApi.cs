using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Logic
{
    public interface IServerApi
    {
        Task<ApiResult<StatusDto>> GetStatusAsync(CancellationToken cancellationToken);
        Task<ApiResult<EquipmentLatestDto>> GetEquipmentLatestAsync(CancellationToken cancellationToken);
        Task<ApiResult<AlarmsDto>> GetActiveAlarmsAsync(CancellationToken cancellationToken);
        Task<ApiResult<UsersDto>> GetActiveUsersAsync(CancellationToken cancellationToken);
        Task<ApiResult<AcknowledgeDto>> AcknowledgeAlarmAsync(int alarmId, int userId,
            CancellationToken cancellationToken);
    }
}
