using SIAT.ResourceManagement;
using SIAT.TSET;
using System;
using System.Threading.Tasks;

namespace SIAT.Devices
{
    /// <summary>
    /// N69206H 恒流源/电子负载（SCPI over 串口，9600 8N1）
    /// 命令与 FCT N69206H.cs 保持一致：
    ///   INPut:STATe ON|OFF / STATic:CC:RANGe 1(低量程)|0(高量程)
    ///   STATic:CC:LOW:LELev {c} / STATic:CC:HIGH:LELev {c} / MEAS:CURR?
    /// </summary>
    [DeviceDefinition("N69206H恒流源", Description = "N69206H恒流源/电子负载(SCPI/串口)，用于放电与分流器电流激励", CommunicationType = CommunicationType.Serial)]
    public class N69206HDevice : DeviceBase
    {
        private async Task SendCmdAsync(string cmd, int delayMs = 100)
        {
            await SendDataAsync(cmd + "\r");
            await Task.Delay(delayMs);
        }

        private async Task<string> QueryAsync(string cmd, int timeout = 2000)
        {
            await SendDataAsync(cmd);
            await Task.Delay(100);
            string resp = await ReceiveDataAsync(timeout);
            return (resp ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
        }

        /// <summary>
        /// 设置恒流模式量程（低量程1=小电流，高量程0=大电流）
        /// </summary>
        [StepDefinition("设置恒流模式", Description = "设置CC模式量程(低量程/高量程)", StepType = StepType.SendOnly)]
        [InputBinding("Range", "量程(1=低量程,0=高量程)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置恒流模式Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置恒流模式", "设备未连接");

            try
            {
                int range = int.Parse(GetInputValue("Range", "1"));
                await SendCmdAsync($"STATic:CC:RANGe {range}");
                SetOutputValue("Result", "成功");
                return OkResult("设置恒流模式", range == 1 ? "低量程" : "高量程");
            }
            catch (Exception ex)
            {
                return FailResult("设置恒流模式", ex.Message);
            }
        }

        /// <summary>
        /// 设置恒流电流值
        /// </summary>
        [StepDefinition("设置恒流值", Description = "设置CC电流值(A)", StepType = StepType.SendOnly)]
        [InputBinding("Current", "电流值(A)")]
        [InputBinding("Range", "量程(1=低量程,0=高量程,默认1)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置恒流值Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置恒流值", "设备未连接");

            try
            {
                double current = double.Parse(GetInputValue("Current", "5"));
                int range = int.Parse(GetInputValue("Range", "1"));
                string level = range == 1 ? "LOW" : "HIGH";
                await SendCmdAsync($"STATic:CC:{level}:LELev {current.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}");
                SetOutputValue("Result", "成功");
                return OkResult("设置恒流值", current + " A (" + level + ")");
            }
            catch (Exception ex)
            {
                return FailResult("设置恒流值", ex.Message);
            }
        }

        /// <summary>
        /// 开启/关闭输入（负载投入/退出）
        /// </summary>
        [StepDefinition("设置负载输入", Description = "开启或关闭电子负载输入", StepType = StepType.SendOnly)]
        [InputBinding("Enable", "是否投入(true/false)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置负载输入Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置负载输入", "设备未连接");

            try
            {
                bool enable = bool.Parse(GetInputValue("Enable", "true"));
                await SendCmdAsync($"INPut:STATe {(enable ? "ON" : "OFF")}", enable ? 300 : 100);
                SetOutputValue("Result", "成功");
                return OkResult("设置负载输入", enable ? "负载投入" : "负载退出");
            }
            catch (Exception ex)
            {
                return FailResult("设置负载输入", ex.Message);
            }
        }

        /// <summary>
        /// 回读实际电流
        /// </summary>
        [StepDefinition("读取负载电流", Description = "回读电子负载实际电流(A)", StepType = StepType.ReadOnly)]
        [OutputBinding("Current", "回读电流(A)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取负载电流Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取负载电流", "设备未连接");

            try
            {
                string resp = await QueryAsync("MEAS:CURR?\r");
                if (!double.TryParse(resp, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double current))
                    return FailResult("读取负载电流", $"返回值解析失败: {resp}");

                SetOutputValue("Current", current.ToString("0.000"));
                SetOutputValue("Result", "成功");
                return OkResult("读取负载电流", current.ToString("0.000") + " A");
            }
            catch (Exception ex)
            {
                return FailResult("读取负载电流", ex.Message);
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
