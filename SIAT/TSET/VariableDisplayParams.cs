using System;

namespace SIAT.TSET
{
    /// <summary>
    /// “变量显示”步骤的判断参数名与判定逻辑。
    /// 判断条件属于步骤，不再挂在变量定义上。
    /// </summary>
    public static class VariableDisplayParams
    {
        public const string Variable = "Variable";
        public const string Mode = "JudgeMode";
        public const string Expected = "ExpectedValue";
        public const string Min = "MinValue";
        public const string Max = "MaxValue";

        public const string ModeQualified = "合格值判断";
        public const string ModeRange = "范围判断";
        public const string ModeDisplayOnly = "不判断（只显示）";

        /// <summary>判断方式对应的界面说明</summary>
        public static string Describe(string mode, string expected, string min, string max)
        {
            if (string.Equals(mode, ModeRange, StringComparison.OrdinalIgnoreCase))
                return $"范围 {Blank(min)} ~ {Blank(max)}";
            if (string.Equals(mode, ModeQualified, StringComparison.OrdinalIgnoreCase))
                return $"合格值 = {Blank(expected)}";
            return IsDisplayOnly(mode) ? "只显示" : "—";
        }

        /// <summary>
        /// 按步骤参数判断实测值是否合格。变量显示可以选择判断，也可以只显示。
        /// 只显示（判断方式为空或“不判断（只显示）”）时始终返回合格。
        /// 已选判断方式但范围/合格值没填，仍按不合格处理。
        /// </summary>
        public static bool Evaluate(string mode, string actual, string expected, string min, string max, out string message)
        {
            message = string.Empty;
            actual = (actual ?? string.Empty).Trim();

            if (IsDisplayOnly(mode))
                return true;

            if (string.Equals(mode, ModeRange, StringComparison.OrdinalIgnoreCase))
            {
                bool hasMin = TryParse(min, out double low);
                bool hasMax = TryParse(max, out double high);
                if (!hasMin && !hasMax)
                {
                    message = "范围判断未填下限/上限";
                    return false;
                }
                if (!TryParse(actual, out double value))
                {
                    message = $"实测值「{actual}」不是数字，无法做范围判断";
                    return false;
                }
                bool pass = (!hasMin || value >= low) && (!hasMax || value <= high);
                message = pass ? string.Empty : $"实测 {actual} 不在 {Blank(min)} ~ {Blank(max)}";
                return pass;
            }

            if (string.Equals(mode, ModeQualified, StringComparison.OrdinalIgnoreCase))
            {
                string expectedText = (expected ?? string.Empty).Trim();
                if (expectedText.Length == 0)
                {
                    message = "合格值判断未填合格值";
                    return false;
                }

                if (TryParse(expectedText, out double expectedNumber))
                {
                    if (!TryParse(actual, out double value))
                    {
                        message = $"实测值「{actual}」不是数字，无法与合格值 {expectedText} 比较";
                        return false;
                    }
                    bool pass = Math.Abs(value - expectedNumber) < 1e-6;
                    message = pass ? string.Empty : $"实测 {actual} ≠ 合格值 {expectedText}";
                    return pass;
                }

                bool textPass = string.Equals(actual, expectedText, StringComparison.OrdinalIgnoreCase);
                message = textPass ? string.Empty : $"实测「{actual}」≠ 合格值「{expectedText}」";
                return textPass;
            }

            message = "判断方式无法识别（可选「不判断（只显示）」「合格值判断」「范围判断」）";
            return false;
        }

        public static bool IsDisplayOnly(string mode)
            => string.IsNullOrWhiteSpace(mode)
               || string.Equals(mode.Trim(), ModeDisplayOnly, StringComparison.OrdinalIgnoreCase)
               || string.Equals(mode.Trim(), "只显示", StringComparison.OrdinalIgnoreCase);

        private static string Blank(string text) => string.IsNullOrWhiteSpace(text) ? "?" : text.Trim();

        private static bool TryParse(string text, out double value)
            => double.TryParse((text ?? string.Empty).Trim(), out value);
    }
}
