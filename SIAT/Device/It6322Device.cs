using SIAT.ResourceManagement;
using SIAT.TSET;
using System;
using System.Threading.Tasks;

namespace SIAT.Devices
{
    /// <summary>
    /// IT6322 三通道可编程直流电源（SCPI over 串口，9600 8N1）
    /// 命令与 FCT IT6322.cs 保持一致：
    ///   SYSTem:REMote / INST FIR|SECO|THI / VOLT {v}V / CURR {c}A / OUTP ON|OFF
    ///   MEASure:VOLTage? / MEASure:CURRent?
    /// </summary>
    [DeviceDefinition("IT6322供电电源", Description = "IT6322三通道可编程直流电源(SCPI/串口)，产品13.6V供电", CommunicationType = CommunicationType.Serial)]
    public class It6322Device : DeviceBase
    {
        private async Task SendCmdAsync(string cmd, bool waitResponse = false, int timeout = 1000)
        {
            await SendDataAsync(cmd + "\n");
            if (waitResponse)
            {
                await Task.Delay(50);
                await ReceiveDataAsync(timeout);
            }
            await Task.Delay(50);
        }

        private async Task<string> QueryAsync(string cmd, int timeout = 2000)
        {
            await SendDataAsync(cmd + "\n");
            await Task.Delay(80);
            string resp = await ReceiveDataAsync(timeout);
            return (resp ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
        }

        /// <summary>
        /// 选择输出通道（1=FIR 2=SECO 3=THI）
        /// </summary>
        [StepDefinition("选择电源通道", Description = "选择IT6322输出通道(1/2/3)", StepType = StepType.SendOnly)]
        [InputBinding("Channel", "通道号(1-3)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 选择电源通道Step()
        {
            if (!IsDeviceConnected())
                return FailResult("选择电源通道", "设备未连接");

            try
            {
                int channel = int.Parse(GetInputValue("Channel", "1"));
                string inst = channel switch
                {
                    1 => "FIR",
                    2 => "SECO",
                    3 => "THI",
                    _ => throw new ArgumentOutOfRangeException(nameof(channel), "通道号必须为1-3")
                };
                await SendCmdAsync($"INST {inst}", false);
                SetOutputValue("Result", "成功");
                return OkResult("选择电源通道", $"通道{channel}");
            }
            catch (Exception ex)
            {
                return FailResult("选择电源通道", ex.Message);
            }
        }

        /// <summary>
        /// 设置输出电压（与 FCT 一致，先置远程）
        /// </summary>
        [StepDefinition("设置电源电压", Description = "设置输出电压(V)", StepType = StepType.SendOnly)]
        [InputBinding("Voltage", "电压值(V)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置电源电压Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置电源电压", "设备未连接");

            try
            {
                double voltage = double.Parse(GetInputValue("Voltage", "13.6"));
                await SendCmdAsync("SYSTem:REMote", false);
                await Task.Delay(100);
                await SendCmdAsync($"VOLT {voltage.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}V", false);
                SetOutputValue("Result", "成功");
                return OkResult("设置电源电压", voltage + " V");
            }
            catch (Exception ex)
            {
                return FailResult("设置电源电压", ex.Message);
            }
        }

        /// <summary>
        /// 设置输出限流
        /// </summary>
        [StepDefinition("设置电源限流", Description = "设置输出限流(A)", StepType = StepType.SendOnly)]
        [InputBinding("Current", "限流值(A)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置电源限流Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置电源限流", "设备未连接");

            try
            {
                double current = double.Parse(GetInputValue("Current", "1"));
                await SendCmdAsync($"CURR {current.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}A", false);
                SetOutputValue("Result", "成功");
                return OkResult("设置电源限流", current + " A");
            }
            catch (Exception ex)
            {
                return FailResult("设置电源限流", ex.Message);
            }
        }

        /// <summary>
        /// 打开/关闭输出
        /// </summary>
        [StepDefinition("设置电源输出", Description = "开启或关闭电源输出", StepType = StepType.SendOnly)]
        [InputBinding("Enable", "是否输出(true/false)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置电源输出Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置电源输出", "设备未连接");

            try
            {
                bool enable = bool.Parse(GetInputValue("Enable", "true"));
                await SendCmdAsync($"OUTP {(enable ? "ON" : "OFF")}", false);
                SetOutputValue("Result", "成功");
                return OkResult("设置电源输出", enable ? "输出开启" : "输出关闭");
            }
            catch (Exception ex)
            {
                return FailResult("设置电源输出", ex.Message);
            }
        }

        /// <summary>
        /// 回读实际输出电压
        /// </summary>
        [StepDefinition("读取电源电压", Description = "回读实际输出电压(V)", StepType = StepType.ReadOnly)]
        [OutputBinding("Voltage", "回读电压(V)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取电源电压Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取电源电压", "设备未连接");

            try
            {
                string resp = await QueryAsync("MEASure:VOLTage?");
                if (!double.TryParse(resp, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double voltage))
                    return FailResult("读取电源电压", $"返回值解析失败: {resp}");

                SetOutputValue("Voltage", voltage.ToString("0.000"));
                SetOutputValue("Result", "成功");
                return OkResult("读取电源电压", voltage.ToString("0.000") + " V");
            }
            catch (Exception ex)
            {
                return FailResult("读取电源电压", ex.Message);
            }
        }

        /// <summary>
        /// 回读实际输出电流
        /// </summary>
        [StepDefinition("读取电源电流", Description = "回读实际输出电流(A)", StepType = StepType.ReadOnly)]
        [OutputBinding("Current", "回读电流(A)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取电源电流Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取电源电流", "设备未连接");

            try
            {
                string resp = await QueryAsync("MEASure:CURRent?");
                if (!double.TryParse(resp, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double current))
                    return FailResult("读取电源电流", $"返回值解析失败: {resp}");

                SetOutputValue("Current", current.ToString("0.000"));
                SetOutputValue("Result", "成功");
                return OkResult("读取电源电流", current.ToString("0.000") + " A");
            }
            catch (Exception ex)
            {
                return FailResult("读取电源电流", ex.Message);
            }
        }

        /// <summary>
        /// 设压-回读校验-稳定等待（对应 FCT 的 SetVoltageAndStable/SetCurrentAndStable 语义）
        /// </summary>
        [StepDefinition("电源稳定输出", Description = "设置电压+限流，回读校验后等待稳定", StepType = StepType.SendAndReceive)]
        [InputBinding("Voltage", "目标电压(V,默认13.6)")]
        [InputBinding("Current", "限流值(A,默认2)")]
        [InputBinding("Tolerance", "回读允许偏差(V,默认0.2)")]
        [InputBinding("WaitMs", "设置后稳定等待(ms,默认2000)")]
        [OutputBinding("MeasureVoltage", "回读电压(V)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 电源稳定输出Step()
        {
            if (!IsDeviceConnected())
                return FailResult("电源稳定输出", "设备未连接");

            try
            {
                double voltage = double.Parse(GetInputValue("Voltage", "13.6"));
                double current = double.Parse(GetInputValue("Current", "2"));
                double tolerance = double.Parse(GetInputValue("Tolerance", "0.2"));
                int waitMs = int.Parse(GetInputValue("WaitMs", "2000"));

                await SendCmdAsync("SYSTem:REMote", false);
                await Task.Delay(100);
                await SendCmdAsync($"VOLT {voltage.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}V", false);
                await SendCmdAsync($"CURR {current.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}A", false);
                await SendCmdAsync("OUTP ON", false);
                await Task.Delay(waitMs);

                string resp = await QueryAsync("MEASure:VOLTage?");
                bool parsed = double.TryParse(resp, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double measure);
                SetOutputValue("MeasureVoltage", parsed ? measure.ToString("0.000") : "0");

                bool ok = parsed && Math.Abs(measure - voltage) <= tolerance;
                SetOutputValue("Result", ok ? "成功" : "失败");
                return ok
                    ? OkResult("电源稳定输出", $"设定{voltage}V 回读{measure:0.000}V")
                    : FailResult("电源稳定输出", $"回读电压{measure:0.000}V，超出{voltage}±{tolerance}V");
            }
            catch (Exception ex)
            {
                return FailResult("电源稳定输出", ex.Message);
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
