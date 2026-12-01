using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SIAT.ResourceManagement;

namespace SIAT
{
    /// <summary>
    /// 步骤库加载器：统一给编辑器提供"设备 + 可用步骤"目录。
    /// 数据来源与旧版 ProjectEditWindow 完全一致：
    ///   1) Devices\*.xml 里的设备定义（含代码步骤）
    ///   2) PluginStepExecutor 里以 Step 结尾的公共实例方法（插件步骤，置顶为一个虚拟设备）
    /// </summary>
    public static class StepCatalog
    {
        public const string PluginDeviceName = "插件步骤";

        /// <summary>
        /// 加载全部设备（第一个固定为"插件步骤"）
        /// </summary>
        public static List<Device> Load()
        {
            var devices = new List<Device>();

            var plugin = new Device { Name = PluginDeviceName, Steps = new List<Step>() };
            foreach (var step in LoadPluginSteps())
                plugin.Steps.Add(step);
            devices.Add(plugin);

            // 代码里的设备（[DeviceDefinition] 特性）：FCT 台架那批设备只有 C# 实现、没有 Devices\*.xml，
            // 必须从程序集反射出来，否则步骤库里选不到它们、校验还会把已有步骤误报成"设备不存在"
            foreach (var device in LoadCodeDevices())
            {
                var exist = devices.FirstOrDefault(d => d.Name == device.Name);
                if (exist == null)
                    devices.Add(device);
                else
                    foreach (var step in device.Steps)
                        if (!exist.Steps.Any(s => s.Name == step.Name))
                            exist.Steps.Add(step);
            }

            string devicesDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Devices");
            if (!Directory.Exists(devicesDirectory))
                devicesDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    "..", "..", "..", "bin", "Debug", "net8.0-windows", "Devices");

            if (Directory.Exists(devicesDirectory))
            {
                foreach (string deviceFile in Directory.GetFiles(devicesDirectory, "*.xml"))
                {
                    try
                    {
                        Device device = XmlHelper.DeserializeFromFile<Device>(deviceFile);
                        if (device != null && !string.IsNullOrWhiteSpace(device.Name))
                        {
                            if (device.Steps == null)
                                device.Steps = new List<Step>();
                            devices.Add(device);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"加载设备文件失败 {deviceFile}: {ex.Message}");
                    }
                }
            }

            return devices;
        }

        /// <summary>
        /// 从程序集扫描带 [DeviceDefinition] 的设备类，步骤取自 [StepDefinition] 方法
        /// </summary>
        public static List<Device> LoadCodeDevices()
        {
            var devices = new List<Device>();
            try
            {
                Assembly siatAssembly = typeof(Devices.DeviceBase).Assembly;
                Type[] types;
                try { types = siatAssembly.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }

                foreach (Type type in types)
                {
                    if (type == null || !type.IsClass || type.IsAbstract)
                        continue;
                    if (!typeof(Devices.DeviceBase).IsAssignableFrom(type))
                        continue;

                    var definition = type.GetCustomAttributes(typeof(Devices.DeviceDefinitionAttribute), false)
                        .OfType<Devices.DeviceDefinitionAttribute>().FirstOrDefault();
                    if (definition == null || string.IsNullOrWhiteSpace(definition.Name))
                        continue;

                    var steps = Devices.DeviceBase.GetSteps(type);
                    if (steps == null || steps.Count == 0)
                        continue;

                    devices.Add(new Device
                    {
                        Name = definition.Name,
                        SourceClassName = type.Name,
                        Steps = steps
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"扫描代码设备失败: {ex.Message}");
            }
            return devices;
        }

        /// <summary>
        /// 从 PluginStepExecutor 反射出插件步骤
        /// </summary>
        public static List<Step> LoadPluginSteps()
        {
            var steps = new List<Step>();
            try
            {
                Type executorType = Type.GetType("SIAT.TSET.PluginStepExecutor, SIAT");
                if (executorType == null)
                    return steps;

                foreach (MethodInfo method in executorType.GetMethods(
                             BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                {
                    if (!IsPluginStepMethod(method))
                        continue;

                    string stepName = method.Name.Substring(0, method.Name.Length - 4);
                    if (string.IsNullOrWhiteSpace(stepName))
                        continue;
                    if (steps.Any(s => s.Name == stepName))
                        continue;

                    steps.Add(new Step
                    {
                        Name = stepName,
                        StepType = StepType.SendAndReceive,
                        Protocol = new Protocol(),
                        ResultVariables = new List<ResultVariable>(),
                        IsEnabled = true
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"加载插件步骤失败: {ex.Message}");
            }
            return steps;
        }

        private static bool IsPluginStepMethod(MethodInfo method)
        {
            if (method.IsConstructor || method.DeclaringType == typeof(object))
                return false;

            string name = method.Name;
            if (name == "ExecutePluginStepAsync" || name == "GetMethodNameFromStepName" ||
                name == "NotifyStepProgress" || name == "GetInputValue" || name == "SetOutputValue" ||
                name == "HasInputValue" || name == "AnalyzeBindingsFromMethodBody" || name == "DetectUsedBindings")
                return false;

            return name.EndsWith("Step", StringComparison.OrdinalIgnoreCase);
        }
    }
}
