using SIAT.ResourceManagement;
using SIAT.TSET;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SIAT.Devices
{
    /// <summary>
    /// 继电器控制设备(双板卡)
    /// 通讯协议：Modbus RTU，线圈功能码(0x05写单个线圈/0x0F写多个线圈/0x01读线圈)
    /// 板卡1: 从站0x05, 线圈地址偏移0x0500, 最多24路
    /// 板卡2: 从站0x06, 线圈地址偏移0x0600, 最多32路
    /// 示例(板卡1第一个继电器打开): 05 05 05 00 FF 00 CRC16
    /// </summary>
    [DeviceDefinition("继电器控制", Description = "Modbus RTU多路继电器控制设备(双板卡)", CommunicationType = CommunicationType.Serial)]
    public class RelayDevice : DeviceBase
    {
        /// <summary>
        /// 板卡配置: 板卡1 从站0x05 偏移0x0500 最多24路; 板卡2 从站0x06 偏移0x0600 最多32路
        /// </summary>
        private static (byte Slave, ushort Offset, int MaxRelays) GetBoardInfo(int board)
        {
            return board switch
            {
                1 => (0x05, (ushort)0x0500, 24),
                2 => (0x06, (ushort)0x0600, 32),
                _ => throw new ArgumentOutOfRangeException(nameof(board), "板卡编号必须为1或2"),
            };
        }

        private int ParseBoard() => int.Parse(GetInputValue("Board", "1"));

        /// <summary>
        /// 写单个继电器
        /// 协议: Modbus功能码05(写单个线圈)
        /// 示例(板卡1第一个继电器打开): 05 05 05 00 FF 00 CRC16
        /// </summary>
        [StepDefinition("写单个继电器", Description = "控制指定继电器开/关", StepType = StepType.SendAndReceive)]
        [InputBinding("Board", "板卡编号(1或2,默认1)")]
        [InputBinding("RelayIndex", "继电器索引(板内,卡1:0-23,卡2:0-31)")]
        [InputBinding("IsOn", "是否开启(true/false)")]
        [OutputBinding("Result", "设置结果")]
        public async Task<TestStepResult> 写单个继电器Step()
        {
            int board = ParseBoard();
            int relayIndex = int.Parse(GetInputValue("RelayIndex", "0"));
            bool isOn = bool.Parse(GetInputValue("IsOn", "false"));

            if (!IsDeviceConnected())
                return FailResult("写单个继电器", "设备未连接");

            try
            {
                var (slave, offset, maxRelays) = GetBoardInfo(board);
                if (relayIndex < 0 || relayIndex >= maxRelays)
                    return FailResult("写单个继电器", $"继电器索引必须在0-{maxRelays - 1}之间");

                ushort address = (ushort)(offset + relayIndex);
                byte[] frame = BuildSingleCoilFrame(slave, address, isOn);
                byte[] response = await SendFrameAsync(frame);

                bool success = VerifyEcho(response, frame, 8);
                SetOutputValue("Result", success ? "成功" : "失败");

                return new TestStepResult
                {
                    StepName = "写单个继电器",
                    IsSuccess = success,
                    ActualValue = success ? $"板卡{board}继电器{relayIndex}{(isOn ? "开启" : "关闭")}成功" : "设置失败"
                };
            }
            catch (Exception ex)
            {
                return FailResult("写单个继电器", ex.Message);
            }
        }

        /// <summary>
        /// 写多个继电器
        /// 协议: Modbus功能码0F(写多个线圈),起始地址为板卡偏移
        /// </summary>
        [StepDefinition("写多个继电器", Description = "批量设置继电器状态", StepType = StepType.SendAndReceive)]
        [InputBinding("Board", "板卡编号(1或2,默认1)")]
        [InputBinding("RelayStates", "继电器状态(逗号分隔,如1,0,1)")]
        [OutputBinding("Result", "设置结果")]
        public async Task<TestStepResult> 写多个继电器Step()
        {
            int board = ParseBoard();
            bool[] relayStates = ParseRelayStates(GetInputValue("RelayStates", ""));

            if (relayStates == null || relayStates.Length == 0)
                return FailResult("写多个继电器", "继电器状态不能为空");

            if (!IsDeviceConnected())
                return FailResult("写多个继电器", "设备未连接");

            try
            {
                var (slave, offset, maxRelays) = GetBoardInfo(board);
                if (relayStates.Length > maxRelays)
                    return FailResult("写多个继电器", $"继电器数量不能超过{maxRelays}");
                byte[] frame = BuildMultipleCoilsFrame(slave, offset, relayStates);
                byte[] response = await SendFrameAsync(frame);

                bool success = VerifyMultiCoilsResponse(response, frame);
                SetOutputValue("Result", success ? "成功" : "失败");

                return new TestStepResult
                {
                    StepName = "写多个继电器",
                    IsSuccess = success,
                    ActualValue = success ? $"板卡{board}批量设置{relayStates.Length}路继电器成功" : "设置失败"
                };
            }
            catch (Exception ex)
            {
                return FailResult("写多个继电器", ex.Message);
            }
        }

        /// <summary>
        /// 写所有继电器
        /// 协议: Modbus功能码0F(写多个线圈,全部通道)
        /// </summary>
        [StepDefinition("写所有继电器", Description = "全部继电器同时开/关", StepType = StepType.SendAndReceive)]
        [InputBinding("Board", "板卡编号(1或2,默认1)")]
        [InputBinding("IsOn", "是否全部开启(true/false)")]
        [OutputBinding("Result", "设置结果")]
        public async Task<TestStepResult> 写所有继电器Step()
        {
            int board = ParseBoard();
            bool isOn = bool.Parse(GetInputValue("IsOn", "false"));

            if (!IsDeviceConnected())
                return FailResult("写所有继电器", "设备未连接");

            try
            {
                var (slave, offset, maxRelays) = GetBoardInfo(board);
                bool[] states = new bool[maxRelays];
                for (int i = 0; i < maxRelays; i++)
                    states[i] = isOn;

                byte[] frame = BuildMultipleCoilsFrame(slave, offset, states);
                byte[] response = await SendFrameAsync(frame);

                bool success = VerifyMultiCoilsResponse(response, frame);
                SetOutputValue("Result", success ? "成功" : "失败");

                return new TestStepResult
                {
                    StepName = "写所有继电器",
                    IsSuccess = success,
                    ActualValue = success ? $"板卡{board}全部继电器{(isOn ? "开启" : "关闭")}成功" : "设置失败"
                };
            }
            catch (Exception ex)
            {
                return FailResult("写所有继电器", ex.Message);
            }
        }

        /// <summary>
        /// 读取所有继电器
        /// 协议: Modbus功能码01(读线圈),从板卡偏移读取该板卡全部继电器
        /// </summary>
        [StepDefinition("读取所有继电器", Description = "读取全部继电器状态", StepType = StepType.ReadOnly)]
        [InputBinding("Board", "板卡编号(1或2,默认1)")]
        [OutputBinding("States", "继电器状态(逗号分隔,1=开0=关)")]
        public async Task<TestStepResult> 读取所有继电器Step()
        {
            int board = ParseBoard();

            if (!IsDeviceConnected())
                return FailResult("读取所有继电器", "设备未连接");

            try
            {
                var (slave, offset, maxRelays) = GetBoardInfo(board);
                byte[] frame = BuildReadCoilsFrame(slave, offset, maxRelays);
                byte[] response = await SendFrameAsync(frame);

                if (response == null || response.Length < 4)
                    return FailResult("读取所有继电器", "返回数据无效");

                bool[] states = ParseCoilsFromResponse(response, maxRelays);
                string statesStr = string.Join(",", states.Select(s => s ? 1 : 0));
                SetOutputValue("States", statesStr);

                return OkResult("读取所有继电器", $"板卡{board}: {statesStr}");
            }
            catch (Exception ex)
            {
                return FailResult("读取所有继电器", ex.Message);
            }
        }

        /// <summary>
        /// 读取继电器
        /// 协议: Modbus功能码01(读线圈,指定起始索引与数量)
        /// </summary>
        [StepDefinition("读取继电器", Description = "读取指定范围的继电器状态", StepType = StepType.ReadOnly)]
        [InputBinding("Board", "板卡编号(1或2,默认1)")]
        [InputBinding("StartIndex", "起始索引(板内,卡1:0-23,卡2:0-31)")]
        [InputBinding("Count", "读取数量")]
        [OutputBinding("States", "继电器状态(逗号分隔,1=开0=关)")]
        public async Task<TestStepResult> 读取继电器Step()
        {
            int board = ParseBoard();
            int startIndex = int.Parse(GetInputValue("StartIndex", "0"));
            int count = int.Parse(GetInputValue("Count", "1"));

            if (!IsDeviceConnected())
                return FailResult("读取继电器", "设备未连接");

            try
            {
                var (slave, offset, maxRelays) = GetBoardInfo(board);
                if (startIndex < 0 || startIndex >= maxRelays)
                    return FailResult("读取继电器", $"起始索引必须在0-{maxRelays - 1}之间");
                if (count <= 0 || startIndex + count > maxRelays)
                    return FailResult("读取继电器", "读取数量超出范围");
                ushort address = (ushort)(offset + startIndex);
                byte[] frame = BuildReadCoilsFrame(slave, address, count);
                byte[] response = await SendFrameAsync(frame);

                if (response == null || response.Length < 4)
                    return FailResult("读取继电器", "返回数据无效");

                bool[] states = ParseCoilsFromResponse(response, count);
                string statesStr = string.Join(",", states.Select(s => s ? 1 : 0));
                SetOutputValue("States", statesStr);

                return OkResult("读取继电器", $"板卡{board}: {statesStr}");
            }
            catch (Exception ex)
            {
                return FailResult("读取继电器", ex.Message);
            }
        }

        

        #region 治具板扩展：电阻卡(0x02)/模拟卡(0x03)/数字卡(0x04)

        /// <summary>
        /// 设置模拟电阻（电阻卡 从站0x02，通道1-3 对应电池温度模拟）
        /// 协议: Modbus功能码10(写多个寄存器)，通道1/2→0x0200，3/4→0x0202，5/6→0x0204，7/8→0x0206
        /// 写入值 = 参数值 / 50，双字拆分(高字在前)
        /// </summary>
        [StepDefinition("设置模拟电阻", Description = "设置电阻模拟卡通道阻值(电池温度模拟)", StepType = StepType.SendAndReceive)]
        [InputBinding("Channel", "通道号(1-8)")]
        [InputBinding("Value", "电阻参数值(与FCT一致,25℃=100,45℃=44,85℃=11)")]
        [OutputBinding("Result", "设置结果")]
        public async Task<TestStepResult> 设置模拟电阻Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置模拟电阻", "设备未连接");

            try
            {
                int channel = int.Parse(GetInputValue("Channel", "1"));
                int value = int.Parse(GetInputValue("Value", "100"));

                ushort startAddress = channel switch
                {
                    1 or 2 => 0x0200,
                    3 or 4 => 0x0202,
                    5 or 6 => 0x0204,
                    7 or 8 => 0x0206,
                    _ => throw new ArgumentOutOfRangeException(nameof(channel), "通道号必须为1-8")
                };

                uint raw = (uint)(value / 50);
                ushort high = (ushort)(raw >> 16);
                ushort low = (ushort)(raw & 0xFFFF);

                byte[] frame = BuildWriteMultipleRegistersFrame(0x02, startAddress, new[] { high, low });
                byte[] response = await SendFrameAsync(frame);
                bool success = VerifyMultiRegistersResponse(response, frame);
                SetOutputValue("Result", success ? "成功" : "失败");
                return success
                    ? OkResult("设置模拟电阻", $"通道{channel} 参数{value}")
                    : FailResult("设置模拟电阻", "设置失败");
            }
            catch (Exception ex)
            {
                return FailResult("设置模拟电阻", ex.Message);
            }
        }

        /// <summary>
        /// 读取模拟电阻当前设定值（电阻卡 从站0x02，功能码03）
        /// </summary>
        [StepDefinition("读取模拟电阻", Description = "读取电阻模拟卡通道的原始设定值", StepType = StepType.ReadOnly)]
        [InputBinding("Channel", "通道号(1-8)")]
        [OutputBinding("RawValue", "原始设定值")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取模拟电阻Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取模拟电阻", "设备未连接");

            try
            {
                int channel = int.Parse(GetInputValue("Channel", "1"));
                ushort startAddress = channel switch
                {
                    1 or 2 => 0x0200,
                    3 or 4 => 0x0202,
                    5 or 6 => 0x0204,
                    7 or 8 => 0x0206,
                    _ => throw new ArgumentOutOfRangeException(nameof(channel), "通道号必须为1-8")
                };

                byte[] frame = BuildReadHoldingRegistersFrame(0x02, startAddress, 2);
                byte[] response = await SendFrameAsync(frame);
                ushort[] values = ParseRegistersFromResponse(response, 2);
                if (values == null)
                    return FailResult("读取模拟电阻", "返回数据无效");

                uint raw = ((uint)values[0] << 16) | values[1];
                SetOutputValue("RawValue", raw.ToString());
                SetOutputValue("Result", "成功");
                return OkResult("读取模拟电阻", $"通道{channel} 原始值{raw}");
            }
            catch (Exception ex)
            {
                return FailResult("读取模拟电阻", ex.Message);
            }
        }

        /// <summary>
        /// 读取0-30V模拟量输入（模拟卡 从站0x03）
        /// 通道1=0x0318(内总压) 通道2=0x0319(外总压) 通道3=0x031A 通道4=0x031B
        /// 原始值单位 0.01V，换算后输出 Voltage(V)
        /// </summary>
        [StepDefinition("读取模拟电压", Description = "读取0-30V模拟量输入(内总压/外总压等)", StepType = StepType.ReadOnly)]
        [InputBinding("Channel", "通道号(1-4，1=内总压，2=外总压)")]
        [OutputBinding("Voltage", "换算电压值(V)")]
        [OutputBinding("RawValue", "原始值(0.01V)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取模拟电压Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取模拟电压", "设备未连接");

            try
            {
                int channel = int.Parse(GetInputValue("Channel", "1"));
                ushort address = channel switch
                {
                    1 => 0x0318,
                    2 => 0x0319,
                    3 => 0x031A,
                    4 => 0x031B,
                    _ => throw new ArgumentOutOfRangeException(nameof(channel), "通道号必须为1-4")
                };

                byte[] frame = BuildReadInputRegistersFrame(0x03, address, 1);
                byte[] response = await SendFrameAsync(frame);
                ushort[] values = ParseRegistersFromResponse(response, 1);
                if (values == null)
                    return FailResult("读取模拟电压", "返回数据无效");

                double voltage = values[0] / 100.0;
                SetOutputValue("Voltage", voltage.ToString("0.00"));
                SetOutputValue("RawValue", values[0].ToString());
                SetOutputValue("Result", "成功");
                return OkResult("读取模拟电压", $"通道{channel} {voltage:0.00} V");
            }
            catch (Exception ex)
            {
                return FailResult("读取模拟电压", ex.Message);
            }
        }

        /// <summary>
        /// 读取终端电阻（模拟卡 从站0x03，SW_Rx2 地址0x0308，双字）
        /// </summary>
        [StepDefinition("读取终端电阻", Description = "读取CAN终端电阻值(Ω)", StepType = StepType.ReadOnly)]
        [OutputBinding("Resistance", "终端电阻(Ω)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取终端电阻Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取终端电阻", "设备未连接");

            try
            {
                byte[] frame = BuildReadInputRegistersFrame(0x03, 0x0308, 2);
                byte[] response = await SendFrameAsync(frame);
                ushort[] values = ParseRegistersFromResponse(response, 2);
                if (values == null)
                    return FailResult("读取终端电阻", "返回数据无效");

                uint raw = ((uint)values[0] << 16) | values[1];
                SetOutputValue("Resistance", raw.ToString());
                SetOutputValue("Result", "成功");
                return OkResult("读取终端电阻", raw + " Ω");
            }
            catch (Exception ex)
            {
                return FailResult("读取终端电阻", ex.Message);
            }
        }

        /// <summary>
        /// 设置模拟量输出（模拟卡 从站0x03，功能码06）
        /// 类型: 4_20mA1=0x0300 4_20mA2=0x0301 0_10V1=0x0303 0_10V2=0x0302
        /// </summary>
        [StepDefinition("设置模拟量输出", Description = "设置4-20mA或0-10V模拟量输出", StepType = StepType.SendAndReceive)]
        [InputBinding("Type", "类型(4_20mA1/4_20mA2/0_10V1/0_10V2)")]
        [InputBinding("Value", "输出原始值")]
        [OutputBinding("Result", "设置结果")]
        public async Task<TestStepResult> 设置模拟量输出Step()
        {
            if (!IsDeviceConnected())
                return FailResult("设置模拟量输出", "设备未连接");

            try
            {
                string type = GetInputValue("Type", "4_20mA1");
                ushort value = ushort.Parse(GetInputValue("Value", "0"));
                ushort address = type switch
                {
                    "4_20mA1" => 0x0300,
                    "4_20mA2" => 0x0301,
                    "0_10V1" => 0x0303,
                    "0_10V2" => 0x0302,
                    _ => throw new ArgumentOutOfRangeException(nameof(type), "类型必须为4_20mA1/4_20mA2/0_10V1/0_10V2")
                };

                byte[] frame = BuildWriteSingleRegisterFrame(0x03, address, value);
                byte[] response = await SendFrameAsync(frame);
                bool success = response != null && response.Length >= 8 && response[0] == 0x03 && response[1] == 0x06;
                SetOutputValue("Result", success ? "成功" : "失败");
                return success
                    ? OkResult("设置模拟量输出", $"{type}={value}")
                    : FailResult("设置模拟量输出", "设置失败");
            }
            catch (Exception ex)
            {
                return FailResult("设置模拟量输出", ex.Message);
            }
        }

        /// <summary>
        /// 读取数字输入DI（数字信号卡 从站0x04，功能码04）
        /// 高边: 通道1-8 → 0x041C/0x0403/0x041B/0x0402/0x041A/0x0401/0x0419/0x0400
        /// 低边: 通道1-8 → 0x0418/0x042A/0x042B/0x042C/0x042D/0x042E/0x042F/0x0430
        /// </summary>
        [StepDefinition("读取数字输入", Description = "读取DI高低边数字输入状态", StepType = StepType.ReadOnly)]
        [InputBinding("Type", "类型(High=高边,Low=低边)")]
        [InputBinding("Channel", "通道号(1-8)")]
        [OutputBinding("State", "输入状态(1=有信号,0=无信号)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 读取数字输入Step()
        {
            if (!IsDeviceConnected())
                return FailResult("读取数字输入", "设备未连接");

            try
            {
                string type = GetInputValue("Type", "High");
                int channel = int.Parse(GetInputValue("Channel", "1"));

                ushort address;
                if (type.Equals("High", StringComparison.OrdinalIgnoreCase))
                {
                    address = channel switch
                    {
                        1 => 0x041C, 2 => 0x0403, 3 => 0x041B, 4 => 0x0402,
                        5 => 0x041A, 6 => 0x0401, 7 => 0x0419, 8 => 0x0400,
                        _ => throw new ArgumentOutOfRangeException(nameof(channel), "通道号必须为1-8")
                    };
                }
                else
                {
                    address = channel switch
                    {
                        1 => 0x0418, 2 => 0x042A, 3 => 0x042B, 4 => 0x042C,
                        5 => 0x042D, 6 => 0x042E, 7 => 0x042F, 8 => 0x0430,
                        _ => throw new ArgumentOutOfRangeException(nameof(channel), "通道号必须为1-8")
                    };
                }

                byte[] frame = BuildReadInputRegistersFrame(0x04, address, 1);
                byte[] response = await SendFrameAsync(frame);
                ushort[] values = ParseRegistersFromResponse(response, 1);
                if (values == null)
                    return FailResult("读取数字输入", "返回数据无效");

                int state = values[0] != 0 ? 1 : 0;
                SetOutputValue("State", state.ToString());
                SetOutputValue("Result", "成功");
                return OkResult("读取数字输入", $"{type}通道{channel}={state}");
            }
            catch (Exception ex)
            {
                return FailResult("读取数字输入", ex.Message);
            }
        }

        /// <summary>
        /// 继电器与治具板整体初始化：两卡全断（对应 FCT InitAllRelays）
        /// </summary>
        [StepDefinition("继电器全部复位", Description = "关闭板卡1与板卡2全部继电器", StepType = StepType.SendAndReceive)]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 继电器全部复位Step()
        {
            if (!IsDeviceConnected())
                return FailResult("继电器全部复位", "设备未连接");

            try
            {
                bool[] states1 = new bool[24];
                byte[] frame1 = BuildMultipleCoilsFrame(0x05, 0x0500, states1);
                byte[] resp1 = await SendFrameAsync(frame1);
                bool ok1 = VerifyMultiCoilsResponse(resp1, frame1);

                bool[] states2 = new bool[32];
                byte[] frame2 = BuildMultipleCoilsFrame(0x06, 0x0600, states2);
                byte[] resp2 = await SendFrameAsync(frame2);
                bool ok2 = VerifyMultiCoilsResponse(resp2, frame2);

                bool success = ok1 && ok2;
                SetOutputValue("Result", success ? "成功" : "失败");
                return success
                    ? OkResult("继电器全部复位", "两卡全部关闭")
                    : FailResult("继电器全部复位", "复位失败");
            }
            catch (Exception ex)
            {
                return FailResult("继电器全部复位", ex.Message);
            }
        }

        #endregion

        #region 帧构建与解析

        /// <summary>
        /// 构建写单个线圈帧(0x05)
        /// ON=0xFF00, OFF=0x0000
        /// </summary>
        private static byte[] BuildSingleCoilFrame(byte slave, ushort address, bool isOn)
        {
            byte[] frame = new byte[8];
            frame[0] = slave;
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

        /// <summary>
        /// 构建写多个线圈帧(0x0F),线圈按位打包(LSB优先)
        /// </summary>
        private static byte[] BuildMultipleCoilsFrame(byte slave, ushort startAddress, bool[] states)
        {
            int qty = states.Length;
            int byteCount = (qty + 7) / 8;
            byte[] frame = new byte[7 + byteCount + 2];
            frame[0] = slave;
            frame[1] = 0x0F;
            frame[2] = (byte)((startAddress >> 8) & 0xFF);
            frame[3] = (byte)(startAddress & 0xFF);
            frame[4] = (byte)((qty >> 8) & 0xFF);
            frame[5] = (byte)(qty & 0xFF);
            frame[6] = (byte)byteCount;

            for (int i = 0; i < qty; i++)
            {
                if (states[i])
                    frame[7 + i / 8] |= (byte)(1 << (i % 8));
            }

            byte[] crc = CalculateCRC(frame, 7 + byteCount);
            frame[7 + byteCount] = crc[0];
            frame[8 + byteCount] = crc[1];
            return frame;
        }

        /// <summary>
        /// 构建读线圈帧(0x01)
        /// </summary>
        private static byte[] BuildReadCoilsFrame(byte slave, ushort startAddress, int count)
        {
            byte[] frame = new byte[8];
            frame[0] = slave;
            frame[1] = 0x01;
            frame[2] = (byte)((startAddress >> 8) & 0xFF);
            frame[3] = (byte)(startAddress & 0xFF);
            frame[4] = (byte)((count >> 8) & 0xFF);
            frame[5] = (byte)(count & 0xFF);

            byte[] crc = CalculateCRC(frame, 6);
            frame[6] = crc[0];
            frame[7] = crc[1];
            return frame;
        }

        /// <summary>
        /// 从读线圈响应解析状态(按位打包,LSB优先)
        /// 响应: [slave][0x01][byteCount][data...][CRC]
        /// </summary>
        private static bool[] ParseCoilsFromResponse(byte[] response, int count)
        {
            bool[] states = new bool[count];
            if (response == null || response.Length < 4)
                return states;

            for (int i = 0; i < count; i++)
            {
                int byteIdx = 3 + i / 8;
                if (byteIdx < response.Length)
                {
                    states[i] = (response[byteIdx] & (1 << (i % 8))) != 0;
                }
            }
            return states;
        }

        private static bool[] ParseRelayStates(string statesStr)
        {
            if (string.IsNullOrWhiteSpace(statesStr))
                return Array.Empty<bool>();

            return statesStr
                .Split(',')
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .Select(p => p == "1" || p.Equals("true", StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        /// <summary>
        /// 校验写单个线圈的回显响应(8字节完全一致)
        /// </summary>
        private static bool VerifyEcho(byte[] response, byte[] sentFrame, int checkLength)
        {
            if (response == null || response.Length < checkLength || sentFrame.Length < checkLength)
                return false;

            for (int i = 0; i < checkLength; i++)
            {
                if (response[i] != sentFrame[i])
                    return false;
            }
            return true;
        }

        /// <summary>
        /// 校验写多个线圈响应(0x0F): 响应前6字节(从站,功能码,起始地址,数量)须与请求一致
        /// </summary>
        private static bool VerifyMultiCoilsResponse(byte[] response, byte[] sentFrame)
        {
            const int checkLength = 6;
            if (response == null || response.Length < 8 || sentFrame.Length < checkLength)
                return false;

            for (int i = 0; i < checkLength; i++)
            {
                if (response[i] != sentFrame[i])
                    return false;
            }
            return true;
        }

        private async Task<byte[]> SendFrameAsync(byte[] frame)
        {
            await SendDataAsync(frame);
            await Task.Delay(600);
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

        /// <summary>
        /// 构建读输入寄存器帧(0x04)
        /// </summary>
        private static byte[] BuildReadInputRegistersFrame(byte slave, ushort startAddress, int count)
        {
            byte[] frame = new byte[8];
            frame[0] = slave;
            frame[1] = 0x04;
            frame[2] = (byte)((startAddress >> 8) & 0xFF);
            frame[3] = (byte)(startAddress & 0xFF);
            frame[4] = (byte)((count >> 8) & 0xFF);
            frame[5] = (byte)(count & 0xFF);
            byte[] crc = CalculateCRC(frame, 6);
            frame[6] = crc[0];
            frame[7] = crc[1];
            return frame;
        }

        /// <summary>
        /// 构建读保持寄存器帧(0x03)
        /// </summary>
        private static byte[] BuildReadHoldingRegistersFrame(byte slave, ushort startAddress, int count)
        {
            byte[] frame = new byte[8];
            frame[0] = slave;
            frame[1] = 0x03;
            frame[2] = (byte)((startAddress >> 8) & 0xFF);
            frame[3] = (byte)(startAddress & 0xFF);
            frame[4] = (byte)((count >> 8) & 0xFF);
            frame[5] = (byte)(count & 0xFF);
            byte[] crc = CalculateCRC(frame, 6);
            frame[6] = crc[0];
            frame[7] = crc[1];
            return frame;
        }

        /// <summary>
        /// 构建写单个寄存器帧(0x06)
        /// </summary>
        private static byte[] BuildWriteSingleRegisterFrame(byte slave, ushort address, ushort value)
        {
            byte[] frame = new byte[8];
            frame[0] = slave;
            frame[1] = 0x06;
            frame[2] = (byte)((address >> 8) & 0xFF);
            frame[3] = (byte)(address & 0xFF);
            frame[4] = (byte)((value >> 8) & 0xFF);
            frame[5] = (byte)(value & 0xFF);
            byte[] crc = CalculateCRC(frame, 6);
            frame[6] = crc[0];
            frame[7] = crc[1];
            return frame;
        }

        /// <summary>
        /// 构建写多个寄存器帧(0x10)
        /// </summary>
        private static byte[] BuildWriteMultipleRegistersFrame(byte slave, ushort startAddress, ushort[] values)
        {
            int qty = values.Length;
            byte[] frame = new byte[7 + qty * 2 + 2];
            frame[0] = slave;
            frame[1] = 0x10;
            frame[2] = (byte)((startAddress >> 8) & 0xFF);
            frame[3] = (byte)(startAddress & 0xFF);
            frame[4] = (byte)((qty >> 8) & 0xFF);
            frame[5] = (byte)(qty & 0xFF);
            frame[6] = (byte)(qty * 2);

            for (int i = 0; i < qty; i++)
            {
                frame[7 + i * 2] = (byte)((values[i] >> 8) & 0xFF);
                frame[8 + i * 2] = (byte)(values[i] & 0xFF);
            }

            byte[] crc = CalculateCRC(frame, 7 + qty * 2);
            frame[7 + qty * 2] = crc[0];
            frame[8 + qty * 2] = crc[1];
            return frame;
        }

        /// <summary>
        /// 解析寄存器读取响应 [slave][fc][byteCount][data...][CRC]
        /// </summary>
        private static ushort[] ParseRegistersFromResponse(byte[] response, int count)
        {
            if (response == null || response.Length < 5 + count * 2)
                return null;

            ushort[] result = new ushort[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = (ushort)((response[3 + i * 2] << 8) | response[4 + i * 2]);
            }
            return result;
        }

        /// <summary>
        /// 校验写多个寄存器响应(0x10): 前6字节与请求一致
        /// </summary>
        private static bool VerifyMultiRegistersResponse(byte[] response, byte[] sentFrame)
        {
            const int checkLength = 6;
            if (response == null || response.Length < 8 || sentFrame.Length < checkLength)
                return false;

            for (int i = 0; i < checkLength; i++)
            {
                if (response[i] != sentFrame[i])
                    return false;
            }
            return true;
        }

        #endregion

        #region 辅助方法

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
