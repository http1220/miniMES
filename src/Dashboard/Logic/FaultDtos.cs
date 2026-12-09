using System;
using Newtonsoft.Json;

namespace Dashboard.Logic
{
    public sealed class FaultsDto
    {
        [JsonProperty(Required = Required.Always)] public DateTime ServerTimeUtc { get; set; }
        public FaultDto[] Faults { get; set; }
    }
    public sealed class FaultDto
    {
        public DateTime ServerTimeUtc { get; set; }
        public int FaultId { get; set; }
        public int AlarmId { get; set; }
        public int EquipmentId { get; set; }
        public string Status { get; set; }
        public DateTime AlarmRaisedAtUtc { get; set; }
        public DateTime RegisteredAtUtc { get; set; }
        public int CauseCategory { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public string Version { get; set; }
        public string CauseText { get; set; }
        public string ActionText { get; set; }
        public string CancelReason { get; set; }
        public FaultHistoryDto[] History { get; set; }
    }
    public sealed class FaultHistoryDto
    {
        public DateTime ChangedAtUtc { get; set; }
        public string ChangedByName { get; set; }
        public string PreviousStatus { get; set; }
        public string NewStatus { get; set; }
        public string Reason { get; set; }
    }
    public sealed class FaultWriteDto
    {
        [JsonProperty(Required = Required.Always)] public DateTime ServerTimeUtc { get; set; }
        public int FaultId { get; set; }
        public string Status { get; set; }
        public string Version { get; set; }
    }
    public sealed class MetricsDto
    {
        [JsonProperty(Required = Required.Always)] public DateTime ServerTimeUtc { get; set; }
        public DateTime FromUtc { get; set; }
        public DateTime ToUtc { get; set; }
        public EquipmentMetricDto[] Equipment { get; set; }
    }
    public sealed class EquipmentMetricDto
    {
        public int EquipmentId { get; set; }
        public double? MtbfSeconds { get; set; }
        public double? MttrSeconds { get; set; }
        public double? Availability { get; set; }
        public MetricUnavailableDto Unavailable { get; set; }
        public double UptimeSeconds { get; set; }
        public double GapSeconds { get; set; }
        public double ObservedSeconds { get; set; }
        public int FaultCount { get; set; }
        public int ClosedFaultCount { get; set; }
        public int UnclosedFaultCount { get; set; }
    }
    public sealed class MetricUnavailableDto
    {
        public UnavailableDto Mtbf { get; set; }
        public UnavailableDto Mttr { get; set; }
        public UnavailableDto Availability { get; set; }
    }
    public sealed class UnavailableDto
    {
        public string Reason { get; set; }
        public string Detail { get; set; }
    }
    public sealed class SystemAvailabilityDto
    {
        [JsonProperty(Required = Required.Always)] public DateTime ServerTimeUtc { get; set; }
        public int SystemId { get; set; }
        public string Name { get; set; }
        public double? Availability { get; set; }
        public UnavailableDto Unavailable { get; set; }
    }
}
