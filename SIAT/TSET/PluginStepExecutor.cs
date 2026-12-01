using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SIAT.TSET
{
    /// <summary>
    /// 插件步骤执行器 - 负责执行插件式步骤，根据步骤名称调用对应的方法
    /// </summary>
    public class PluginStepExecutor
    {
        private readonly Dictionary<string, object> _inputParams;
        private readonly Dictionary<string, object> _outputParams = new Dictionary<string, object>();
        private readonly object _stepProgressCallback;
        private readonly Dictionary<string, SIAT.CommunicationManagement.ICommunication> _deviceCommunications;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="variables">输入参数字典</param>
        /// <param name="stepProgressCallback">步骤进度回调对象</param>
        public PluginStepExecutor(Dictionary<string, object>? variables = null, object? stepProgressCallback = null)
        {
            _inputParams = variables ?? new Dictionary<string, object>();
            _stepProgressCallback = stepProgressCallback;
            _deviceCommunications = new Dictionary<string, SIAT.CommunicationManagement.ICommunication>();
        }

        /// <summary>
        /// 设置设备通信实例
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="communication">通信实例</param>
        public void SetDeviceCommunication(string deviceName, SIAT.CommunicationManagement.ICommunication communication)
        {
            if (!string.IsNullOrEmpty(deviceName) && communication != null)
            {
                _deviceCommunications[deviceName] = communication;
            }
        }

        /// <summary>
        /// 设置所有设备通信实例
        /// </summary>
        /// <param name="deviceCommunications">设备通信实例字典</param>
        public void SetAllDeviceCommunications(Dictionary<string, SIAT.CommunicationManagement.ICommunication> deviceCommunications)
        {
            if (deviceCommunications != null)
            {
                foreach (var item in deviceCommunications)
                {
                    _deviceCommunications[item.Key] = item.Value;
                }
            }
        }

        /// <summary>
        /// 执行插件步骤（支持输入参数）
        /// </summary>
        /// <param name="stepName">步骤名称</param>
        /// <param name="inputParams">输入参数</param>
        /// <returns>测试步骤执行结果</returns>
        public async Task<TestStepResult> ExecutePluginStepAsync(string stepName, Dictionary<string, object>? inputParams)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var result = new TestStepResult { StepName = stepName };

            try
            {
                // 通知步骤开始
                NotifyStepProgress(stepName, 0, "开始执行插件步骤");

                // 清空输出参数，确保每次步骤执行的输出独立
                _outputParams.Clear();

                // 根据步骤名称调用对应的方法
                var methodName = GetMethodNameFromStepName(stepName);
                var method = GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);

                if (method != null)
                {
                    // 如果有输入参数，将其合并到_inputParams中
            if (inputParams != null)
            {
                foreach (var param in inputParams)
                {
                    _inputParams[param.Key] = param.Value;
                }
            }

                    // 调用对应方法执行步骤
                    object? methodResult = method.Invoke(this, null);

                    // 处理方法返回值
                    if (methodResult is Task<TestStepResult> taskResult)
                    {
                        result = await taskResult;
                    }
                    else if (methodResult is TestStepResult syncResult)
                    {
                        result = syncResult;
                    }
                    else
                    {
                        // 方法没有返回值，默认设置为成功
                        result.IsSuccess = true;
                        result.ActualValue = "执行完成";
                    }
                }
                else
                {
                    // 未找到对应的方法
                    result.IsSuccess = false;
                    result.ErrorMessage = $"未找到对应的插件步骤方法: {methodName}";
                    result.ActualValue = "方法不存在";
                }

                stopwatch.Stop();
                result.Duration = stopwatch.Elapsed;
                
                // 设置输出值，仅包含通过SetOutputValue设置的输出参数
                result.OutputValues = new Dictionary<string, object>(_outputParams);

                // 通知步骤完成
                NotifyStepProgress(stepName, 100, result.IsSuccess ? "执行完成" : "执行失败");

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                result.Duration = stopwatch.Elapsed;
                result.IsSuccess = false;
                result.ErrorMessage = ex.Message;
                result.ActualValue = "执行异常";

                // 通知步骤失败
                NotifyStepProgress(stepName, 100, "执行失败");

                return result;
            }
        }

        /// <summary>
        /// 通过设备发送数据
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="data">要发送的数据</param>
        /// <returns>发送结果</returns>
        protected async Task<string> SendDataAsync(string deviceName, string data)
        {
            if (_deviceCommunications.TryGetValue(deviceName, out var communication))
            {
                return await communication.SendAsync(data);
            }
            throw new InvalidOperationException($"设备 {deviceName} 未绑定或未连接");
        }

        /// <summary>
        /// 通过设备发送字节数据
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="data">要发送的字节数据</param>
        /// <returns>发送结果</returns>
        protected async Task<string> SendDataAsync(string deviceName, byte[] data)
        {
            if (_deviceCommunications.TryGetValue(deviceName, out var communication))
            {
                return await communication.SendAsync(data);
            }
            throw new InvalidOperationException($"设备 {deviceName} 未绑定或未连接");
        }

        /// <summary>
        /// 通过设备接收数据
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <returns>接收到的数据</returns>
        protected async Task<string> ReceiveDataAsync(string deviceName)
        {
            if (_deviceCommunications.TryGetValue(deviceName, out var communication))
            {
                return await communication.ReceiveAsync();
            }
            throw new InvalidOperationException($"设备 {deviceName} 未绑定或未连接");
        }

        /// <summary>
        /// 通过设备接收字节数据
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="asBytes">是否以字节形式接收</param>
        /// <returns>接收到的字节数据</returns>
        protected async Task<byte[]> ReceiveDataAsync(string deviceName, bool asBytes = true)
        {
            if (_deviceCommunications.TryGetValue(deviceName, out var communication))
            {
                // 调用现有的ReceiveAsync方法获取字符串数据
                string response = await communication.ReceiveAsync();
                // 将字符串转换为字节数组
                return System.Text.Encoding.UTF8.GetBytes(response);
            }
            throw new InvalidOperationException($"设备 {deviceName} 未绑定或未连接");
        }

        /// <summary>
        /// 检查设备是否已连接
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <returns>设备是否已连接</returns>
        protected bool IsDeviceConnected(string deviceName)
        {
            if (_deviceCommunications.TryGetValue(deviceName, out var communication))
            {
                return communication.IsConnected;
            }
            return false;
        }

        /// <summary>
        /// 从步骤名称获取方法名称
        /// </summary>
        /// <param name="stepName">步骤名称</param>
        /// <returns>方法名称</returns>
        private string GetMethodNameFromStepName(string stepName)
        {
            // 简单处理：将步骤名称转换为PascalCase格式作为方法名
            // 移除特殊字符，将空格后的首字母大写
            var parts = stepName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var methodName = string.Empty;

            foreach (var part in parts)
            {
                if (!string.IsNullOrEmpty(part))
                {
                    // 将首字母大写，其余小写
                    methodName += char.ToUpper(part[0]) + part.Substring(1).ToLower();
                }
            }

            // 添加Step后缀以区分方法
            return methodName + "Step";
        }

        /// <summary>
        /// 通知步骤进度
        /// </summary>
        /// <param name="stepName">步骤名称</param>
        /// <param name="progress">进度百分比</param>
        /// <param name="message">进度消息</param>
        private void NotifyStepProgress(string stepName, int progress, string message)
        {
            if (_stepProgressCallback != null)
            {
                try
                {
                    // 直接调用TestExecutionEngine的StepProgress事件
                    // 查找StepProgress事件字段
                    var stepProgressField = _stepProgressCallback.GetType().GetField("StepProgress", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (stepProgressField != null)
                    {
                        var stepProgressDelegate = stepProgressField.GetValue(_stepProgressCallback) as EventHandler<TestStepProgressEventArgs>;
                        if (stepProgressDelegate != null)
                        {
                            // 创建进度事件参数并触发事件
                            var eventArgs = new TestStepProgressEventArgs(stepName, progress, message);
                            stepProgressDelegate.Invoke(this, eventArgs);
                        }
                    }
                }
                catch { }
            }
        }

        /// <summary>
        /// 分析插件步骤方法的输入和输出绑定
        /// 通过特性（Attribute）识别输入和输出变量
        /// </summary>
        /// <param name="methodName">插件步骤方法名称</param>
        /// <returns>输入绑定和输出绑定列表</returns>
        public static (List<SIAT.InputBindingItem>, List<SIAT.OutputBindingItem>) AnalyzeBindingsFromMethodBody(string methodName)
        {
            var inputBindings = new List<SIAT.InputBindingItem>();
            var outputBindings = new List<SIAT.OutputBindingItem>();

            try
            {
                var executorType = typeof(PluginStepExecutor);
                var method = executorType.GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);

                if (method != null)
                {
                    foreach (var attr in method.GetCustomAttributes<InputBindingAttribute>(false))
                    {
                        bool isJudgeMode = attr.Name == VariableDisplayParams.Mode;
                        inputBindings.Add(new SIAT.InputBindingItem
                        {
                            Name = attr.Name,
                            InputDescription = attr.Description,
                            ValueType = BindingValueType.DirectValue,
                            DirectValue = isJudgeMode ? VariableDisplayParams.ModeDisplayOnly : string.Empty,
                            InputVariable = new SIAT.ProjectVariable()
                        });
                    }

                    foreach (var attr in method.GetCustomAttributes<OutputBindingAttribute>(false))
                    {
                        outputBindings.Add(new SIAT.OutputBindingItem
                        {
                            Name = attr.Name,
                            OutputDescription = attr.Description,
                            OutputVariable = new SIAT.ProjectVariable()
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                // 分析失败时返回空列表
                System.Diagnostics.Debug.WriteLine($"分析绑定失败: {ex.Message}");
            }

            return (inputBindings, outputBindings);
        }



        

        /// <summary>
        /// 获取输入绑定变量的值
        /// </summary>
        /// <param name="name">输入绑定的Name属性值</param>
        /// <param name="defaultValue">默认值</param>
        /// <returns>变量值，如果不存在返回默认值</returns>
        protected string GetInputValue(string name, string defaultValue = default)
        {
            try
            {
                // 直接从_inputParams中获取对应的值
                if (_inputParams.TryGetValue(name, out var value))
                {
                    return value?.ToString() ?? defaultValue;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"获取输入值失败: {ex.Message}");
            }
            
            return defaultValue;
        }

        /// <summary>
        /// 设置输出绑定变量的值
        /// </summary>
        /// <param name="variableName">变量名称</param>
        /// <param name="value">变量值</param>
        /// <remarks>输出值将通过返回结果传递给TestExecutionEngine，此方法现在仅用于内部记录</remarks>
        protected void SetOutputValue(string variableName, object value)
        {
            // 记录输出值，实际输出将通过返回结果传递
            _outputParams[variableName] = value;
        }

        /// <summary>
        /// 检查输入变量是否存在
        /// </summary>
        /// <param name="variableName">变量名称</param>
        /// <returns>是否存在</returns>
        protected bool HasInputValue(string variableName)
        {
            return _inputParams.ContainsKey(variableName);
        }

        /// <summary>
        /// 检测插件步骤执行时使用的绑定
        /// 通过特性（Attribute）识别输入和输出变量
        /// </summary>
        /// <param name="stepName">步骤名称</param>
        /// <returns>实际使用的输入和输出绑定</returns>
        public (List<string> usedInputVariables, List<string> usedOutputVariables) DetectUsedBindings(string stepName)
        {
            var usedInputVariables = new List<string>();
            var usedOutputVariables = new List<string>();

            try
            {
                // 获取对应的方法名称
                var methodName = GetMethodNameFromStepName(stepName);
                var method = GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);

                if (method != null)
                {
                    foreach (var attr in method.GetCustomAttributes<InputBindingAttribute>(false))
                        usedInputVariables.Add(attr.Name);

                    foreach (var attr in method.GetCustomAttributes<OutputBindingAttribute>(false))
                        usedOutputVariables.Add(attr.Name);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"检测绑定使用情况失败: {ex.Message}");
            }

            return (usedInputVariables, usedOutputVariables);
        }









        #region 插件步骤方法
        // ==================== 插件步骤方法 ==================== // ==================== // ==================== // ==================== // ==================== // ====================
        // 注意：以下方法为示例，实际使用时需要根据具体的插件步骤名称创建对应的方法
        // 方法命名规则：步骤名称转换为PascalCase后添加Step后缀



        [InputBinding("time", "延时时间(ms)")]
        public async Task<TestStepResult> 延时Step()
        {
            string time = GetInputValue("time", "");

            Thread.Sleep(int.Parse(time));

            return new TestStepResult
            {
                StepName = "延时时间",
                IsSuccess = true,
                ActualValue = "成功",
                Duration = TimeSpan.FromMilliseconds(1000)
            };

        }

        [OutputBinding("CurrentTime", "当前时间")]
        public async Task<TestStepResult> 获取当前时间Step()
        {
            string currentTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");

            SetOutputValue("CurrentTime", currentTime);

            return new TestStepResult
            {
                StepName = "获取当前时间",
                IsSuccess = true,
                ActualValue = currentTime,
                Duration = TimeSpan.FromMilliseconds(100)
            };
        }

        /// <summary>
        /// 变量显示步骤：读取绑定变量的当前值；可按本步骤配置判断，也可只显示。
        /// 判断条件跟着步骤走，变量本身不再保存合格值。
        /// </summary>
        [InputBinding(VariableDisplayParams.Variable, "显示变量")]
        [InputBinding(VariableDisplayParams.Mode, "判断方式（不判断只显示/合格值判断/范围判断）")]
        [InputBinding(VariableDisplayParams.Expected, "合格值")]
        [InputBinding(VariableDisplayParams.Min, "下限")]
        [InputBinding(VariableDisplayParams.Max, "上限")]
        public async Task<TestStepResult> 变量显示Step()
        {
            string variableValue = GetInputValue(VariableDisplayParams.Variable, string.Empty);
            string mode = GetInputValue(VariableDisplayParams.Mode, string.Empty);
            string expected = GetInputValue(VariableDisplayParams.Expected, string.Empty);
            string min = GetInputValue(VariableDisplayParams.Min, string.Empty);
            string max = GetInputValue(VariableDisplayParams.Max, string.Empty);

            bool pass = VariableDisplayParams.Evaluate(mode, variableValue, expected, min, max, out string message);
            bool judged = !VariableDisplayParams.IsDisplayOnly(mode);

            await Task.CompletedTask;

            return new TestStepResult
            {
                StepName = "变量显示",
                IsSuccess = pass,
                IsJudged = judged,
                ActualValue = variableValue,
                ErrorMessage = pass ? string.Empty : message,
                Duration = TimeSpan.FromMilliseconds(100)
            };
        }

        /// <summary>
        /// 加法步骤：计算两个值的和。输入A + 输入B，结果可通过输出绑定写回变量。
        /// </summary>
        [InputBinding("ValueA", "值A")]
        [InputBinding("ValueB", "值B")]
        [OutputBinding("Result", "计算结果")]
        public async Task<TestStepResult> 加法Step()
        {
            string a = GetInputValue("ValueA", "0");
            string b = GetInputValue("ValueB", "0");
            double result = ParseDouble(a) + ParseDouble(b);
            string resultStr = FormatResult(result);

            SetOutputValue("Result", resultStr);
            await Task.CompletedTask;

            return new TestStepResult
            {
                StepName = "加法",
                IsSuccess = true,
                ActualValue = resultStr,
                Duration = TimeSpan.FromMilliseconds(100)
            };
        }

        /// <summary>
        /// 减法步骤：计算两个值的差。输入A - 输入B，结果可通过输出绑定写回变量。
        /// </summary>
        [InputBinding("ValueA", "值A")]
        [InputBinding("ValueB", "值B")]
        [OutputBinding("Result", "计算结果")]
        public async Task<TestStepResult> 减法Step()
        {
            string a = GetInputValue("ValueA", "0");
            string b = GetInputValue("ValueB", "0");
            double result = ParseDouble(a) - ParseDouble(b);
            string resultStr = FormatResult(result);

            SetOutputValue("Result", resultStr);
            await Task.CompletedTask;

            return new TestStepResult
            {
                StepName = "减法",
                IsSuccess = true,
                ActualValue = resultStr,
                Duration = TimeSpan.FromMilliseconds(100)
            };
        }

        /// <summary>
        /// 乘法步骤：计算两个值的积。输入A × 输入B，结果可通过输出绑定写回变量。
        /// </summary>
        [InputBinding("ValueA", "值A")]
        [InputBinding("ValueB", "值B")]
        [OutputBinding("Result", "计算结果")]
        public async Task<TestStepResult> 乘法Step()
        {
            string a = GetInputValue("ValueA", "0");
            string b = GetInputValue("ValueB", "0");
            double result = ParseDouble(a) * ParseDouble(b);
            string resultStr = FormatResult(result);

            SetOutputValue("Result", resultStr);
            await Task.CompletedTask;

            return new TestStepResult
            {
                StepName = "乘法",
                IsSuccess = true,
                ActualValue = resultStr,
                Duration = TimeSpan.FromMilliseconds(100)
            };
        }

        /// <summary>
        /// 除法步骤：计算两个值的商。输入A ÷ 输入B，结果可通过输出绑定写回变量。
        /// </summary>
        [InputBinding("ValueA", "值A")]
        [InputBinding("ValueB", "值B")]
        [OutputBinding("Result", "计算结果")]
        public async Task<TestStepResult> 除法Step()
        {
            string a = GetInputValue("ValueA", "0");
            string b = GetInputValue("ValueB", "0");
            double divisor = ParseDouble(b);
            string resultStr;
            if (divisor == 0)
            {
                resultStr = "除数为0";
                SetOutputValue("Result", resultStr);
                await Task.CompletedTask;
                return new TestStepResult
                {
                    StepName = "除法",
                    IsSuccess = false,
                    ActualValue = resultStr,
                    Duration = TimeSpan.FromMilliseconds(100)
                };
            }
            double result = ParseDouble(a) / divisor;
            resultStr = FormatResult(result);

            SetOutputValue("Result", resultStr);
            await Task.CompletedTask;

            return new TestStepResult
            {
                StepName = "除法",
                IsSuccess = true,
                ActualValue = resultStr,
                Duration = TimeSpan.FromMilliseconds(100)
            };
        }

        /// <summary>
        /// 将字符串安全解析为double，解析失败时返回0。
        /// </summary>
        private static double ParseDouble(string value)
        {
            return double.TryParse(value, out double result) ? result : 0;
        }

        /// <summary>
        /// 格式化计算结果：整数时省略小数部分，否则保留必要精度。
        /// </summary>
        private static string FormatResult(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return value.ToString();
            if (Math.Abs(value - Math.Round(value)) < 1e-9)
                return Math.Round(value).ToString("0");
            return value.ToString("0.######");
        }

        /// <summary>
        /// 十六进制字符串转字节数组（支持 "22 F1 90"、"22F190"、"0x22,0xF1" 等写法）
        /// </summary>
        private static byte[] ParseHexBytes(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return Array.Empty<byte>();

            string cleaned = text.Replace("0x", string.Empty).Replace("0X", string.Empty)
                                 .Replace(",", " ").Replace("-", " ").Replace("\r", " ").Replace("\n", " ");
            var tokens = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var list = new System.Collections.Generic.List<byte>();

            foreach (var token in tokens)
            {
                if (token.Length <= 2)
                {
                    if (byte.TryParse(token, System.Globalization.NumberStyles.HexNumber, null, out byte b))
                        list.Add(b);
                }
                else
                {
                    // 连续无分隔字符串按两位一组切分
                    for (int i = 0; i + 1 < token.Length; i += 2)
                    {
                        if (byte.TryParse(token.Substring(i, 2), System.Globalization.NumberStyles.HexNumber, null, out byte b2))
                            list.Add(b2);
                    }
                }
            }
            return list.ToArray();
        }

        private static string ToHexString(byte[] data)
        {
            return string.Join(" ", data.Select(b => b.ToString("X2")));
        }

        /// <summary>
        /// CAN信号解析：从报文数据中按起始位/长度/系数/偏移解析物理值。
        /// 默认 Intel（LSB 优先，起始位为最低位）；Motorola 按大端字节序解析。
        /// </summary>
        [InputBinding("Data", "报文数据(十六进制,如 22 F1 90 00)")]
        [InputBinding("StartBit", "起始位(0起,Intel为LSB位号)")]
        [InputBinding("Length", "信号长度(bit,1-64)")]
        [InputBinding("Factor", "系数(默认1)")]
        [InputBinding("Offset", "偏移(默认0)")]
        [InputBinding("ByteOrder", "字节序(Intel/Motorola,默认Intel)")]
        [InputBinding("Signed", "是否有符号(true/false,默认false)")]
        [OutputBinding("Value", "物理值")]
        [OutputBinding("RawValue", "原始值")]
        public async Task<TestStepResult> 信号解析Step()
        {
            string data = GetInputValue("Data", string.Empty);
            int startBit = int.Parse(GetInputValue("StartBit", "0"));
            int length = int.Parse(GetInputValue("Length", "8"));
            double factor = double.Parse(GetInputValue("Factor", "1"));
            double offset = double.Parse(GetInputValue("Offset", "0"));
            string byteOrder = GetInputValue("ByteOrder", "Intel");
            bool signed = GetInputValue("Signed", "false").Equals("true", StringComparison.OrdinalIgnoreCase);

            byte[] bytes = ParseHexBytes(data);
            if (bytes.Length == 0)
            {
                return new TestStepResult
                {
                    StepName = "信号解析",
                    IsSuccess = false,
                    ErrorMessage = "报文数据为空",
                    ActualValue = "执行失败"
                };
            }
            if (length < 1 || length > 64)
            {
                return new TestStepResult
                {
                    StepName = "信号解析",
                    IsSuccess = false,
                    ErrorMessage = $"信号长度{length}非法",
                    ActualValue = "执行失败"
                };
            }

            ulong raw = 0;
            if (byteOrder.Equals("Motorola", StringComparison.OrdinalIgnoreCase))
            {
                // DBC 大端（Motorola）标准取位：起始位为信号最高位，
                // 位号在同一字节内递减，到达字节最低位(bit%8==0)后跳到下一字节的最高位（sawtooth 编号）
                int pos = startBit;
                for (int i = 0; i < length; i++)
                {
                    int bytePos = pos / 8;
                    int bitPos = pos % 8;
                    int bitValue = 0;
                    if (bytePos >= 0 && bytePos < bytes.Length)
                        bitValue = (bytes[bytePos] >> bitPos) & 0x1;

                    raw = (raw << 1) | (ulong)bitValue;

                    if (bitPos == 0)
                        pos += 15;
                    else
                        pos -= 1;
                }
            }
            else
            {
                for (int i = 0; i < length; i++)
                {
                    int absBit = startBit + i;
                    int bytePos = absBit / 8;
                    int bitPos = absBit % 8;
                    if (bytePos < bytes.Length && ((bytes[bytePos] >> bitPos) & 0x1) != 0)
                    {
                        raw |= 1UL << i;
                    }
                }
            }

            double rawValue;
            if (signed && length < 64)
            {
                long signedRaw = (long)raw;
                long signBit = 1L << (length - 1);
                if ((signedRaw & signBit) != 0)
                {
                    signedRaw = (signedRaw ^ ((1L << length) - 1) | signBit) * -1;
                    signedRaw = -(long)((raw ^ ((1UL << length) - 1)) + 1);
                }
                rawValue = signedRaw;
            }
            else
            {
                rawValue = raw;
            }

            double value = rawValue * factor + offset;
            SetOutputValue("RawValue", rawValue.ToString("0"));
            SetOutputValue("Value", value.ToString("0.######"));

            await Task.CompletedTask;
            return new TestStepResult
            {
                StepName = "信号解析",
                IsSuccess = true,
                ActualValue = value.ToString("0.######"),
                Duration = TimeSpan.FromMilliseconds(10)
            };
        }

        /// <summary>
        /// 报文取值：从十六进制报文里截取指定字节段，便于提取种子/响应数据
        /// </summary>
        [InputBinding("Data", "报文数据(十六进制)")]
        [InputBinding("StartIndex", "起始字节索引(0起)")]
        [InputBinding("Count", "截取字节数")]
        [OutputBinding("Segment", "截取结果(十六进制)")]
        public async Task<TestStepResult> 报文取值Step()
        {
            string data = GetInputValue("Data", string.Empty);
            int startIndex = int.Parse(GetInputValue("StartIndex", "0"));
            int count = int.Parse(GetInputValue("Count", "1"));

            byte[] bytes = ParseHexBytes(data);
            if (bytes.Length == 0)
            {
                return new TestStepResult
                {
                    StepName = "报文取值",
                    IsSuccess = false,
                    ErrorMessage = "报文数据为空",
                    ActualValue = "执行失败"
                };
            }

            // Count<=0 表示从起始索引取到末尾（版本号/UDS 响应长度不固定时使用）
            if (count <= 0)
                count = bytes.Length - startIndex;

            if (startIndex < 0 || count <= 0 || startIndex + count > bytes.Length)
            {
                return new TestStepResult
                {
                    StepName = "报文取值",
                    IsSuccess = false,
                    ErrorMessage = $"截取范围非法(报文{bytes.Length}字节)",
                    ActualValue = "执行失败"
                };
            }

            string segment = ToHexString(bytes.Skip(startIndex).Take(count).ToArray());
            SetOutputValue("Segment", segment);
            await Task.CompletedTask;
            return new TestStepResult
            {
                StepName = "报文取值",
                IsSuccess = true,
                ActualValue = segment,
                Duration = TimeSpan.FromMilliseconds(10)
            };
        }

        /// <summary>
        /// 十六进制拼接：把多段十六进制文本按顺序拼成一个请求帧（如 "27 02" + 密钥）
        /// </summary>
        [InputBinding("Part1", "第1段(十六进制)")]
        [InputBinding("Part2", "第2段(十六进制,可空)")]
        [InputBinding("Part3", "第3段(十六进制,可空)")]
        [OutputBinding("Merged", "拼接结果(十六进制)")]
        public async Task<TestStepResult> 十六进制拼接Step()
        {
            string part1 = GetInputValue("Part1", string.Empty);
            string part2 = GetInputValue("Part2", string.Empty);
            string part3 = GetInputValue("Part3", string.Empty);

            byte[] merged = ParseHexBytes(part1)
                .Concat(ParseHexBytes(part2))
                .Concat(ParseHexBytes(part3))
                .ToArray();

            string hex = ToHexString(merged);
            SetOutputValue("Merged", hex);
            await Task.CompletedTask;
            return new TestStepResult
            {
                StepName = "十六进制拼接",
                IsSuccess = merged.Length > 0,
                ActualValue = hex,
                Duration = TimeSpan.FromMilliseconds(10)
            };
        }

        /// <summary>
        /// 标定计算：三点最小二乘拟合，输出电流标定的 K（斜率）与 B（截距）。
        /// X=产品回读电流，Y=仪器实测电流（与老 CurrentCalibration.GetAAndB 口径一致）。
        /// </summary>
        [InputBinding("X1", "第1点 产品电流(A)")]
        [InputBinding("Y1", "第1点 仪器电流(A)")]
        [InputBinding("X2", "第2点 产品电流(A)")]
        [InputBinding("Y2", "第2点 仪器电流(A)")]
        [InputBinding("X3", "第3点 产品电流(A)")]
        [InputBinding("Y3", "第3点 仪器电流(A)")]
        [OutputBinding("K", "标定K(斜率)")]
        [OutputBinding("B", "标定B(截距,A)")]
        public async Task<TestStepResult> 标定计算Step()
        {
            double[] x = new double[3];
            double[] y = new double[3];
            for (int i = 0; i < 3; i++)
            {
                if (!double.TryParse(GetInputValue($"X{i + 1}", string.Empty), out x[i]) ||
                    !double.TryParse(GetInputValue($"Y{i + 1}", string.Empty), out y[i]))
                {
                    return new TestStepResult
                    {
                        StepName = "标定计算",
                        IsSuccess = false,
                        ErrorMessage = $"第{i + 1}点采样值无效",
                        ActualValue = "执行失败"
                    };
                }
            }

            double sX = x.Sum(), sY = y.Sum(), sXY = 0, sX2 = 0;
            for (int i = 0; i < 3; i++)
            {
                sXY += x[i] * y[i];
                sX2 += x[i] * x[i];
            }
            double denominator = 3 * sX2 - sX * sX;
            if (Math.Abs(denominator) < 1e-9)
            {
                return new TestStepResult
                {
                    StepName = "标定计算",
                    IsSuccess = false,
                    ErrorMessage = "三点电流值相同，无法拟合 K/B",
                    ActualValue = "执行失败"
                };
            }

            double k = (3 * sXY - sX * sY) / denominator;
            double b = (sY - k * sX) / 3;

            SetOutputValue("K", k.ToString("0.000"));
            SetOutputValue("B", b.ToString("0.000"));

            await Task.CompletedTask;
            return new TestStepResult
            {
                StepName = "标定计算",
                IsSuccess = true,
                ActualValue = $"K={k:0.000}, B={b:0.000}A",
                Duration = TimeSpan.FromMilliseconds(10)
            };
        }

        /// <summary>
        /// 十六进制转文本：把 UDS 响应里的版本号/批次号等十六进制字节转成 ASCII 文本
        /// </summary>
        [InputBinding("Data", "十六进制数据")]
        [InputBinding("Trim", "是否去除首尾空格/0xFF填充(true/false,默认true)")]
        [OutputBinding("Text", "转换后的文本")]
        public async Task<TestStepResult> 十六进制转文本Step()
        {
            string data = GetInputValue("Data", string.Empty);
            bool trim = GetInputValue("Trim", "true").Equals("true", StringComparison.OrdinalIgnoreCase);

            byte[] bytes = ParseHexBytes(data);
            if (bytes.Length == 0)
            {
                return FailStep("十六进制转文本", "数据为空");
            }

            string text = System.Text.Encoding.ASCII.GetString(bytes);
            text = text.Replace("\u0000", string.Empty).Replace("\u00FF", string.Empty);
            if (trim)
                text = text.Trim();

            SetOutputValue("Text", text);
            await Task.CompletedTask;
            return new TestStepResult
            {
                StepName = "十六进制转文本",
                IsSuccess = true,
                ActualValue = text,
                Duration = TimeSpan.FromMilliseconds(10)
            };
        }

        /// <summary>
        /// 安全解锁：种子 → 密钥（加载产品安全算法 DLL，对应 FCT_GenerateKey 的 GenerateKeyEx/ZLGKey）
        /// 算法目录默认 &lt;程序目录&gt;\SecurityAlgorithm\&lt;Project&gt;\*.dll
        /// </summary>
        [InputBinding("Seed", "种子(十六进制)")]
        [InputBinding("Project", "算法项目名(如 VOYAH_H97 / VOYAH_H56C)")]
        [InputBinding("AlgorithmDir", "算法根目录(默认SecurityAlgorithm)")]
        [InputBinding("Level", "安全等级(默认1)")]
        [OutputBinding("Key", "计算出的密钥(十六进制)")]
        [OutputBinding("Result", "执行结果")]
        public async Task<TestStepResult> 安全解锁Step()
        {
            string seedHex = GetInputValue("Seed", string.Empty);
            string project = GetInputValue("Project", string.Empty);
            string algorithmDir = GetInputValue("AlgorithmDir", "SecurityAlgorithm");
            byte level = byte.Parse(GetInputValue("Level", "1"));

            byte[] seed = ParseHexBytes(seedHex);
            if (seed.Length == 0)
            {
                return FailStep("安全解锁", "种子为空");
            }
            if (string.IsNullOrWhiteSpace(project))
            {
                return FailStep("安全解锁", "未指定算法项目名");
            }

            string root = algorithmDir;
            if (!System.IO.Path.IsPathRooted(root))
            {
                root = System.IO.Path.Combine(AppContext.BaseDirectory, root);
            }

            try
            {
                string dir = System.IO.Path.Combine(root, project);
                if (!System.IO.Directory.Exists(dir))
                {
                    return FailStep("安全解锁", $"算法目录不存在: {dir}");
                }
                string[] dlls = System.IO.Directory.GetFiles(dir, "*.dll");
                if (dlls.Length == 0)
                {
                    return FailStep("安全解锁", $"算法目录内无DLL: {dir}");
                }

                byte[] key = InvokeSecurityAlgorithm(dlls[0], seed, level);
                if (key == null || key.Length == 0)
                {
                    return FailStep("安全解锁", "算法未返回有效密钥");
                }

                SetOutputValue("Key", ToHexString(key));
                SetOutputValue("Result", "成功");
                await Task.CompletedTask;
                return new TestStepResult
                {
                    StepName = "安全解锁",
                    IsSuccess = true,
                    ActualValue = ToHexString(key),
                    Duration = TimeSpan.FromMilliseconds(50)
                };
            }
            catch (Exception ex)
            {
                return FailStep("安全解锁", ex.Message);
            }
        }

        [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)]
        private delegate int GenerateKeyExDelegate(byte[] ipSeedArray, uint iSeedArraySize, uint iSecurityLevel,
            byte[] ipVariant, byte[] iopKeyArray, uint iMaxKeyArraySize, out uint oActualKeyArraySize);

        [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)]
        private delegate int ZLGKeyDelegate(byte[] iSeedArray, ushort iSeedArraySize, uint iSecurityLevel,
            string iVariant, byte[] iKeyArray, ref ushort iKeyArraySize);

        /// <summary>
        /// 加载原生安全算法DLL并调用，先试 GenerateKeyEx，再试 ZLGKey
        /// </summary>
        private static byte[] InvokeSecurityAlgorithm(string dllPath, byte[] seed, byte level)
        {
            IntPtr module = System.Runtime.InteropServices.NativeLibrary.Load(dllPath);
            try
            {
                IntPtr proc = System.Runtime.InteropServices.NativeLibrary.GetExport(module, "GenerateKeyEx");
                if (proc != IntPtr.Zero)
                {
                    var fun = System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<GenerateKeyExDelegate>(proc);
                    byte[] keyBuffer = new byte[seed.Length];
                    int ret = fun(seed, (uint)seed.Length, level, seed, keyBuffer, (uint)keyBuffer.Length, out uint actual);
                    if (ret == 0)
                    {
                        return actual > 0 ? keyBuffer.Take((int)actual).ToArray() : keyBuffer;
                    }
                    return null;
                }

                proc = System.Runtime.InteropServices.NativeLibrary.GetExport(module, "ZLGKey");
                if (proc != IntPtr.Zero)
                {
                    var fun = System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<ZLGKeyDelegate>(proc);
                    byte[] keyBuffer = new byte[64];
                    ushort keySize = (ushort)keyBuffer.Length;
                    int ret = fun(seed, (ushort)seed.Length, level, null, keyBuffer, ref keySize);
                    if (ret == 0)
                    {
                        return keyBuffer.Take(keySize).ToArray();
                    }
                    return null;
                }

                throw new InvalidOperationException("DLL中未找到 GenerateKeyEx 或 ZLGKey 导出函数");
            }
            finally
            {
                System.Runtime.InteropServices.NativeLibrary.Free(module);
            }
        }

        private static TestStepResult FailStep(string stepName, string message)
        {
            return new TestStepResult
            {
                StepName = stepName,
                IsSuccess = false,
                ErrorMessage = message,
                ActualValue = "执行失败"
            };
        }


        #endregion



        #region 插件扩展函数

        // ==================== 插件扩展函数 ====================
        // ==================== // ==================== // ==================== // ==================== // ==================== // ==================== // ====================

        public static class CRC8Calculator
        {
            private static readonly byte[] Table = new byte[256];
            private const byte Polynomial = 0x07; // 常用的CRC8多项式

            static CRC8Calculator()
            {
                for (int i = 0; i < 256; i++)
                {
                    byte value = (byte)i;
                    for (int j = 0; j < 8; j++)
                    {
                        if ((value & 0x80) != 0)
                        {
                            value = (byte)((value << 1) ^ Polynomial);
                        }
                        else
                        {
                            value <<= 1;
                        }
                    }
                    Table[i] = value;
                }
            }

            public static byte CalculateCRC8(byte[] data)
            {
                byte crc = 0;
                foreach (byte b in data)
                {
                    crc = Table[(crc ^ b) & 0xFF];
                }
                return crc;
            }

            public static byte CalculateCRC8(List<byte> data)
            {
                return CalculateCRC8(data.ToArray());
            }
        }

        public enum ChannelState
        {
            Empty,      // EM
            Success,    // OK
            Error,      // ER
            Unstart,      // Unstart
            Unknown     // 其他状态
        }

        private Dictionary<int, ChannelState> ParseChannelStates(string response)
        {
            var states = new Dictionary<int, ChannelState>();
            var matches = Regex.Matches(response, @"CH\[(\d+)\]=(EM|OK|ER)");

            foreach (Match match in matches)
            {
                if (match.Groups.Count == 3)
                {
                    int channelNumber = int.Parse(match.Groups[1].Value);
                    string stateCode = match.Groups[2].Value;

                    ChannelState state =
                    stateCode == "EM" ? ChannelState.Empty :
                    stateCode == "OK" ? ChannelState.Success :
                    stateCode == "ER" ? ChannelState.Error :
                    ChannelState.Unknown;

                    states[channelNumber] = state;
                }
            }
            return states;
        }
        public static (double, double)? GetAAndB(double[] x, double[] y)
        {
            // 确保数组长度一致
            if (x.Length != y.Length)
            {
                Console.WriteLine("X和Y的数组长度必须相同！");
                return (double.NaN, double.NaN);
            }
            if (x.Distinct().Count() == 1)
            {
                Console.WriteLine("所有的 x 值相同，无法拟合直线。");
                return null;
            }

            if (y.Distinct().Count() == 1)
            {
                Console.WriteLine("所有的 y 值相同，拟合水平线。");
                double c = y[0];
                return (0, c);
            }

            int n = x.Length;

            double sX = x.Sum();
            double sY = y.Sum();
            double sXY = 0;
            for (int i = 0; i < x.Length; i++)
            {
                sXY += x[i] * y[i];
            }
            double sX2 = x.Sum(m => m * m);
            double slope = (n * sXY - sX * sY) / (n * sX2 - sX * sX);
            double intercept = (sY - slope * sX) / n;

            ushort aW = (ushort)(Math.Abs(slope) * 1000);
            var aWTemp = aW / 1000.0;
            short bW = (short)(intercept * 1000);
            var bWTemp = bW / 1000.0;


            // 计算所需的和
            double sumX = x.Sum();
            double sumY = y.Sum();
            double sumXY = x.Zip(y, (xi, yi) => xi * yi).Sum();
            double sumX2 = x.Sum(xi => xi * xi);

            // 计算斜率a和截距b
            double a = (n * sumXY - sumX * sumY) / (n * sumX2 - sumX * sumX);
            double b = (sumY - a * sumX) / n;
            return (aWTemp, bWTemp);
        }
        #endregion
    }
}