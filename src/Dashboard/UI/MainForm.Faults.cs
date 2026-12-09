using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Core;
using Dashboard.Logic;

namespace Dashboard.UI
{
    public sealed partial class MainForm
    {
        private readonly DataGridView faultGrid = CreateGrid("고장 ID", "설비", "상태", "발생(KST)", "등록(KST)");
        private readonly DataGridView historyGrid = CreateGrid("시각(KST)", "작업자", "이전", "이후", "사유");
        private readonly ComboBox faultFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 95 };
        private readonly ComboBox category = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        private readonly ComboBox targetStatus = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        private readonly TextBox causeText = new TextBox { MaxLength = 2000, Multiline = true, Width = 260, Height = 55, ScrollBars = ScrollBars.Vertical };
        private readonly TextBox actionText = new TextBox { MaxLength = 2000, Multiline = true, Width = 260, Height = 55, ScrollBars = ScrollBars.Vertical };
        private readonly TextBox transitionReason = new TextBox { MaxLength = 1000, Width = 260 };
        private readonly DateTimePicker recoveredTime = MakeTimePicker();
        private readonly TextBox latestFault = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
        private readonly Label faultMessage = new Label { AutoSize = true };
        private readonly Label editingFault = new Label { AutoSize = true, Text = "상세를 읽으세요." };
        private readonly Button saveTexts = new Button { Text = "원인·조치 저장", AutoSize = true, Enabled = false };
        private readonly Button transition = new Button { Text = "상태 전환", AutoSize = true, Enabled = false };
        private readonly Button loadDetail = new Button { Text = "상세 읽기 / 입력 다시 채우기", AutoSize = true };
        private readonly Button refreshFaults = new Button { Text = "목록 조회 (최대 200건)", AutoSize = true };
        private readonly Button registerFault = new Button { Text = "고장 등록", AutoSize = true };
        private bool faultBusy;
        private FaultDto editing;
        private bool editingStale;
        private readonly string[] statusCodes = { "", "registered", "in_progress", "closed", "cancelled" };

