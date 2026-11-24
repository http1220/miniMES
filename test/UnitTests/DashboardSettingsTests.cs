using System;
using System.Collections.Generic;
using System.IO;
using Dashboard.Logic;
using Xunit;

namespace UnitTests
{
    public class DashboardSettingsTests
    {
        private const string ExampleKey = "change-me-dashboard-key-for-test";
        private const string ExampleUrl = "https://dashboard.example.test:8443";

        [Fact]
        public void Validate_UsesDefaultsForAllOptionalKeys()
        {
            Assert.Empty(DashboardSettings.Validate(ValidValues(), out var settings));
            Assert.Equal(new Uri(ExampleUrl), settings.ServerBaseUrl);
            Assert.Equal(ExampleKey, settings.ApiKey);
            Assert.Equal(TimeSpan.FromMilliseconds(1000), settings.StatusInterval);
            Assert.Equal(TimeSpan.FromMilliseconds(1000), settings.EquipmentInterval);
            Assert.Equal(TimeSpan.FromMilliseconds(2000), settings.AlarmsInterval);
            Assert.Equal(TimeSpan.FromMilliseconds(5000), settings.HttpRequestTimeout);
            Assert.Equal(TimeSpan.FromMilliseconds(100), settings.UiTickInterval);
            Assert.Equal(TimeSpan.FromSeconds(10), settings.UiGapWindow);
        }

        [Fact]
        public void Validate_AcceptsAllExplicitIntervals()
        {
            var values = ValidValues();
            values["STATUS_INTERVAL_MS"] = "250";
            values["EQUIPMENT_INTERVAL_MS"] = "500";
            values["ALARMS_INTERVAL_MS"] = "750";
            values["HTTP_REQUEST_TIMEOUT_MS"] = "1000";
            values["UI_TICK_INTERVAL_MS"] = "1250";
            values["UI_GAP_WINDOW_SECONDS"] = "15";

            Assert.Empty(DashboardSettings.Validate(values, out var settings));
            Assert.Equal(TimeSpan.FromMilliseconds(250), settings.StatusInterval);
            Assert.Equal(TimeSpan.FromMilliseconds(500), settings.EquipmentInterval);
            Assert.Equal(TimeSpan.FromMilliseconds(750), settings.AlarmsInterval);
            Assert.Equal(TimeSpan.FromMilliseconds(1000), settings.HttpRequestTimeout);
            Assert.Equal(TimeSpan.FromMilliseconds(1250), settings.UiTickInterval);
            Assert.Equal(TimeSpan.FromSeconds(15), settings.UiGapWindow);
        }

        [Theory]
        [InlineData("SERVER_BASE_URL", null)]
        [InlineData("SERVER_BASE_URL", "http://localhost")]
        [InlineData("SERVER_BASE_URL", "/relative")]
        [InlineData("SERVER_BASE_URL", "https://")]
        [InlineData("DASHBOARD_API_KEY", null)]
        [InlineData("DASHBOARD_API_KEY", "change-me")]
        [InlineData("DASHBOARD_API_KEY", "                                ")]
        [InlineData("STATUS_INTERVAL_MS", "0")]
        [InlineData("EQUIPMENT_INTERVAL_MS", "-1")]
        [InlineData("ALARMS_INTERVAL_MS", "1.5")]
        [InlineData("HTTP_REQUEST_TIMEOUT_MS", "2147483648")]
        [InlineData("UI_TICK_INTERVAL_MS", "text")]
        [InlineData("UI_GAP_WINDOW_SECONDS", "")]
        public void Validate_RejectsInvalidValues(string key, string invalidValue)
        {
            var values = ValidValues();
            if (invalidValue == null)
                values.Remove(key);
            else
                values[key] = invalidValue;

            var error = Assert.Single(DashboardSettings.Validate(values, out var settings));
            Assert.Null(settings);
            Assert.Contains(key, error);
            Assert.DoesNotContain(ExampleKey, error);
            if (key == "DASHBOARD_API_KEY" && invalidValue == "change-me")
                Assert.DoesNotContain(invalidValue, error);
        }

        [Fact]
        public void Validate_ReportsMultipleErrorsTogether()
        {
            var errors = DashboardSettings.Validate(new Dictionary<string, string>(), out var settings);

            Assert.Null(settings);
            Assert.Equal(2, errors.Count);
        }

        [Fact]
        public void LogicSources_DoNotReferenceWinFormsOrDrawing()
        {
            var directory = new DirectoryInfo(Path.GetDirectoryName(typeof(DashboardSettingsTests).Assembly.Location));
            while (directory != null)
            {
                var logic = Path.Combine(directory.FullName, "src", "Dashboard", "Logic");
                if (Directory.Exists(logic))
                {
                    var files = Directory.GetFiles(logic, "*.cs");
                    Assert.NotEmpty(files);
                    foreach (var file in files)
                    {
                        var code = File.ReadAllText(file);
                        Assert.DoesNotContain("System.Windows.Forms", code);
                        Assert.DoesNotContain("System.Drawing", code);
                    }
                    return;
                }
                directory = directory.Parent;
            }

            // A deployment that contains only test binaries has no source to check.
        }

        private static Dictionary<string, string> ValidValues()
        {
            return new Dictionary<string, string>
            {
                ["SERVER_BASE_URL"] = ExampleUrl,
                ["DASHBOARD_API_KEY"] = ExampleKey
            };
        }
    }
}
