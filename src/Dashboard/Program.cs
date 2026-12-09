using System;
using System.Collections.Generic;
using System.Configuration;
using System.Windows.Forms;
using Dashboard.Logic;
using Dashboard.UI;

namespace Dashboard
{
    public static class Program
    {
        [STAThread]
        static int Main()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, args) =>
                DashboardLog.Append("dashboard-error", args.Exception.GetType().Name);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            DashboardSettings settings;
            try
            {
                settings = DashboardSettings.Load();
            }
            catch (ConfigurationErrorsException error)
            {
                MessageBox.Show(ConfigurationMessage(error), "miniMES Dashboard",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            var api = new HttpServerApi(settings.ServerBaseUrl, settings.ApiKey, settings.HttpRequestTimeout);
            Application.Run(new MainForm(settings, api));
            return 0;
        }

        private static string ConfigurationMessage(ConfigurationErrorsException error)
        {
            // Only map known validation messages. Configuration parser errors may contain input data.
            var messages = new List<string>();
            foreach (var line in error.BareMessage.Split(new[] { Environment.NewLine }, StringSplitOptions.None))
            {
                switch (line)
                {
                    case "SERVER_BASE_URL must be an absolute HTTPS URI with a host.":
                        messages.Add("Server 주소는 호스트가 있는 절대 HTTPS 주소여야 합니다.");
                        break;
                    case "DASHBOARD_API_KEY must contain at least 32 characters and must not be blank.":
                        messages.Add("API 키는 공백이 아닌 32자 이상이어야 합니다.");
                        break;
                    case "STATUS_INTERVAL_MS must be a positive integer.":
                        messages.Add("장애 상태 조회 주기는 양의 정수여야 합니다.");
                        break;
                    case "EQUIPMENT_INTERVAL_MS must be a positive integer.":
                        messages.Add("현황판 조회 주기는 양의 정수여야 합니다.");
                        break;
                    case "ALARMS_INTERVAL_MS must be a positive integer.":
                        messages.Add("알람 조회 주기는 양의 정수여야 합니다.");
                        break;
                    case "HTTP_REQUEST_TIMEOUT_MS must be a positive integer.":
                        messages.Add("요청 제한 시간은 양의 정수여야 합니다.");
                        break;
                    case "UI_TICK_INTERVAL_MS must be a positive integer.":
                        messages.Add("UI 측정 주기는 양의 정수여야 합니다.");
                        break;
                    case "UI_GAP_WINDOW_SECONDS must be a positive integer.":
                        messages.Add("UI 측정 구간은 양의 정수여야 합니다.");
                        break;
                    default:
                        return "Dashboard 설정을 읽을 수 없습니다.";
                }
            }
            return string.Join(Environment.NewLine, messages);
        }
    }
}