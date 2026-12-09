using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Dashboard.Logic;
using Timer = System.Windows.Forms.Timer;

namespace Dashboard.UI
{
    public sealed partial class MainForm : Form
    {
        private readonly IServerApi api;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly CancellationToken token;
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();
        private readonly ServerClock serverClock = new ServerClock();
        private readonly UiGapTracker uiGap;
        private readonly Timer statusTimer;
        private readonly Timer equipmentTimer;
        private readonly Timer alarmsTimer;
        private readonly Timer usersTimer;
        private readonly Timer uiTimer;
        private readonly SkipIfBusyGate statusGate = new SkipIfBusyGate();
        private readonly SkipIfBusyGate equipmentGate = new SkipIfBusyGate();
        private readonly SkipIfBusyGate alarmsGate = new SkipIfBusyGate();
        private readonly SkipIfBusyGate usersGate = new SkipIfBusyGate();

        private readonly Label banner = new Label();
        private readonly ComboBox workers = new ComboBox();
        private readonly DataGridView equipmentGrid = CreateGrid("설비", "연결", "상태", "온도(℃)", "진동", "마지막 수신(KST)");
        private readonly DataGridView alarmGrid = CreateGrid("설비(ID)", "원인", "발생(KST)", "확인 상태", "고장 연결");
        private readonly Button acknowledge = new Button { Text = "확인", Enabled = false, AutoSize = true };
        private readonly Label ackMessage = new Label { AutoSize = true };
        private readonly Label alarmsUpdated = new Label { Text = "알람 갱신: —", AutoSize = true };
        private readonly ToolStripStatusLabel equipmentUpdated = new ToolStripStatusLabel("현황 갱신: —");
        private readonly ToolStripStatusLabel uiGapStatus = new ToolStripStatusLabel();

        private FailureCauses causes = FailureCauses.Checking;
        private bool statusFailed;
        private bool usersRefreshPending;
        private bool acknowledging;
        private Task alarmPoll = Task.CompletedTask;
        private long recentUiGap;

        public MainForm(DashboardSettings settings, IServerApi api)
        {
            this.api = api;
            token = lifetime.Token;
            uiGap = new UiGapTracker(settings.UiGapWindow, ReportUiGap);
            statusTimer = CreateTimer(settings.StatusInterval, StatusTick);
            equipmentTimer = CreateTimer(settings.EquipmentInterval, EquipmentTick);
            alarmsTimer = CreateTimer(settings.AlarmsInterval, AlarmsTick);
            usersTimer = CreateTimer(TimeSpan.FromSeconds(30), UsersTick);
            uiTimer = CreateTimer(settings.UiTickInterval, UiTick);

            BuildLayout();
            ShowStatus(null);
            UpdateUiGapStatus();

            Shown += StartRefreshing;
            FormClosing += StopRefreshing;
        }

        private void BuildLayout()
        {
            Text = "miniMES Dashboard";
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1000, 580);
            MinimumSize = new Size(760, 400);

            var menu = new MenuStrip { Dock = DockStyle.Fill };
            var testMenu = new ToolStripMenuItem("시험(&T)");
            testMenu.DropDownItems.Add("UI 1초 막기", null, (sender, args) => Thread.Sleep(1000));
            menu.Items.Add(testMenu);
            MainMenuStrip = menu;

            var top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3 };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            banner.Dock = DockStyle.Fill;
            banner.Padding = new Padding(8, 4, 8, 4);
            banner.TextAlign = ContentAlignment.MiddleLeft;
            banner.AutoSize = true;
            var workerLabel = new Label { Text = "작업자", Anchor = AnchorStyles.Left, AutoSize = true };
            workers.DropDownStyle = ComboBoxStyle.DropDownList;
            workers.Width = 160;
            workers.DisplayMember = nameof(UserDto.Name);
            workers.ValueMember = nameof(UserDto.UserId);
            top.Controls.Add(banner, 0, 0);
            top.Controls.Add(workerLabel, 1, 0);
            top.Controls.Add(workers, 2, 0);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var equipmentTab = new TabPage("현황판");
            equipmentTab.Controls.Add(equipmentGrid);
            equipmentGrid.Columns[5].FillWeight = 155;
            var alarmTab = new TabPage("알람");
            var alarmLayout = CreateRows(SizeType.Percent, SizeType.AutoSize);
            var alarmFooter = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            alarmFooter.Controls.Add(acknowledge);
            alarmFooter.Controls.Add(ackMessage);
            alarmFooter.Controls.Add(alarmsUpdated);
            ackMessage.Margin = new Padding(6, 8, 12, 3);
            alarmsUpdated.Margin = new Padding(6, 8, 3, 3);
            alarmLayout.Controls.Add(alarmGrid, 0, 0);
            alarmLayout.Controls.Add(alarmFooter, 0, 1);
            alarmTab.Controls.Add(alarmLayout);
            alarmGrid.Columns[2].FillWeight = 145;
            alarmGrid.Columns[3].FillWeight = 205;
            alarmGrid.SelectionChanged += (sender, args) => UpdateAcknowledgeButton();
            acknowledge.Click += AcknowledgeClick;
            tabs.TabPages.Add(equipmentTab);
            tabs.TabPages.Add(alarmTab);
            BuildFaultAndMetricTabs(tabs, alarmFooter);

