using SIAT.ResourceManagement;
using SIAT.TSET;
using System;
using System.Threading.Tasks;

namespace SIAT.Devices
{
    /// <summary>
    /// M3905D 程控电流源（帮电/电流源），SCPI 串口实现
    /// 命令与 FCT PowerHelper(PowerHelper2) 保持一致：
    ///   SYST:REM / VOLTage {v} / CURRent {c} / OUTPut {0|1} / MEAS:VOLT? / MEAS:CURR?
    ///
    /// 注意：FCT 原实现通过 NI-VISA(mbSession) 访问 M3905D。若台架设备仅提供 USBTMC/GPIB 接口，
    /// 需要先在台架上把该设备配置成串口/网口 SCPI，或在 SIAT 设备配置中指向对应的串口资源；
    /// 否则本设备的串口通讯无法建立。上机前请确认接口形态。
    /// </summary>
    [DeviceDefinition("M3905D帮电电源", Description = "M3905D程控电流源(SCPI)，用于帮电/电流源激励", CommunicationType = CommunicationType.Serial)]
    public class M3905DDevice : DeviceBase
    {
        private static string _interfaceMode = "Serial";   // Serial / VISA
        private static string _visaResource = string.Empty;

        private async Task SendCmdAsync(string cmd, int delayMs = 100)
        {
            EnsureInterfaceUsable();
            await SendDataAsync(cmd + "\n");
            await Task.Delay(delayMs);
        }

