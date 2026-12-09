using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using Dashboard.Logic;

namespace Dashboard.UI
{
    public sealed partial class MainForm
    {
        private readonly DateTimePicker metricFrom = MakeTimePicker();
        private readonly DateTimePicker metricTo = MakeTimePicker();
        private readonly NumericUpDown systemId = new NumericUpDown { Minimum = 1, Maximum = int.MaxValue, Value = 1, Width = 80 };
        private readonly Button readMetrics = new Button { Text = "설비 지표 조회", AutoSize = true };
        private readonly Button readSystem = new Button { Text = "시스템 가용도 조회", AutoSize = true };
        private readonly Label metricMessage = new Label { AutoSize = true };
        private readonly Label systemResult = new Label { AutoSize = true };
        private readonly DataGridView metricGrid = CreateGrid("설비", "MTBF(초)", "MTTR(초)", "가용도", "가동(초)", "공백(초)", "관측(초)", "고장", "종결", "미종결");
        private bool metricBusy;
        private bool metricPeriodInitialized;
        private void BuildMetricTab(TabControl tabs)
        {
            var page = new TabPage("지표");
            var rows = CreateRows(SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.AutoSize);
            var toolbar = Flow();
            var recent = new Button { Text = "최근 24시간", AutoSize = true };
            toolbar.Controls.AddRange(new Control[] { Caption("시작(KST)"), metricFrom, Caption("종료(KST)"), metricTo, recent, readMetrics,
                Caption("시스템 ID"), systemId, readSystem });
            rows.Controls.Add(toolbar, 0, 0); rows.Controls.Add(metricGrid, 0, 1);
            rows.Controls.Add(systemResult, 0, 2); rows.Controls.Add(metricMessage, 0, 3);
            page.Controls.Add(rows); tabs.TabPages.Add(page);
            recent.Click += (s, e) => SetRecentPeriod();
            page.Enter += (s, e) => { if (!metricPeriodInitialized) SetRecentPeriod(); };
            readMetrics.Click += async (s, e) => await ReadMetric(false);
            readSystem.Click += async (s, e) => await ReadMetric(true);
        }
        private void SetRecentPeriod()
        {
            var now = serverClock.Now(stopwatch.Elapsed);
            if (!now.HasValue) { metricMessage.Text = "Server 시각을 확인 중입니다."; return; }
            metricTo.Value = PickerTime(now.Value); metricFrom.Value = metricTo.Value.AddHours(-24);
            metricPeriodInitialized = true;
            metricMessage.Text = "최근 24시간을 선택했습니다. 조회 버튼을 누르세요.";
        }
        private async Task ReadMetric(bool system)
        {
            if (metricBusy || ClosingOrDisposed) return;
            if (!metricPeriodInitialized) SetRecentPeriod();
            var from = FaultViewRules.KstToUtc(metricFrom.Value);
            var to = FaultViewRules.KstToUtc(metricTo.Value);
            var error = FaultViewRules.ValidatePeriod(from, to, serverClock.Now(stopwatch.Elapsed));
            if (error != null) { metricMessage.Text = error; return; }
            var fromText = FaultViewRules.UtcText(from); var toText = FaultViewRules.UtcText(to);
            var id = (int)systemId.Value;
            metricBusy = true; readMetrics.Enabled = readSystem.Enabled = false;
            try
            {
                if (system)
                {
                    var result = await CallAsync(ct => api.GetSystemAvailabilityAsync(id, fromText, toText, ct));
                    if (result == null || ClosingOrDisposed) return;
                    if (result.Outcome != ApiOutcome.Success) { metricMessage.Text = FaultViewRules.ResultMessage(result); return; }
                    systemResult.Text = result.Value.Name + " (#" + result.Value.SystemId + "): "
                        + FaultViewRules.MetricText(result.Value.Availability, result.Value.Unavailable, true);
                }
                else
                {
                    var result = await CallAsync(ct => api.GetMetricsAsync(fromText, toText, ct));
                    if (result == null || ClosingOrDisposed) return;
                    if (result.Outcome != ApiOutcome.Success) { metricMessage.Text = FaultViewRules.ResultMessage(result); return; }
                    metricGrid.Rows.Clear();
                    foreach (var item in result.Value.Equipment ?? Array.Empty<EquipmentMetricDto>())
                        metricGrid.Rows.Add(item.EquipmentId, FaultViewRules.MetricText(item.MtbfSeconds, item.Unavailable?.Mtbf),
                            FaultViewRules.MetricText(item.MttrSeconds, item.Unavailable?.Mttr),
                            FaultViewRules.MetricText(item.Availability, item.Unavailable?.Availability, true),
                            item.UptimeSeconds, item.GapSeconds, item.ObservedSeconds, item.FaultCount, item.ClosedFaultCount, item.UnclosedFaultCount);
                }
                metricMessage.Text = "조회 기간(KST): " + ViewText.KstText(from) + " ～ " + ViewText.KstText(to) + " (종료 제외)";
            }
            finally { metricBusy = false; if (!ClosingOrDisposed) readMetrics.Enabled = readSystem.Enabled = true; }
        }
    }
}
