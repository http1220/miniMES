using System;
using Newtonsoft.Json;

namespace Dashboard.Logic
{
    public sealed class StatusDto
    {
        [JsonProperty(Required = Required.Always)]
        public DateTime ServerTimeUtc { get; set; }
        public string Database { get; set; }
        public string Collector { get; set; }
        public DateTime? LastHeartbeatUtc { get; set; }
    }

    public sealed class EquipmentLatestDto
    {
        [JsonProperty(Required = Required.Always)]
        public DateTime ServerTimeUtc { get; set; }
        public EquipmentDto[] Equipment { get; set; }
    }

    public sealed class EquipmentDto
    {
        public int EquipmentId { get; set; }
        public string Name { get; set; }
        public string Connection { get; set; }
        public byte? StatusCode { get; set; }
        public double? Temperature { get; set; }
        public double? Vibration { get; set; }
        public DateTime? LastSampleAtUtc { get; set; }
    }

    public sealed class AlarmsDto
    {
        [JsonProperty(Required = Required.Always)]
        public DateTime ServerTimeUtc { get; set; }
        public AlarmDto[] Alarms { get; set; }
    }

    public sealed class AlarmDto
    {
        public int AlarmId { get; set; }
        public int EquipmentId { get; set; }
        public int Cause { get; set; }
        public DateTime RaisedAtUtc { get; set; }
        public DateTime? AcknowledgedAtUtc { get; set; }
        public int? AcknowledgedByUserId { get; set; }
        public string AcknowledgedByName { get; set; }
        public int? FaultId { get; set; }
    }

    public sealed class UsersDto
    {
        [JsonProperty(Required = Required.Always)]
        public DateTime ServerTimeUtc { get; set; }
        public UserDto[] Users { get; set; }
    }

    public sealed class UserDto
    {
        public int UserId { get; set; }
        public string Name { get; set; }
    }

    public sealed class AcknowledgeDto
    {
        [JsonProperty(Required = Required.Always)]
        public DateTime ServerTimeUtc { get; set; }
        public int? AcknowledgedBy { get; set; }
        public DateTime AcknowledgedAtUtc { get; set; }
    }
}
