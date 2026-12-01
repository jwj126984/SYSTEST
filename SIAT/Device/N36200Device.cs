using SIAT.ResourceManagement;
using SIAT.TSET;
using System;
using System.Threading.Tasks;

namespace SIAT.Devices
{
    /// <summary>
    /// N36200 大功率可编程直流电源（SCPI over 串口，115200 8N1）
    /// 命令与 FCT N36200.cs 保持一致：
    ///   SOURce:VOLTage {v} / SOURce:CURRent {c} / OUTPut:ONOFF ON|OFF
    ///   MEASure:CURRent? / MEASure:VOLTage?
    /// 用途：100A 大电流放电测试
    /// </summary>
    [DeviceDefinition("N36200放电电源", Description = "N36200可编程直流电源(SCPI/串口115200)，100A放电", CommunicationType = CommunicationType.Serial)]
    public class N36200Device : DeviceBase
    {
        private async Task SendCmdAsync(string cmd, int delayMs = 100)
        {
            await SendDataAsync(cmd + "\n");
            await Task.Delay(delayMs);
        }

        private async Task<string> QueryAsync(string cmd, int timeout = 2000)
        {
            await SendDataAsync(cmd + "\n");
            await Task.Delay(100);
            string resp = await ReceiveDataAsync(timeout);
            return (resp ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
        }

        /// <summary>
        /// 设置输出电压
        /// </summary>
        [StepDefinition("设置放电电压", Description = "设置N36200输出电压(V)", StepType = StepType.SendOnly)]
        [InputBinding("Voltage", "电压值(V,默认12.8)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置放电电压Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置放电电压", "设备未连接");

            try
            {
                double voltage = double.Parse(GetInputValue("Voltage", "12.8"));
                await SendCmdAsync($"SOURce:VOLTage {voltage.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}");
                SetOutputValue("Result", "成功");
                return OkResult("设置放电电压", voltage + " V");
            }
            catch (Exception ex)
            {
                return FailResult("设置放电电压", ex.Message);
            }
        }

        /// <summary>
        /// 设置输出限流
        /// </summary>
        [StepDefinition("设置放电限流", Description = "设置N36200输出限流(A)", StepType = StepType.SendOnly)]
        [InputBinding("Current", "限流值(A,默认100)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置放电限流Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置放电限流", "设备未连接");

            try
            {
                double current = double.Parse(GetInputValue("Current", "100"));
                await SendCmdAsync($"SOURce:CURRent {current.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}");
                SetOutputValue("Result", "成功");
                return OkResult("设置放电限流", current + " A");
            }
            catch (Exception ex)
            {
                return FailResult("设置放电限流", ex.Message);
            }
        }

        /// <summary>
        /// 打开/关闭输出
        /// </summary>
        [StepDefinition("设置放电输出", Description = "开启或关闭N36200输出", StepType = StepType.SendOnly)]
        [InputBinding("Enable", "是否输出(true/false)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置放电输出Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置放电输出", "设备未连接");

            try
            {
                bool enable = bool.Parse(GetInputValue("Enable", "true"));
                await SendCmdAsync($"OUTPut:ONOFF {(enable ? "ON" : "OFF")}");
                SetOutputValue("Result", "成功");
                return OkResult("设置放电输出", enable ? "输出开启" : "输出关闭");
            }
            catch (Exception ex)
            {
                return FailResult("设置放电输出", ex.Message);
            }
        }

        /// <summary>
        /// 回读输出电流
        /// </summary>
        [StepDefinition("读取放电电流", Description = "回读N36200实际电流(A)", StepType = StepType.ReadOnly)]
        [OutputBinding("Current", "回读电流(A)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取放电电流Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取放电电流", "设备未连接");

            try
            {
                string resp = await QueryAsync("MEASure:CURRent?");
                if (!double.TryParse(resp, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double current))
                    return FailResult("读取放电电流", $"返回值解析失败: {resp}");

                SetOutputValue("Current", current.ToString("0.000"));
                SetOutputValue("Result", "成功");
                return OkResult("读取放电电流", current.ToString("0.000") + " A");
            }
            catch (Exception ex)
            {
                return FailResult("读取放电电流", ex.Message);
            }
        }

        private static TestStepResult OkResult(string stepName, string actualValue)
        {
            return new TestStepResult { StepName = stepName, IsSuccess = true, ActualValue = actualValue };
        }

        private static TestStepResult FailResult(string stepName, string errorMessage)
        {
            return new TestStepResult { StepName = stepName, IsSuccess = false, ErrorMessage = errorMessage, ActualValue = "执行失败" };
        }
    }
}