            var footer = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false };
            footer.Items.Add(equipmentUpdated);
            footer.Items.Add(uiGapStatus);

            var layout = CreateRows(SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize);
            layout.Controls.Add(menu, 0, 0);
            layout.Controls.Add(top, 0, 1);
            layout.Controls.Add(tabs, 0, 2);
            layout.Controls.Add(footer, 0, 3);
            Controls.Add(layout);
        }

        private static TableLayoutPanel CreateRows(params SizeType[] rows)
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var size in rows)
                layout.RowStyles.Add(new RowStyle(size, 100));
            return layout;
        }

        private static DataGridView CreateGrid(params string[] headers)
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            foreach (var header in headers)
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = header,
                    SortMode = DataGridViewColumnSortMode.NotSortable
                });
            return grid;
        }

        private static Timer CreateTimer(TimeSpan interval, EventHandler tick)
        {
            var timer = new Timer { Interval = (int)interval.TotalMilliseconds };
            timer.Tick += tick;
            return timer;
        }

        private void StartRefreshing(object sender, EventArgs args)
        {
            statusTimer.Start();
            equipmentTimer.Start();
            alarmsTimer.Start();
            usersTimer.Start();
            uiTimer.Start();
            UiTick(sender, args);
            UsersTick(sender, args);
            StatusTick(sender, args);
            EquipmentTick(sender, args);
            AlarmsTick(sender, args);
        }

        private void StopRefreshing(object sender, FormClosingEventArgs args)
        {
            if (args.Cancel || token.IsCancellationRequested)
                return;

            foreach (var timer in new[] { statusTimer, equipmentTimer, alarmsTimer, usersTimer, uiTimer })
                timer.Dispose();
            lifetime.Cancel();
            (api as IDisposable)?.Dispose();
            lifetime.Dispose();
            uiGap.Flush();
        }

        private bool ClosingOrDisposed => token.IsCancellationRequested || IsDisposed;

        private async Task<ApiResult<T>> CallAsync<T>(Func<CancellationToken, Task<ApiResult<T>>> request)
        {
            if (ClosingOrDisposed)
                return null;
            try
            {
                var result = await Task.Run(() => request(token), token).ConfigureAwait(true);
                return ClosingOrDisposed ? null : result;
            }
            catch (Exception error) when (ClosingOrDisposed &&
                (error is OperationCanceledException || error is ObjectDisposedException))
            {
                return null;
            }
        }

        private async void StatusTick(object sender, EventArgs args)
        {
            if (!statusGate.TryEnter())
                return;
            try
            {
                var result = await CallAsync(api.GetStatusAsync);
                if (result == null || ClosingOrDisposed)
                    return;

                ShowStatus(result);
                var recovered = statusFailed && result.Outcome == ApiOutcome.Success;
                statusFailed = result.Outcome != ApiOutcome.Success;
                if (!statusFailed)
                    serverClock.Update(result.Value.ServerTimeUtc, stopwatch.Elapsed);
                if (recovered)
                {
                    usersRefreshPending = true;
                    UsersTick(sender, args);
                }
            }
            finally
            {
                statusGate.Exit();
            }
        }

        private void ShowStatus(ApiResult<StatusDto> result)
        {
            var wasStopped = CollectorStopped;
            causes = FailureCauseJudge.Judge(result);
            banner.Text = causes == FailureCauses.None ? "정상"
                : ViewText.CauseText(causes, FailureCauseJudge.IsCertificateFailure(result));
            banner.BackColor = causes == FailureCauses.None ? Color.Honeydew
                : causes == FailureCauses.Checking ? Color.LemonChiffon : Color.MistyRose;
            if (wasStopped != CollectorStopped)
            {
                foreach (DataGridViewRow row in equipmentGrid.Rows)
                    UpdateEquipmentState(row, (EquipmentDto)row.Tag);
            }
        }

        private bool CollectorStopped => causes.HasFlag(FailureCauses.CollectorStopped);

        private async void EquipmentTick(object sender, EventArgs args)
        {
            if (!equipmentGate.TryEnter())
                return;
            try
            {
                var result = await CallAsync(api.GetEquipmentLatestAsync);
                if (result?.Outcome != ApiOutcome.Success || ClosingOrDisposed)
                    return;

                equipmentGrid.Rows.Clear();
                var equipment = result.Value.Equipment ?? Array.Empty<EquipmentDto>();
                foreach (var item in equipment.OrderBy(item => item.EquipmentId))
                {
                    var index = equipmentGrid.Rows.Add(item.Name ?? "—", ViewText.ConnectionText(item.Connection),
                        ViewText.StatusCodeText(item.StatusCode), NumberText(item.Temperature),
                        NumberText(item.Vibration), ViewText.KstText(item.LastSampleAtUtc));
                    var row = equipmentGrid.Rows[index];
                    row.Tag = item;
                    UpdateEquipmentState(row, item);
                }
                equipmentGrid.ClearSelection();
                equipmentUpdated.Text = "현황 갱신: " + RefreshTimeText(result.Value.ServerTimeUtc);
            }
            finally
            {
                equipmentGate.Exit();
            }
        }

        private void UpdateEquipmentState(DataGridViewRow row, EquipmentDto equipment)
        {
            row.Cells[2].Value = CollectorStopped ? "알 수 없음" : ViewText.StatusCodeText(equipment.StatusCode);
            var lost = equipment.Connection == "lost";
            row.DefaultCellStyle.ForeColor = CollectorStopped
                ? (lost ? Color.IndianRed : SystemColors.GrayText)
                : (lost ? Color.DarkRed : SystemColors.ControlText);
            row.DefaultCellStyle.SelectionForeColor = row.DefaultCellStyle.ForeColor;
            row.DefaultCellStyle.SelectionBackColor = SystemColors.Window;
        }

        private async void UsersTick(object sender, EventArgs args)
        {
            if (!usersGate.TryEnter())
                return;
            try
            {
                do
                {
                    usersRefreshPending = false;
                    var result = await CallAsync(api.GetActiveUsersAsync);
                    if (ClosingOrDisposed)
                        return;
                    if (result?.Outcome == ApiOutcome.Success)
                    {
                        var selectedId = (workers.SelectedItem as UserDto)?.UserId;
                        var users = result.Value.Users ?? Array.Empty<UserDto>();
                        workers.DataSource = users;
                        workers.SelectedIndex = Array.FindIndex(users, user => user.UserId == selectedId);
                    }
                } while (usersRefreshPending);
            }
            finally
            {
                usersGate.Exit();
            }
        }

        private async void AlarmsTick(object sender, EventArgs args)
        {
            if (acknowledging || !alarmPoll.IsCompleted)
                return;
            alarmPoll = RefreshAlarmsAsync();
            await alarmPoll;
        }

        private async Task RefreshAlarmsAsync()
        {
            if (!alarmsGate.TryEnter())
                return;
            try
            {
                var result = await CallAsync(api.GetActiveAlarmsAsync);
                if (result?.Outcome != ApiOutcome.Success || ClosingOrDisposed)
                    return;

                var selectedId = SelectedAlarm?.AlarmId;
                var firstVisible = alarmGrid.FirstDisplayedScrollingRowIndex;
                alarmGrid.Rows.Clear();
                DataGridViewRow selectedRow = null;
                foreach (var alarm in result.Value.Alarms ?? Array.Empty<AlarmDto>())
                {
                    var confirmation = alarm.AcknowledgedAtUtc.HasValue
                        ? "확인됨: " + (alarm.AcknowledgedByName ?? UserIdText(alarm.AcknowledgedByUserId))
                            + " " + ViewText.KstText(alarm.AcknowledgedAtUtc)
                        : "미확인";
                    var index = alarmGrid.Rows.Add(alarm.EquipmentId, ViewText.AlarmCauseText(alarm.Cause),
                        ViewText.KstText(alarm.RaisedAtUtc), confirmation,
                        alarm.FaultId.HasValue ? "있음 #" + alarm.FaultId.Value.ToString(CultureInfo.InvariantCulture) : "—");
                    var row = alarmGrid.Rows[index];
                    row.Tag = alarm;
                    if (alarm.AlarmId == selectedId)
                        selectedRow = row;
                }
                alarmGrid.CurrentCell = selectedRow?.Cells[0];
                alarmGrid.ClearSelection();
                if (selectedRow != null)
                    selectedRow.Selected = true;
                if (firstVisible >= 0 && firstVisible < alarmGrid.Rows.Count)
                    alarmGrid.FirstDisplayedScrollingRowIndex = firstVisible;
                UpdateAcknowledgeButton();
                alarmsUpdated.Text = "알람 갱신: " + RefreshTimeText(result.Value.ServerTimeUtc);
            }
            finally
            {
                alarmsGate.Exit();
            }
        }

        private AlarmDto SelectedAlarm => alarmGrid.SelectedRows.Count == 1
            ? (AlarmDto)alarmGrid.SelectedRows[0].Tag : null;

        private void UpdateAcknowledgeButton()
        {
            var alarm = SelectedAlarm;
            acknowledge.Enabled = !acknowledging && alarm != null && !alarm.AcknowledgedAtUtc.HasValue;
        }

        private async void AcknowledgeClick(object sender, EventArgs args)
        {
            var alarm = SelectedAlarm;
            if (acknowledging || alarm == null || alarm.AcknowledgedAtUtc.HasValue)
                return;
            if (!(workers.SelectedItem is UserDto user))
            {
                ackMessage.Text = "작업자를 선택하세요.";
                return;
            }

            acknowledging = true;
            UpdateAcknowledgeButton();
            try
            {
                var result = await CallAsync(ct => api.AcknowledgeAlarmAsync(alarm.AlarmId, user.UserId, ct));
                if (result == null || ClosingOrDisposed)
                    return;

                var userId = ViewText.AcknowledgedBy(result);
                ackMessage.Text = ViewText.AckResultMessage(result, FindUserName(userId));
                // Finish any pre-POST poll before starting a fresh read of the alarm list.
                await alarmPoll;
                if (ClosingOrDisposed)
                    return;
                await RefreshAlarmsAsync();
                if (!ClosingOrDisposed && userId.HasValue)
                    ackMessage.Text = ViewText.AckResultMessage(result, FindUserName(userId));
            }
            finally
            {
                acknowledging = false;
                if (!ClosingOrDisposed)
                    UpdateAcknowledgeButton();
            }
        }

        private string FindUserName(int? userId)
        {
            if (!userId.HasValue)
                return null;
            var users = workers.DataSource as UserDto[];
            var activeName = users?.FirstOrDefault(user => user.UserId == userId)?.Name;
            return activeName ?? alarmGrid.Rows.Cast<DataGridViewRow>()
                .Select(row => (AlarmDto)row.Tag)
                .FirstOrDefault(alarm => alarm.AcknowledgedByUserId == userId && alarm.AcknowledgedByName != null)
                ?.AcknowledgedByName;
        }

        private static string UserIdText(int? id) =>
            id.HasValue ? "ID " + id.Value.ToString(CultureInfo.InvariantCulture) : "—";

        private static string NumberText(double? value) =>
            value?.ToString("F2", CultureInfo.InvariantCulture) ?? "—";

        private static string RefreshTimeText(DateTime utc) => ViewText.KstText(utc).Substring(11) + "(KST)";

        private void UiTick(object sender, EventArgs args)
        {
            uiGap.Tick(stopwatch.Elapsed);
            UpdateUiGapStatus();
        }

        private void ReportUiGap(UiGapWindowReport report)
        {
            recentUiGap = (long)report.MaxInterval.TotalMilliseconds;
            var line = string.Format(CultureInfo.InvariantCulture,
                "{0:yyyy-MM-ddTHH:mm:ss.fff'Z'} window_start_ms={1} window_end_ms={2} max_interval_ms={3} ticks={4}",
                DateTime.UtcNow, (long)report.WindowStart.TotalMilliseconds, (long)report.WindowEnd.TotalMilliseconds,
                recentUiGap, report.TickCount);
            DashboardLog.Append("dashboard-ui-gap", line);
        }

        private void UpdateUiGapStatus()
        {
            var line = string.Format(CultureInfo.InvariantCulture, "UI 간격 최대(최근 구간): {0} ms / 전체: {1} ms",
                recentUiGap, (long)uiGap.OverallMax.TotalMilliseconds);
            if (uiGapStatus.Text != line)
                uiGapStatus.Text = line;
        }
    }
}
