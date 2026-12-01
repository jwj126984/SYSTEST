using SIAT.ResourceManagement;
using SIAT.TSET;
using System;
using System.Threading.Tasks;

namespace SIAT.Devices
{
    /// <summary>
    /// 治具控制板（Modbus RTU，独立串口，从站地址 0x01）
    /// 线圈地址与 FCT ToolControlHelper 一致：
    ///   DL1=0x0111  DL2=0x0108  DL3=0x0110  DL4=0x0107  DH1=0x0106  DH2=0x010F
    /// 典型用途：DL2=治具夹紧/复位，DL3+DL4=合格按钮灯
    /// 说明：FCT 中 DI/NTC 的读取方法（ReadToolControlData）是空实现，实际未启用；
    ///      本设备只实现已确认可用的输出控制。
    /// </summary>
    [DeviceDefinition("治具控制板", Description = "治具控制板(Modbus RTU)，高低边输出控制", CommunicationType = CommunicationType.Serial)]
    public class ToolControlDevice : DeviceBase
    {
        private const byte Slave = 0x01;

        private static ushort GetCoilAddress(string channel)
        {
            return channel.ToUpperInvariant() switch
            {
                "DL1" => 0x0111,
                "DL2" => 0x0108,
                "DL3" => 0x0110,
                "DL4" => 0x0107,
                "DH1" => 0x0106,
                "DH2" => 0x010F,
                _ => throw new ArgumentOutOfRangeException(nameof(channel), "通道必须为DL1-DL4或DH1-DH2")
            };
        }

        /// <summary>
        /// 设置单个治具输出
        /// </summary>
        [StepDefinition("设置治具输出", Description = "控制DL/DH通道输出", StepType = StepType.SendAndReceive)]
        [InputBinding("Channel", "通道(DL1/DL2/DL3/DL4/DH1/DH2)")]
        [InputBinding("Enable", "是否输出(true/false)")]
        [OutputBinding("Result", "设置结果")]
        public async Task<TestStepResult> 设置治具输出Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置治具输出", "设备未连接");

            try
            {
                string channel = GetInputValue("Channel", "DL2");
                bool enable = bool.Parse(GetInputValue("Enable", "true"));
                ushort address = GetCoilAddress(channel);

                byte[] frame = BuildSingleCoilFrame(address, enable);
                byte[] response = await SendFrameAsync(frame);
                bool success = response != null && response.Length >= 8
                               && response[0] == Slave && response[1] == 0x05
                               && (response[4] == 0xFF && response[5] == 0x00) == enable;

                SetOutputValue("Result", success ? "成功" : "失败");
                return success
                    ? OkResult("设置治具输出", $"{channel}{(enable ? "开启" : "关闭")}")
                    : FailResult("设置治具输出", "设置失败");
            }
            catch (Exception ex)
            {
                return FailResult("设置治具输出", ex.Message);
            }
        }

        /// <summary>
        /// 治具复位（DL2 先断后合，对应 FCT NewCanHelper.RESET）
        /// </summary>
        [StepDefinition("治具复位", Description = "DL2断开后重新夹紧，复位治具", StepType = StepType.SendAndReceive)]
        [InputBinding("DelayMs", "断开后等待(ms,默认200)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 治具复位Step()
        {
            if (!IsDeviceConnected())
                return FailResult("治具复位", "设备未连接");

            try
            {
                int delayMs = int.Parse(GetInputValue("DelayMs", "200"));

                byte[] offFrame = BuildSingleCoilFrame(0x0108, false);
                await SendFrameAsync(offFrame);
                await Task.Delay(delayMs);

                byte[] onFrame = BuildSingleCoilFrame(0x0108, true);
                await SendFrameAsync(onFrame);

                SetOutputValue("Result", "成功");
                return OkResult("治具复位", "DL2已重新夹紧");
            }
            catch (Exception ex)
            {
                return FailResult("治具复位", ex.Message);
            }
        }

        /// <summary>
        /// 合格按钮灯控制（DL3+DL4 同步，对应 FCT ControlButtonLamp）
        /// </summary>
        [StepDefinition("设置按钮灯", Description = "DL3与DL4同步输出，控制合格按钮灯", StepType = StepType.SendAndReceive)]
        [InputBinding("Enable", "是否点亮(true/false)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 设置按钮灯Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置按钮灯", "设备未连接");

            try
            {
                bool enable = bool.Parse(GetInputValue("Enable", "true"));

                byte[] frame3 = BuildSingleCoilFrame(0x0110, enable);
                byte[] resp3 = await SendFrameAsync(frame3);
                await Task.Delay(20);

                byte[] frame4 = BuildSingleCoilFrame(0x0107, enable);
                byte[] resp4 = await SendFrameAsync(frame4);

                bool ok3 = resp3 != null && resp3.Length >= 8 && resp3[1] == 0x05;
                bool ok4 = resp4 != null && resp4.Length >= 8 && resp4[1] == 0x05;

                SetOutputValue("Result", (ok3 && ok4) ? "成功" : "失败");
                return (ok3 && ok4)
                    ? OkResult("设置按钮灯", enable ? "按钮灯点亮" : "按钮灯熄灭")
                    : FailResult("设置按钮灯", "控制失败");
            }
            catch (Exception ex)
            {
                return FailResult("设置按钮灯", ex.Message);
            }
        }

        #region 帧构建与解析

        private static byte[] BuildSingleCoilFrame(ushort address, bool isOn)
        {
            byte[] frame = new byte[8];
            frame[0] = Slave;
            frame[1] = 0x05;
            frame[2] = (byte)((address >> 8) & 0xFF);
            frame[3] = (byte)(address & 0xFF);
            frame[4] = isOn ? (byte)0xFF : (byte)0x00;
            frame[5] = 0x00;

            byte[] crc = CalculateCRC(frame, 6);
            frame[6] = crc[0];
            frame[7] = crc[1];
            return frame;
        }

        private async Task<byte[]> SendFrameAsync(byte[] frame)
        {
            await SendDataAsync(frame);
            await Task.Delay(300);
            return await ReceiveDataAsync(true);
        }

        private static byte[] CalculateCRC(byte[] data, int length)
        {
            ushort crc = 0xFFFF;
            for (int i = 0; i < length; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 0x0001) == 1)
                    {
                        crc >>= 1;
                        crc ^= 0xA001;
                    }
                    else
                    {
                        crc >>= 1;
                    }
                }
            }
            return new byte[] { (byte)(crc & 0xFF), (byte)((crc >> 8) & 0xFF) };
        }

        #endregion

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
