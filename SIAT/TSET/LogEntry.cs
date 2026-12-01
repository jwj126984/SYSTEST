using System;
using System.Globalization;

namespace SIAT.TSET
{
    /// <summary>
    /// 一条运行日志：界面按级别着色，文件仍按纯文本保存。
    /// </summary>
    public sealed class LogEntry
    {
        public DateTime Time { get; }
        public string Level { get; }
        public string Message { get; }
        public string Category { get; }
        public string CategoryText { get; }
        public string Icon { get; }
        public string Color { get; }
        public string Background { get; }
        public string TimeText => Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);

        public LogEntry(DateTime time, string level, string message)
        {
            Time = time;
            Level = string.IsNullOrWhiteSpace(level) ? "信息" : level.Trim();
            Message = (message ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ");
            (Category, CategoryText, Icon, Color, Background) = Describe(Level);
        }

        public string ToFileLine() => $"[{Time:HH:mm:ss.fff}] [{Level}] {Message}";

        private static (string category, string text, string icon, string color, string background) Describe(string level)
        {
            switch (level)
            {
                case "错误":
                case "失败":
                case "异常":
                case "超时":
                    return ("error", "错误", "✕", "#C62828", "#FDECEA");
                case "警告":
                    return ("warning", "警告", "!", "#B26A00", "#FFF4E5");
                case "成功":
                case "完成":
                    return ("success", "成功", "✓", "#1E7E34", "#E8F5E9");
                case "工装":
                    return ("fixture", "治具", "⚙", "#5B3FA8", "#F3EFFA");
                case "步骤":
                case "进度":
                    return ("step", "步骤", "▸", "#0B5CAB", "#E7F1FB");
                default:
                    return ("info", "信息", "i", "#5F6368", "#F1F3F4");
            }
        }
    }
}