        private static DateTimePicker MakeTimePicker() => new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm:ss", Width = 190
        };
        private static DateTime PickerTime(DateTime utc)
        {
            var kst = utc.AddHours(9);
            return new DateTime(kst.Ticks - kst.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
        }
        private static Label Caption(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(5, 7, 3, 3) };
        private static FlowLayoutPanel Flow() => new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };

        private void BuildFaultAndMetricTabs(TabControl tabs, FlowLayoutPanel alarmFooter)
        {
            faultGrid.Columns[0].HeaderText = "고장 ID";
            editingFault.Text = "목록 조회 후 고장을 선택하고 상세를 읽으세요.";
            saveTexts.Text = "원인·조치 저장";
            faultFilter.Items.AddRange(new object[] { "전체", "등록", "조치 중", "종결", "취소" });
            faultFilter.SelectedIndex = 0;
            category.Items.AddRange(new object[] { "기계", "재료", "계측", "전기", "외부 영향", "기타" });
            category.SelectedIndex = 0;
            var page = new TabPage("고장");
            var rows = CreateRows(SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize);
            var toolbar = Flow();
            toolbar.Controls.AddRange(new Control[] { faultFilter, refreshFaults, loadDetail });
            rows.Controls.Add(toolbar, 0, 0);
            rows.Controls.Add(faultGrid, 0, 1);
            var editor = Flow();
            editor.Controls.AddRange(new Control[] { editingFault, Caption("원인 분류"), category,
                Caption("원인"), causeText, Caption("조치"), actionText, saveTexts,
                Caption("전환 상태"), targetStatus, Caption("사유"), transitionReason,
                Caption("복구 완료(KST, 종결 시)"), recoveredTime, transition });
            rows.Controls.Add(editor, 0, 2);
            var detail = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            detail.Panel1.Controls.Add(latestFault);
            detail.Panel2.Controls.Add(historyGrid);
            rows.Controls.Add(detail, 0, 3);
            rows.Controls.Add(faultMessage, 0, 4);
            page.Controls.Add(rows);
            tabs.TabPages.Add(page);
            alarmFooter.Controls.Add(registerFault);
            refreshFaults.Click += async (s, e) => await FaultOperation(RefreshFaultList);
            loadDetail.Click += async (s, e) =>
            {
                if (faultGrid.SelectedRows.Count != 1) { faultMessage.Text = "고장을 선택하세요."; return; }
                if (editing != null && MessageBox.Show(this, "현재 편집 입력을 최신 값으로 다시 채울까요?", "상세 조회", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                var id = ((FaultDto)faultGrid.SelectedRows[0].Tag).FaultId;
                await FaultOperation(() => LoadFault(id, true));
            };
            saveTexts.Click += async (s, e) => await FaultOperation(SaveFault);
            transition.Click += async (s, e) => await FaultOperation(TransitionFault);
            registerFault.Click += async (s, e) => await FaultOperation(RegisterFault);
            targetStatus.SelectedIndexChanged += (s, e) =>
            {
                recoveredTime.Enabled = targetStatus.SelectedItem is StatusChoice choice && choice.Code == "closed";
                var now = serverClock.Now(stopwatch.Elapsed);
                if (recoveredTime.Enabled && now.HasValue) recoveredTime.Value = PickerTime(now.Value);
            };
            SetFaultControls();
            BuildMetricTab(tabs);
        }
        private async Task FaultOperation(Func<Task> action)
        {
            if (faultBusy || ClosingOrDisposed) return;
            faultBusy = true;
            SetFaultControls();
            try { await action(); }
            finally { faultBusy = false; if (!ClosingOrDisposed) SetFaultControls(); }
        }
        private void SetFaultControls()
        {
            refreshFaults.Enabled = loadDetail.Enabled = registerFault.Enabled = !faultBusy;
            var editable = editing != null && !editingStale && FaultStateRules.CanEditTexts(FaultViewRules.ParseStatus(editing.Status));
            saveTexts.Enabled = !faultBusy && editable;
            category.Enabled = causeText.Enabled = actionText.Enabled = !faultBusy && editable;
            transition.Enabled = !faultBusy && !editingStale && editing != null && targetStatus.Items.Count > 0;
            targetStatus.Enabled = transitionReason.Enabled = !faultBusy && editing != null;
            faultFilter.Enabled = !faultBusy;
        }
        private async Task RefreshFaultList()
        {
            var filter = statusCodes[faultFilter.SelectedIndex];
            var result = await CallAsync(ct => api.GetFaultsAsync(filter, ct));
            if (result == null || ClosingOrDisposed) return;
            if (result.Outcome != ApiOutcome.Success) { faultMessage.Text = FaultViewRules.ResultMessage(result); return; }
            faultGrid.Rows.Clear();
            foreach (var item in result.Value.Faults ?? Array.Empty<FaultDto>())
            {
                var i = faultGrid.Rows.Add(item.FaultId, item.EquipmentId, FaultViewRules.StatusText(item.Status), ViewText.KstText(item.AlarmRaisedAtUtc), ViewText.KstText(item.RegisteredAtUtc));
                faultGrid.Rows[i].Tag = item;
            }
            faultGrid.ClearSelection();
            faultMessage.Text = "목록을 조회했습니다. 상세·편집 내용은 유지됩니다.";
        }
        private async Task LoadFault(int id, bool fill)
        {
            var result = await CallAsync(ct => api.GetFaultAsync(id, ct));
            if (result == null || ClosingOrDisposed) return;
            if (result.Outcome != ApiOutcome.Success) { faultMessage.Text = FaultViewRules.ResultMessage(result); return; }
            var item = result.Value;
            // A manual detail read also synchronizes its existing list row.
            foreach (DataGridViewRow row in faultGrid.Rows)
            {
                if (!(row.Tag is FaultDto listed) || listed.FaultId != item.FaultId) continue;
                var filter = statusCodes[faultFilter.SelectedIndex];
                if (!string.IsNullOrEmpty(filter) && filter != item.Status)
                    faultGrid.Rows.Remove(row);
                else
                {
                    row.SetValues(item.FaultId, item.EquipmentId, FaultViewRules.StatusText(item.Status),
                        ViewText.KstText(item.AlarmRaisedAtUtc), ViewText.KstText(item.RegisteredAtUtc));
                    row.Tag = item;
                }
                break;
            }
            latestFault.Text = "최신 상세 #" + item.FaultId + " / " + FaultViewRules.StatusText(item.Status)
                + Environment.NewLine + "알람 #" + item.AlarmId + " / 설비 " + item.EquipmentId
                + Environment.NewLine + "발생: " + ViewText.KstText(item.AlarmRaisedAtUtc)
                + Environment.NewLine + "복구 완료: " + ViewText.KstText(item.CompletedAtUtc)
                + Environment.NewLine + "원인 분류: " + item.CauseCategory
                + Environment.NewLine + "원인: " + item.CauseText + Environment.NewLine + "조치: " + item.ActionText
                + Environment.NewLine + "취소 사유: " + item.CancelReason;
            historyGrid.Rows.Clear();
            foreach (var entry in item.History ?? Array.Empty<FaultHistoryDto>())
                historyGrid.Rows.Add(ViewText.KstText(entry.ChangedAtUtc), entry.ChangedByName,
                    FaultViewRules.StatusText(entry.PreviousStatus), FaultViewRules.StatusText(entry.NewStatus), entry.Reason);
            if (!fill) { editingStale = true; return; }
            editingStale = false;
            editing = item;
            editingFault.Text = "편집 중 #" + item.FaultId + " / " + FaultViewRules.StatusText(item.Status);
            category.SelectedIndex = item.CauseCategory >= 1 && item.CauseCategory <= 6 ? item.CauseCategory - 1 : -1;
            causeText.Text = item.CauseText ?? "";
            actionText.Text = item.ActionText ?? "";
            transitionReason.Clear();
            targetStatus.Items.Clear();
            foreach (var next in FaultStateRules.AllowedTargets(FaultViewRules.ParseStatus(item.Status)))
                targetStatus.Items.Add(new StatusChoice(FaultViewRules.StatusCode(next)));
            if (targetStatus.Items.Count > 0) targetStatus.SelectedIndex = 0;
        }
        private async Task SaveFault()
        {
            if (editing == null || category.SelectedIndex < 0) { faultMessage.Text = "원인 분류를 선택하세요."; return; }
            var id = editing.FaultId;
            var version = editing.Version; var kind = category.SelectedIndex + 1;
            var cause = causeText.Text; var action = actionText.Text;
            var result = await CallAsync(ct => api.SaveFaultTextsAsync(id, version, kind, cause, action, ct));
            if (result == null || ClosingOrDisposed) return;
            var message = FaultViewRules.ResultMessage(result);
            if (result.Outcome == ApiOutcome.Conflict) editingStale = true;
            if (result.Outcome == ApiOutcome.Success || result.Outcome == ApiOutcome.Conflict)
                await LoadFault(id, result.Outcome == ApiOutcome.Success);
            if (!ClosingOrDisposed) faultMessage.Text = message;
        }
        private async Task TransitionFault()
        {
            if (editing == null || !(targetStatus.SelectedItem is StatusChoice next)) return;
            if (!(workers.SelectedItem is UserDto user)) { faultMessage.Text = "작업자를 선택하세요."; return; }
            var now = serverClock.Now(stopwatch.Elapsed);
            if (!now.HasValue) { faultMessage.Text = "Server 시각을 확인 중입니다."; return; }
            DateTime? recovery = next.Code == "closed" ? FaultViewRules.KstToUtc(recoveredTime.Value) : (DateTime?)null;
            var check = FaultStateRules.ValidateTransition(FaultViewRules.ParseStatus(editing.Status), FaultViewRules.ParseStatus(next.Code), transitionReason.Text, recovery, editing.AlarmRaisedAtUtc, now.Value);
            if (check != FaultTransitionCheckResult.Ok)
            {
                faultMessage.Text = check == FaultTransitionCheckResult.ReasonRequired ? "전환 사유를 입력하세요." : check == FaultTransitionCheckResult.InvalidRecoveryTime ? "복구 시각은 발생부터 Server 현재 시각 사이여야 합니다." : "허용되지 않은 상태 전환입니다.";
                return;
            }
            var id = editing.FaultId;
            var expected = editing.Status; var reason = transitionReason.Text;
            var result = await CallAsync(ct => api.TransitionFaultAsync(id, user.UserId, expected, next.Code, reason,
                recovery.HasValue ? FaultViewRules.UtcText(recovery.Value) : null, ct));
            if (result == null || ClosingOrDisposed) return;
            var message = FaultViewRules.ResultMessage(result);
            // Preserve unsaved text on transitions, including successful ones. Reload explicitly to edit the new state.
            if (result.Outcome == ApiOutcome.Success || result.Outcome == ApiOutcome.Conflict)
            {
                editingStale = true;
                await LoadFault(id, false);
            }
            if (!ClosingOrDisposed) faultMessage.Text = message + (result.Outcome == ApiOutcome.Success ? " 상세를 다시 읽으세요." : "");
        }
        private async Task RegisterFault()
        {
            var alarm = SelectedAlarm;
            if (alarm == null) { ackMessage.Text = "알람을 선택하세요."; return; }
            using (var dialog = new Form { Text = "고장 등록", Width = 430, Height = 300, StartPosition = FormStartPosition.CenterParent })
            {
                var fields = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown };
                var cause = new TextBox { Width = 380, MaxLength = 2000 };
                var action = new TextBox { Width = 380, MaxLength = 2000 };
                var kind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
                kind.Items.AddRange(category.Items.Cast<object>().ToArray()); kind.SelectedIndex = 0;
                var ok = new Button { Text = "등록", DialogResult = DialogResult.OK };
                fields.Controls.AddRange(new Control[] { Caption("원인 분류"), kind, Caption("원인"), cause, Caption("조치"), action, ok });
                dialog.Controls.Add(fields); dialog.AcceptButton = ok;
                if (dialog.ShowDialog(this) != DialogResult.OK || ClosingOrDisposed) return;
                var categoryId = kind.SelectedIndex + 1; var causeValue = cause.Text; var actionValue = action.Text;
                var result = await CallAsync(ct => api.RegisterFaultAsync(alarm.AlarmId, categoryId, causeValue, actionValue, ct));
                if (result == null || ClosingOrDisposed) return;
                ackMessage.Text = FaultViewRules.ResultMessage(result);
                if (result.Outcome == ApiOutcome.Success)
                    ackMessage.Text = "고장 #" + result.Value.FaultId + " 등록됨. 고장 탭에서 조회하세요.";
                else if (result.ErrorCode == "already_registered")
                    ackMessage.Text = "이미 등록된 고장 #" + (int?)result.ErrorBody?["faultId"];
            }
        }
        private sealed class StatusChoice
        {
            public StatusChoice(string code) { Code = code; }
            public string Code { get; }
            public override string ToString() => FaultViewRules.StatusText(Code);
        }
    }
}
