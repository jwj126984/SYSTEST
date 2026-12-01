using SIAT.ResourceManagement;
using SIAT.TSET;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SIAT.Devices
{
    /// <summary>
    /// NXI-6400 数字万用表（SCPI over TCP）
    /// 原 FCT 用 NGI 的 Ngi.Component.dll（.NET Framework）驱动，SIAT 迁移为 SCPI 网口直连。
    /// 默认 SCPI 端口 5025，命令结束符 LF。
    /// 电压：CONF:VOLT:DC / SENS:VOLT:DC:RANG / SENS:VOLT:DC:NPLC / READ?
    /// 电流：CONF:CURR:DC / SENS:CURR:DC:RANG / SENS:CURR:DC:NPLC / READ?
    /// </summary>
    [DeviceDefinition("NXI-6400万用表", Description = "NXI-6400数字万用表(SCPI/TCP)，电压与电流测量", CommunicationType = CommunicationType.Network)]
    public class Nxi6400Device : DeviceBase
    {
        #region 辅助

        /// <summary>发送一条 SCPI 命令（自动补 LF）</summary>
        private async Task SendCmdAsync(string cmd)
        {
            await SendDataAsync(cmd + "\n");
            await Task.Delay(30);
        }

        /// <summary>发送查询命令并返回文本</summary>
        private async Task<string> QueryAsync(string cmd)
        {
            await SendCmdAsync(cmd);
            return await ReceiveDataAsync();
        }

        /// <summary>解析 SCPI 返回的数值（兼容科学计数法）</summary>
        private static bool TryParseNumbers(string response, out List<double> values)
        {
            values = new List<double>();
            if (string.IsNullOrWhiteSpace(response))
            {
                return false;
            }

            string text = response.Replace("\r", " ").Replace("\n", " ").Replace(",", " ");
            foreach (string token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (double.TryParse(token, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double v))
                {
                    values.Add(v);
                }
            }
            return values.Count > 0;
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>配置直流电压测量</summary>
        private async Task ConfigureVoltageAsync(double range, double nplc)
        {
            await SendCmdAsync("CONF:VOLT:DC");
            await SendCmdAsync($"SENS:VOLT:DC:RANG {FormatNumber(range)}");
            await SendCmdAsync($"SENS:VOLT:DC:NPLC {FormatNumber(nplc)}");
            await SendCmdAsync("TRIG:SOUR IMM");
        }

        /// <summary>配置直流电流测量</summary>
        private async Task ConfigureCurrentAsync(double range, double nplc)
        {
            await SendCmdAsync("CONF:CURR:DC");
            await SendCmdAsync($"SENS:CURR:DC:RANG {FormatNumber(range)}");
            await SendCmdAsync($"SENS:CURR:DC:NPLC {FormatNumber(nplc)}");
            await SendCmdAsync("TRIG:SOUR IMM");
        }

        /// <summary>连续读取 n 次并返回均值</summary>
        private async Task<double> ReadAverageAsync(int samples)
        {
            double sum = 0;
            int valid = 0;
            for (int i = 0; i < samples; i++)
            {
                string resp = await QueryAsync("READ?");
                if (TryParseNumbers(resp, out List<double> nums))
                {
                    sum += nums[0];
                    valid++;
                }
                await Task.Delay(20);
            }
            if (valid == 0)
            {
                return double.NaN;
            }
            return sum / valid;
        }

        #endregion

        /// <summary>
        /// 读取仪表标识（*IDN?），用于确认通讯可用
        /// </summary>
        [StepDefinition("读取万用表标识", Description = "查询*IDN?，验证通讯是否正常", StepType = StepType.ReadOnly)]
        [InputBinding("Timeout", "超时(ms,默认3000)")]
        [OutputBinding("Idn", "仪表标识")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取万用表标识Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取万用表标识", "设备未连接");

            try
            {
                int timeout = int.Parse(GetInputValue("Timeout", "3000"));
                await SendCmdAsync("*IDN?");
                await Task.Delay(100);
                string idn = await ReceiveDataAsync(timeout);
                idn = (idn ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
                if (string.IsNullOrEmpty(idn))
                    return FailResult("读取万用表标识", "无应答");

                SetOutputValue("Idn", idn);
                SetOutputValue("Result", "成功");
                return OkResult("读取万用表标识", idn);
            }
            catch (Exception ex)
            {
                return FailResult("读取万用表标识", ex.Message);
            }
        }

        /// <summary>
        /// 测量直流电压
        /// </summary>
        [StepDefinition("测量电压", Description = "测量直流电压(V)", StepType = StepType.ReadOnly)]
        [InputBinding("Range", "电压量程(V,默认100)")]
        [InputBinding("Nplc", "积分时间NPLC(默认5)")]
        [InputBinding("Samples", "采样次数(默认1)")]
        [OutputBinding("Voltage", "电压值(V)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 测量电压Step()
        {
            if (!IsDeviceConnected())
                return FailResult("测量电压", "设备未连接");

            try
            {
                double range = double.Parse(GetInputValue("Range", "100"));
                double nplc = double.Parse(GetInputValue("Nplc", "5"));
                int samples = int.Parse(GetInputValue("Samples", "1"));

                await ConfigureVoltageAsync(range, nplc);
                double value = await ReadAverageAsync(samples);
                if (double.IsNaN(value))
                    return FailResult("测量电压", "电压采样为空或无效");

                SetOutputValue("Voltage", value.ToString("0.000"));
                SetOutputValue("Result", "成功");
                return OkResult("测量电压", value.ToString("0.0000") + " V");
            }
            catch (Exception ex)
            {
                return FailResult("测量电压", ex.Message);
            }
        }

        /// <summary>
        /// 测量直流电流（默认按 mA 输出，与 FCT 判定单位一致）
        /// </summary>
        [StepDefinition("测量电流", Description = "测量直流电流(mA)", StepType = StepType.ReadOnly)]
        [InputBinding("Range", "电流量程(A,默认0.1；休眠电流用0.1，工作电流用1)")]
        [InputBinding("Nplc", "积分时间NPLC(默认1)")]
        [InputBinding("Samples", "采样次数(默认1)")]
        [OutputBinding("Current", "电流值(mA)")]
        [OutputBinding("CurrentA", "电流值(A)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 测量电流Step()
        {
            if (!IsDeviceConnected())
                return FailResult("测量电流", "设备未连接");

            try
            {
                double range = double.Parse(GetInputValue("Range", "0.1"));
                double nplc = double.Parse(GetInputValue("Nplc", "1"));
                int samples = int.Parse(GetInputValue("Samples", "1"));

                await ConfigureCurrentAsync(range, nplc);
                double amp = await ReadAverageAsync(samples);
                if (double.IsNaN(amp))
                    return FailResult("测量电流", "电流采样为空或无效");

                double mA = amp * 1000.0;
                SetOutputValue("Current", mA.ToString("0.000"));
                SetOutputValue("CurrentA", amp.ToString("0.000000"));
                SetOutputValue("Result", "成功");
                return OkResult("测量电流", mA.ToString("0.000") + " mA");
            }
            catch (Exception ex)
            {
                return FailResult("测量电流", ex.Message);
            }
        }

        /// <summary>
        /// 设置电压测量量程与积分时间（单独配置，后续可在循环里反复 READ? ）
        /// </summary>
        [StepDefinition("设置电压量程", Description = "配置直流电压量程与NPLC", StepType = StepType.SendOnly)]
        [InputBinding("Range", "电压量程(V,默认100)")]
        [InputBinding("Nplc", "积分时间NPLC(默认5)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置电压量程Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置电压量程", "设备未连接");

            try
            {
                double range = double.Parse(GetInputValue("Range", "100"));
                double nplc = double.Parse(GetInputValue("Nplc", "5"));
                await ConfigureVoltageAsync(range, nplc);
                SetOutputValue("Result", "成功");
                return OkResult("设置电压量程", $"量程{range}V NPLC{nplc}");
            }
            catch (Exception ex)
            {
                return FailResult("设置电压量程", ex.Message);
            }
        }

        /// <summary>
        /// 设置电流测量量程与积分时间
        /// </summary>
        [StepDefinition("设置电流量程", Description = "配置直流电流量程与NPLC", StepType = StepType.SendOnly)]
        [InputBinding("Range", "电流量程(A,默认0.1)")]
        [InputBinding("Nplc", "积分时间NPLC(默认1)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置电流量程Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置电流量程", "设备未连接");

            try
            {
                double range = double.Parse(GetInputValue("Range", "0.1"));
                double nplc = double.Parse(GetInputValue("Nplc", "1"));
                await ConfigureCurrentAsync(range, nplc);
                SetOutputValue("Result", "成功");
                return OkResult("设置电流量程", $"量程{range}A NPLC{nplc}");
            }
            catch (Exception ex)
            {
                return FailResult("设置电流量程", ex.Message);
            }
        }

        #region 结果辅助

        private static TestStepResult OkResult(string stepName, string actualValue)
        {
            return new TestStepResult
            {
                StepName = stepName,
                IsSuccess = true,
                ActualValue = actualValue
            };
        }

        private static TestStepResult FailResult(string stepName, string errorMessage)
        {
            return new TestStepResult
            {
                StepName = stepName,
                IsSuccess = false,
                ErrorMessage = errorMessage,
                ActualValue = "执行失败"
            };
        }

        #endregion
    }
}
