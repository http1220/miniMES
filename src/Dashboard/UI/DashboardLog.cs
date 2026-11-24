using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;

namespace Dashboard.UI
{
    internal static class DashboardLog
    {
        public static void Append(string name, string line)
        {
            try
            {
                var directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                Directory.CreateDirectory(directory);
                var date = DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                var path = Path.Combine(directory, name + "-" + date + ".log");
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException
                || error is SecurityException)
            {
                Debug.WriteLine(error.GetType().Name);
            }
        }
    }
}
