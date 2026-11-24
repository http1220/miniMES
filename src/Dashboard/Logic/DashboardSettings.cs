using System;
using System.Collections.Generic;
using System.Configuration;
using System.Globalization;
using System.IO;

namespace Dashboard.Logic
{
    public sealed class DashboardSettings
    {
        public Uri ServerBaseUrl { get; }
        public string ApiKey { get; }
        public TimeSpan StatusInterval { get; }
        public TimeSpan EquipmentInterval { get; }
        public TimeSpan AlarmsInterval { get; }
        public TimeSpan HttpRequestTimeout { get; }
        public TimeSpan UiTickInterval { get; }
        public TimeSpan UiGapWindow { get; }

        private DashboardSettings(Uri baseUrl, string apiKey, int status, int equipment,
            int alarms, int timeout, int tick, int window)
        {
            ServerBaseUrl = baseUrl;
            ApiKey = apiKey;
            StatusInterval = TimeSpan.FromMilliseconds(status);
            EquipmentInterval = TimeSpan.FromMilliseconds(equipment);
            AlarmsInterval = TimeSpan.FromMilliseconds(alarms);
            HttpRequestTimeout = TimeSpan.FromMilliseconds(timeout);
            UiTickInterval = TimeSpan.FromMilliseconds(tick);
            UiGapWindow = TimeSpan.FromSeconds(window);
        }

        public static DashboardSettings Load()
        {
            var source = ConfigurationManager.AppSettings;
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in source.AllKeys)
                values.Add(key, source[key]);

            var envPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".env");
            if (File.Exists(envPath))
            {
                ReadEnvFile(File.ReadLines(envPath), values);
            }

            var errors = Validate(values, out var settings);
            if (errors.Count != 0)
                throw new ConfigurationErrorsException(string.Join(Environment.NewLine, errors));
            return settings;
        }

        public static IList<string> Validate(IDictionary<string, string> values, out DashboardSettings settings)
        {
            if (values == null)
                throw new ArgumentNullException(nameof(values));

            var errors = new List<string>();
            values.TryGetValue("SERVER_BASE_URL", out var url);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUrl)
                || baseUrl.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(baseUrl.Host))
                errors.Add("SERVER_BASE_URL must be an absolute HTTPS URI with a host.");

            values.TryGetValue("DASHBOARD_API_KEY", out var apiKey);
            if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Length < 32)
                errors.Add("DASHBOARD_API_KEY must contain at least 32 characters and must not be blank.");

            var status = ReadPositiveInteger(values, errors, "STATUS_INTERVAL_MS", 1000);
            var equipment = ReadPositiveInteger(values, errors, "EQUIPMENT_INTERVAL_MS", 1000);
            var alarms = ReadPositiveInteger(values, errors, "ALARMS_INTERVAL_MS", 2000);
            var timeout = ReadPositiveInteger(values, errors, "HTTP_REQUEST_TIMEOUT_MS", 5000);
            var tick = ReadPositiveInteger(values, errors, "UI_TICK_INTERVAL_MS", 100);
            var window = ReadPositiveInteger(values, errors, "UI_GAP_WINDOW_SECONDS", 10);

            settings = errors.Count == 0
                ? new DashboardSettings(baseUrl, apiKey, status, equipment, alarms, timeout, tick, window)
                : null;
            return errors;
        }

        private static int ReadPositiveInteger(IDictionary<string, string> values, List<string> errors,
            string key, int defaultValue)
        {
            if (!values.TryGetValue(key, out var text))
                return defaultValue;
            if (text != null && text.IndexOf('\0') < 0
                && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed)
                && parsed > 0)
                return parsed;
            errors.Add(key + " must be a positive integer.");
            return 0;
        }

        private static void ReadEnvFile(IEnumerable<string> lines, IDictionary<string, string> values)
        {
            foreach (var line in lines)
            {
                var text = line.Trim();
                if (text.Length == 0 || text.StartsWith("#", StringComparison.Ordinal))
                    continue;

                var separator = text.IndexOf('=');
                if (separator >= 0)
                    values[text.Substring(0, separator).Trim()] = text.Substring(separator + 1).Trim();
            }
        }
    }
}