        private async Task<string> QueryAsync(string cmd, int timeout = 2000)
        {
            EnsureInterfaceUsable();
            await SendDataAsync(cmd + "\n");
            await Task.Delay(100);
            string resp = await ReceiveDataAsync(timeout);
            return (resp ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
        }

        /// <summary>
        /// 接口形态校验。
        /// 当前台架按"串口 SCPI"实现；NI-VISA(USBTMC/GPIB) 分支仅做预留占位，
        /// 若选择 VISA，会在执行时抛出明确异常，提示在 Visa 分支接入 NI-VISA。
        /// </summary>
        private void EnsureInterfaceUsable()
        {
            if (string.Equals(_interfaceMode, "VISA", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException(
                    $"M3905D 已选择 VISA 接口({_visaResource})，但 VISA 分支为预留实现：" +
                    "请在 M3905DDevice 的 VISA 分支接入 NI-VISA 会话（或把本设备切回串口 SCPI 后执行测试）。");
        }

        /// <summary>
        /// 设置帮电电源接口形态（串口 SCPI 为主路径，NI-VISA 预留）
        /// </summary>
        [StepDefinition("设置帮电接口", Description = "选择 M3905D 接口形态：Serial=串口SCPI(默认)，VISA=预留", StepType = StepType.SendOnly)]
        [InputBinding("Mode", "接口形态(Serial/VISA)")]
        [InputBinding("VisaResource", "VISA 资源名(仅 VISA 模式使用)")]
        [OutputBinding("Result", "执行结果")]
        public TestStepResult 设置帮电接口Step()
        {
            try
            {
                string mode = GetInputValue("Mode", "Serial");
                if (!string.Equals(mode, "Serial", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(mode, "VISA", StringComparison.OrdinalIgnoreCase))
                    return FailResult("设置帮电接口", $"不支持的接口形态: {mode}");

                _interfaceMode = string.Equals(mode, "VISA", StringComparison.OrdinalIgnoreCase) ? "VISA" : "Serial";
                _visaResource = GetInputValue("VisaResource", string.Empty);
                SetOutputValue("Result", "成功");
                return OkResult("设置帮电接口", _interfaceMode);
            }
            catch (Exception ex)
            {
                return FailResult("设置帮电接口", ex.Message);
            }
        }

        /// <summary>
        /// 设置远程控制
        /// </summary>
        [StepDefinition("设置帮电远程", Description = "发送SYST:REM进入远程控制", StepType = StepType.SendOnly)]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置帮电远程Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置帮电远程", "设备未连接");

            try
            {
                await SendCmdAsync("SYST:REM", 200);
                SetOutputValue("Result", "成功");
                return OkResult("设置帮电远程", "已进入远程");
            }
            catch (Exception ex)
            {
                return FailResult("设置帮电远程", ex.Message);
            }
        }

        /// <summary>
        /// 设置输出电压
        /// </summary>
        [StepDefinition("设置帮电电压", Description = "设置输出电压(V,默认13.5)", StepType = StepType.SendOnly)]
        [InputBinding("Voltage", "电压值(V)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置帮电电压Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置帮电电压", "设备未连接");

            try
            {
                double voltage = double.Parse(GetInputValue("Voltage", "13.5"));
                await SendCmdAsync($"VOLTage {voltage.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}");
                SetOutputValue("Result", "成功");
                return OkResult("设置帮电电压", voltage + " V");
            }
            catch (Exception ex)
            {
                return FailResult("设置帮电电压", ex.Message);
            }
        }

        /// <summary>
        /// 设置输出电流
        /// </summary>
        [StepDefinition("设置帮电电流", Description = "设置输出电流(A)", StepType = StepType.SendOnly)]
        [InputBinding("Current", "电流值(A)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置帮电电流Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置帮电电流", "设备未连接");

            try
            {
                double current = double.Parse(GetInputValue("Current", "0.7"));
                await SendCmdAsync($"CURRent {current.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}");
                SetOutputValue("Result", "成功");
                return OkResult("设置帮电电流", current + " A");
            }
            catch (Exception ex)
            {
                return FailResult("设置帮电电流", ex.Message);
            }
        }

        /// <summary>
        /// 打开/关闭输出
        /// </summary>
        [StepDefinition("设置帮电输出", Description = "开启或关闭输出", StepType = StepType.SendOnly)]
        [InputBinding("Enable", "是否输出(true/false)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置帮电输出Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置帮电输出", "设备未连接");

            try
            {
                bool enable = bool.Parse(GetInputValue("Enable", "true"));
                await SendCmdAsync($"OUTPut {(enable ? "1" : "0")}", 300);
                SetOutputValue("Result", "成功");
                return OkResult("设置帮电输出", enable ? "输出开启" : "输出关闭");
            }
            catch (Exception ex)
            {
                return FailResult("设置帮电输出", ex.Message);
            }
        }

        /// <summary>
        /// 回读输出电压
        /// </summary>
        [StepDefinition("读取帮电电压", Description = "回读实际输出电压(V)", StepType = StepType.ReadOnly)]
        [OutputBinding("Voltage", "回读电压(V)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取帮电电压Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取帮电电压", "设备未连接");

            try
            {
                string resp = await QueryAsync("MEAS:VOLT?");
                if (!double.TryParse(resp, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double voltage))
                    return FailResult("读取帮电电压", $"返回值解析失败: {resp}");

                SetOutputValue("Voltage", voltage.ToString("0.000"));
                SetOutputValue("Result", "成功");
                return OkResult("读取帮电电压", voltage.ToString("0.000") + " V");
            }
            catch (Exception ex)
            {
                return FailResult("读取帮电电压", ex.Message);
            }
        }

        /// <summary>
        /// 回读输出电流
        /// </summary>
        [StepDefinition("读取帮电电流", Description = "回读实际输出电流(mA)", StepType = StepType.ReadOnly)]
        [OutputBinding("Current", "回读电流(mA)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取帮电电流Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取帮电电流", "设备未连接");

            try
            {
                string resp = await QueryAsync("MEAS:CURR?");
                if (!double.TryParse(resp, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double current))
                    return FailResult("读取帮电电流", $"返回值解析失败: {resp}");

                SetOutputValue("Current", current.ToString("0.000"));
                SetOutputValue("Result", "成功");
                return OkResult("读取帮电电流", current.ToString("0.000") + " mA/A(按设备量程)");
            }
            catch (Exception ex)
            {
                return FailResult("读取帮电电流", ex.Message);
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
