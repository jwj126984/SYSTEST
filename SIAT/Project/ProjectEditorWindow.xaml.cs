using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SIAT.ResourceManagement;
using SIAT.TSET;

namespace SIAT
{
    /// <summary>
    /// 参数行：把一条输入/输出绑定压平成"中文标签 + 值 + 变量下拉"的一行
    /// </summary>
    public class ParamRow : INotifyPropertyChanged
    {
        private string _valueText = string.Empty;
        private ProjectVariable? _selectedVar;

        public string BindName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public bool IsOutput { get; set; }
        /// <summary>该参数是固定选项（如“判断方式”），界面上用下拉而不是文本框</summary>
        public bool IsChoice { get; set; }
        public ObservableCollection<string> ChoiceOptions { get; set; } = new();
        public ObservableCollection<ProjectVariable> VarOptions { get; set; } = new();

        public string ValueText
        {
            get => _valueText;
            set { _valueText = value; OnPropertyChanged(); }
        }

        public ProjectVariable? SelectedVar
        {
            get => _selectedVar;
            set
            {
                _selectedVar = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DescHint));
            }
        }

        /// <summary>右列只读提示：选中变量后的说明</summary>
        public string DescHint => SelectedVar?.Description ?? string.Empty;

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>
    /// 校验结果行
    /// </summary>
    public class ValidationItem
    {
        public string Message { get; set; } = string.Empty;
        public Brush Color { get; set; } = Brushes.Black;
        public int StepIndex { get; set; }
    }

    /// <summary>
    /// 项目编辑器：左侧步骤库 + 中间步骤清单 + 右侧参数表单，
    /// 参数直接在这里改，不需要再打开二级弹窗；变量与校验各占一个页签。
    /// </summary>
    public partial class ProjectEditorWindow : Window, INotifyPropertyChanged
    {
        private ProjectConfig _projectConfig;
        private string _projectPath;
        private bool _dirty;

        private readonly List<Device> _devices = new();
        private readonly ObservableCollection<Step> _librarySteps = new();
        private readonly ObservableCollection<TestCaseStepItem> _projectSteps = new();
        private readonly ObservableCollection<ProjectVariable> _variables = new();
        private readonly ObservableCollection<ProjectVariable> _visibleVariables = new();
        private readonly ObservableCollection<ParamRow> _inputRows = new();
        private readonly ObservableCollection<ParamRow> _outputRows = new();
        private readonly ObservableCollection<ValidationItem> _validation = new();
        private TestCaseStepItem? _paramStepItem;

        public ObservableCollection<TestCaseStepItem> ProjectSteps => _projectSteps;
        public ObservableCollection<ProjectVariable> Variables => _variables;
        public ObservableCollection<ParamRow> InputRows => _inputRows;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ProjectEditorWindow(ProjectConfig projectConfig, string projectPath)
        {
            InitializeComponent();
            DataContext = this;

            _projectConfig = projectConfig;
            _projectPath = projectPath;

            ProjectNameText.Text = projectConfig?.Name ?? string.Empty;

            LoadDevices();
            LoadVariables();
            LoadSteps();

            InputGrid.ItemsSource = _inputRows;
            OutputGrid.ItemsSource = _outputRows;
            ProjectStepsList.ItemsSource = _projectSteps;
            VariableGrid.ItemsSource = _visibleVariables;
            ValidateList.ItemsSource = _validation;

            // 变量表里直接改值也要算"有未保存修改"
            VariableGrid.CellEditEnding += (_, __) => MarkDirty();

            RefreshVariableView();
            UpdateStatus($"已加载 {_projectSteps.Count} 个步骤、{_variables.Count} 个变量");
        }

        // ================= 加载 =================

        private void LoadDevices()
        {
            try
            {
                _devices.Clear();
                _devices.AddRange(StepCatalog.Load());
                DeviceCombo.ItemsSource = _devices;
                if (_devices.Count > 0)
                    DeviceCombo.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载设备目录失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadVariables()
        {
            _variables.Clear();
            string path = Path.Combine(_projectPath, $"{_projectConfig.Name}_Variables.xml");
            if (File.Exists(path))
            {
                try
                {
                    var loaded = XmlHelper.DeserializeFromFile<List<ProjectVariable>>(path);
                    if (loaded != null)
                        foreach (var v in loaded)
                            _variables.Add(v);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"加载变量失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void LoadSteps()
        {
            _projectSteps.Clear();
            string path = Path.Combine(_projectPath, $"{_projectConfig.Name}_Steps.xml");
            if (File.Exists(path))
            {
                try
                {
                    var loaded = XmlHelper.DeserializeFromFile<List<TestCaseStepItem>>(path);
                    if (loaded != null)
                        foreach (var s in loaded)
                        {
                            if (s.Step == null) s.Step = new Step { Name = string.Empty };
                            if (s.InputBindings == null) s.InputBindings = new List<InputBindingItem>();
                            if (s.OutputBindings == null) s.OutputBindings = new List<OutputBindingItem>();
                            _projectSteps.Add(s);
                        }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"加载步骤失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            UpdateIndices();
        }

        private void UpdateIndices()
        {
            for (int i = 0; i < _projectSteps.Count; i++)
                _projectSteps[i].Index = i + 1;
        }

        // ================= 步骤库 =================

        private void DeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RefreshLibrary();
        }

        private void StepSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshLibrary();
        }

        private void RefreshLibrary()
        {
            _librarySteps.Clear();
            if (DeviceCombo.SelectedItem is not Device device || device.Steps == null)
                return;

            string keyword = (StepSearchBox.Text ?? string.Empty).Trim();
            foreach (var step in device.Steps)
            {
                if (string.IsNullOrEmpty(step.Name))
                    continue;
                if (keyword.Length > 0 && !step.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (_librarySteps.Any(s => s.Name == step.Name))
                    continue;
                _librarySteps.Add(step);
            }
            LibraryList.ItemsSource = _librarySteps;
        }

        private void LibraryList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => AddSelectedStep();

        private void AddStep_Click(object sender, RoutedEventArgs e) => AddSelectedStep();

        private void AddSelectedStep()
        {
            if (DeviceCombo.SelectedItem is not Device device)
            {
                UpdateStatus("请先在左侧选择设备");
                return;
            }
            if (LibraryList.SelectedItem is not Step step)
            {
                UpdateStatus("请先在上方步骤列表里选一个步骤（双击也能直接添加）");
                return;
            }

            var item = new TestCaseStepItem
            {
                Index = _projectSteps.Count + 1,
                Step = new Step { Name = step.Name, StepType = step.StepType, IsEnabled = true },
                DeviceName = device.Name,
                InputBindings = new List<InputBindingItem>(),
                OutputBindings = new List<OutputBindingItem>()
            };

            try
            {
                if (device.Name == StepCatalog.PluginDeviceName)
                {
                    var (ins, outs) = TSET.PluginStepExecutor.AnalyzeBindingsFromMethodBody(step.Name + "Step");
                    item.InputBindings = ins;
                    item.OutputBindings = outs;
                }
                else if (!string.IsNullOrEmpty(device.SourceClassName))
                {
                    var (ins, outs) = Devices.DeviceBase.AnalyzeBindings(device.SourceClassName, step.Name);
                    item.InputBindings = ins;
                    item.OutputBindings = outs;
                }
            }
            catch (Exception ex)
            {
                UpdateStatus($"读取步骤参数失败：{ex.Message}");
            }

            _projectSteps.Add(item);
            UpdateIndices();
            ProjectStepsList.SelectedItem = item;
            ProjectStepsList.ScrollIntoView(item);
            MarkDirty();
            UpdateStatus($"已添加步骤：{step.Name}（右侧可直接改参数）");
        }

        // ================= 步骤清单 =================

        private void ProjectStepsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProjectStepsList.SelectedItem is TestCaseStepItem item)
                BuildParamRows(item);
        }

        private void MoveUp_Click(object sender, RoutedEventArgs e)
        {
            if (ProjectStepsList.SelectedItem is not TestCaseStepItem item) return;
            int index = _projectSteps.IndexOf(item);
            if (index <= 0) return;
            _projectSteps.Move(index, index - 1);
            UpdateIndices();
            ProjectStepsList.SelectedItem = item;
            MarkDirty();
        }

        private void MoveDown_Click(object sender, RoutedEventArgs e)
        {
            if (ProjectStepsList.SelectedItem is not TestCaseStepItem item) return;
            int index = _projectSteps.IndexOf(item);
            if (index < 0 || index >= _projectSteps.Count - 1) return;
            _projectSteps.Move(index, index + 1);
            UpdateIndices();
            ProjectStepsList.SelectedItem = item;
            MarkDirty();
        }

        private void CopyStep_Click(object sender, RoutedEventArgs e)
        {
            if (ProjectStepsList.SelectedItem is not TestCaseStepItem item) return;
            var copy = new TestCaseStepItem
            {
                Index = item.Index + 1,
                Step = new Step { Name = item.Step.Name, StepType = item.Step.StepType, IsEnabled = item.Step.IsEnabled },
                DeviceName = item.DeviceName,
                InputBindings = item.InputBindings.Select(CloneInput).ToList(),
                OutputBindings = item.OutputBindings.Select(CloneOutput).ToList()
            };
            _projectSteps.Insert(_projectSteps.IndexOf(item) + 1, copy);
            UpdateIndices();
            ProjectStepsList.SelectedItem = copy;
            MarkDirty();
            UpdateStatus("已复制该步骤（参数沿用原步骤）");
        }

        private static InputBindingItem CloneInput(InputBindingItem src) => new()
        {
            Name = src.Name,
            InputDescription = src.InputDescription,
            ValueType = src.ValueType,
            DirectValue = src.DirectValue,
            InputVariable = new ProjectVariable { VariableName = src.InputVariable?.VariableName ?? string.Empty }
        };

        private static OutputBindingItem CloneOutput(OutputBindingItem src) => new()
        {
            Name = src.Name,
            OutputDescription = src.OutputDescription,
            ValueType = src.ValueType,
            DirectValue = src.DirectValue,
            OutputVariable = new ProjectVariable { VariableName = src.OutputVariable?.VariableName ?? string.Empty }
        };

        private void DeleteStep_Click(object sender, RoutedEventArgs e)
        {
            if (ProjectStepsList.SelectedItem is not TestCaseStepItem item) return;
            if (MessageBox.Show($"确认删除第 {item.Index} 步「{item.Step.Name}」？", "确认",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            _projectSteps.Remove(item);
            UpdateIndices();
            _inputRows.Clear();
            _outputRows.Clear();
            ParamTitle.Text = "③ 选中左侧步骤后可在这里改参数";
            MarkDirty();
        }

        // ================= 参数面板 =================

        private void BuildParamRows(TestCaseStepItem item)
        {
            _paramStepItem = item;
            if (item.Step == null) item.Step = new Step { Name = string.Empty };
            item.InputBindings ??= new List<InputBindingItem>();
            item.OutputBindings ??= new List<OutputBindingItem>();

            ParamTitle.Text = $"③ 第 {item.Index} 步 · {item.Step.Name}（{item.DeviceName}）";
            InputCountText.Text = $"共 {item.InputBindings.Count} 项";

            var allVars = new ObservableCollection<ProjectVariable>(_variables);

            _inputRows.Clear();
            foreach (var binding in item.InputBindings)
            {
                string bindName = binding.Name ?? string.Empty;
                bool isJudgeMode = string.Equals(bindName, VariableDisplayParams.Mode, StringComparison.OrdinalIgnoreCase);
                var row = new ParamRow
                {
                    BindName = bindName,
                    Label = string.IsNullOrWhiteSpace(binding.InputDescription) ? binding.Name : binding.InputDescription,
                    Unit = FindVar(binding.InputVariable?.VariableName)?.Unit ?? string.Empty,
                    VarOptions = allVars,
                    ValueText = isJudgeMode && string.IsNullOrWhiteSpace(binding.DirectValue)
                        ? VariableDisplayParams.ModeDisplayOnly
                        : binding.DirectValue ?? string.Empty,
                    SelectedVar = binding.ValueType == BindingValueType.VariableBinding
                        ? FindVar(binding.InputVariable?.VariableName)
                        : null
                };
                if (isJudgeMode)
                {
                    row.IsChoice = true;
                    row.ChoiceOptions.Add(VariableDisplayParams.ModeDisplayOnly);
                    row.ChoiceOptions.Add(VariableDisplayParams.ModeQualified);
                    row.ChoiceOptions.Add(VariableDisplayParams.ModeRange);
                }
                row.PropertyChanged += ParamRow_Changed;
                _inputRows.Add(row);
            }

            _outputRows.Clear();
            foreach (var binding in item.OutputBindings)
            {
                var row = new ParamRow
                {
                    BindName = binding.Name,
                    Label = string.IsNullOrWhiteSpace(binding.OutputDescription) ? binding.Name : binding.OutputDescription,
                    IsOutput = true,
                    VarOptions = allVars,
                    SelectedVar = FindVar(binding.OutputVariable?.VariableName)
                };
                row.PropertyChanged += ParamRow_Changed;
                _outputRows.Add(row);
            }
        }

        /// <summary>清空该行的变量绑定，改回“直接填值”</summary>
        private void ClearVar_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.DataContext is ParamRow row)
            {
                row.SelectedVar = null;
                ParamStatus.Text = "已取消变量绑定（记得点右上角保存）";
            }
        }

        /// <summary>参数行被改动：立刻写回步骤（不用再点“应用”），并置脏</summary>
        private void ParamRow_Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            MarkDirty();
            if (_paramStepItem != null && ProjectStepsList.SelectedItem == _paramStepItem)
            {
                ApplyParamsInternal(_paramStepItem);
                ParamStatus.Text = "已改到当前步骤（记得点右上角保存）";
            }
        }

        private ProjectVariable? FindVar(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            return _variables.FirstOrDefault(v => v.VariableName == name);
        }

        // ================= 变量 =================

        private void VarSearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshVariableView();

        private void RefreshVariableView()
        {
            string keyword = (VarSearchBox?.Text ?? string.Empty).Trim();
            _visibleVariables.Clear();
            foreach (var v in _variables)
            {
                if (keyword.Length > 0 &&
                    !(v.VariableName ?? string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase) &&
                    !(v.Description ?? string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    continue;
                _visibleVariables.Add(v);
            }
        }

        private void AddVariable_Click(object sender, RoutedEventArgs e)
        {
            int n = 1;
            while (_variables.Any(v => v.VariableName == $"新变量{n}")) n++;
            var variable = new ProjectVariable
            {
                VariableName = $"新变量{n}",
                Description = string.Empty,
                VariableType = "String"
            };
            _variables.Add(variable);
            RefreshVariableView();
            VariableGrid.SelectedItem = variable;
            MarkDirty();
            UpdateStatus("已新增变量，请改名并填值");
        }

        private void DeleteVariable_Click(object sender, RoutedEventArgs e)
        {
            if (VariableGrid.SelectedItem is not ProjectVariable variable) return;
            if (MessageBox.Show($"确认删除变量「{variable.VariableName}」？", "确认",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            _variables.Remove(variable);
            RefreshVariableView();
            MarkDirty();
        }

        // ================= 校验 =================

        private void Validate_Click(object sender, RoutedEventArgs e)
        {
            _validation.Clear();
            int errors = 0;

            foreach (var step in _projectSteps)
            {
                var device = _devices.FirstOrDefault(d => d.Name == step.DeviceName);
                if (device == null)
                {
                    AddValidation(step, $"设备「{step.DeviceName}」不在设备目录中", Brushes.Firebrick);
                    errors++;
                }
                else if (device.Steps == null || !device.Steps.Any(s => s.Name == step.Step.Name))
                {
                    AddValidation(step, $"设备「{step.DeviceName}」里没有步骤「{step.Step.Name}」", Brushes.Firebrick);
                    errors++;
                }

                foreach (var binding in step.InputBindings ?? new List<InputBindingItem>())
                {
                    if (binding.ValueType == BindingValueType.VariableBinding)
                    {
                        if (string.IsNullOrWhiteSpace(binding.InputVariable?.VariableName))
                        {
                            AddValidation(step, $"输入参数「{binding.InputDescription}」勾了用变量但没选变量", Brushes.Firebrick);
                            errors++;
                        }
                        else if (FindVar(binding.InputVariable.VariableName) == null)
                        {
                            AddValidation(step, $"输入参数「{binding.InputDescription}」指向的变量「{binding.InputVariable.VariableName}」不存在", Brushes.Firebrick);
                            errors++;
                        }
                    }
                    else if (string.IsNullOrWhiteSpace(binding.DirectValue))
                    {
                        AddValidation(step, $"输入参数「{binding.InputDescription}」是直接填值但值为空", Brushes.DarkOrange);
                    }
                }

                foreach (var binding in step.OutputBindings ?? new List<OutputBindingItem>())
                {
                    if (string.IsNullOrWhiteSpace(binding.OutputVariable?.VariableName) ||
                        FindVar(binding.OutputVariable.VariableName) == null)
                    {
                        AddValidation(step, $"输出项「{binding.OutputDescription}」没有绑定到已有变量", Brushes.Firebrick);
                        errors++;
                    }
                }

                if (string.Equals(step.Step?.Name, "变量显示", StringComparison.OrdinalIgnoreCase))
                    ValidateVariableDisplay(step, ref errors);
            }

            foreach (var name in _variables.GroupBy(v => v.VariableName).Where(g => g.Count() > 1))
            {
                _validation.Add(new ValidationItem
                {
                    Message = $"[变量] 变量名重复：「{name.Key}」出现 {name.Count()} 次",
                    Color = Brushes.Firebrick
                });
                errors++;
            }

            ValidateSummary.Text = errors == 0
                ? $"未发现结构问题（{_projectSteps.Count} 个步骤，{_variables.Count} 个变量）"
                : $"发现 {errors} 个必须修的问题（共 {_validation.Count} 条提示）";
            ValidateSummary.Foreground = errors == 0 ? Brushes.SeaGreen : Brushes.Firebrick;
            UpdateStatus(errors == 0 ? "校验通过" : $"校验发现 {errors} 个问题");
        }

        /// <summary>变量显示步骤的判断参数校验</summary>
        private void ValidateVariableDisplay(TestCaseStepItem step, ref int errors)
        {
            string mode = GetInputText(step, TSET.VariableDisplayParams.Mode);
            string expected = GetInputText(step, TSET.VariableDisplayParams.Expected);
            string min = GetInputText(step, TSET.VariableDisplayParams.Min);
            string max = GetInputText(step, TSET.VariableDisplayParams.Max);

            if (string.IsNullOrWhiteSpace(mode) ||
                string.Equals(mode.Trim(), TSET.VariableDisplayParams.ModeDisplayOnly, StringComparison.OrdinalIgnoreCase))
                return;

            if (string.Equals(mode, TSET.VariableDisplayParams.ModeQualified, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(expected))
                    AddValidation(step, "判断方式为「合格值判断」，但合格值没填", Brushes.DarkOrange);
                return;
            }

            if (string.Equals(mode, TSET.VariableDisplayParams.ModeRange, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(min) && string.IsNullOrWhiteSpace(max))
                {
                    AddValidation(step, "判断方式为「范围判断」，但下限、上限都没填", Brushes.Firebrick);
                    errors++;
                    return;
                }
                bool minOk = string.IsNullOrWhiteSpace(min) || double.TryParse(min.Trim(), out _);
                bool maxOk = string.IsNullOrWhiteSpace(max) || double.TryParse(max.Trim(), out _);
                if (!minOk || !maxOk)
                {
                    AddValidation(step, "范围判断的下限/上限必须是数字", Brushes.Firebrick);
                    errors++;
                }
                else if (double.TryParse(min.Trim(), out double low) && double.TryParse(max.Trim(), out double high) && low > high)
                {
                    AddValidation(step, "范围判断的下限大于上限", Brushes.Firebrick);
                    errors++;
                }
                return;
            }

            AddValidation(step, "变量显示步骤的「判断方式」无法识别，可选不判断（只显示）、合格值判断或范围判断", Brushes.Firebrick);
            errors++;
        }

        /// <summary>取步骤输入参数：直接填值优先，否则取绑定变量的当前值</summary>
        private string GetInputText(TestCaseStepItem step, string name)
        {
            var binding = step.InputBindings?.FirstOrDefault(b =>
                string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));
            if (binding == null) return string.Empty;
            if (binding.ValueType == BindingValueType.VariableBinding)
                return FindVar(binding.InputVariable?.VariableName)?.Value ?? binding.DirectValue ?? string.Empty;
            return binding.DirectValue ?? string.Empty;
        }

        private void AddValidation(TestCaseStepItem step, string message, Brush color)
        {
            _validation.Add(new ValidationItem
            {
                StepIndex = step.Index,
                Message = $"[第 {step.Index} 步 · {step.Step.Name}] {message}",
                Color = color
            });
        }

        private void ValidateList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ValidateList.SelectedItem is not ValidationItem item || item.StepIndex <= 0) return;
            var step = _projectSteps.FirstOrDefault(s => s.Index == item.StepIndex);
            if (step == null) return;
            ProjectStepsList.SelectedItem = step;
            ProjectStepsList.ScrollIntoView(step);
            UpdateStatus($"已跳到第 {item.StepIndex} 步");
        }

        // ================= 保存 =================

        private void Save_Click(object sender, RoutedEventArgs e) => SaveProject(silent: false);

        /// <summary>
        /// 供自动化校验使用：静默保存（不弹任何提示框），用临时副本验证读写往返
        /// </summary>
        public bool SaveSilently() => SaveProject(silent: true);

        private void SaveAs_Click(object sender, RoutedEventArgs e)
        {
            var window = new SaveAsProjectWindow(_projectConfig, _projectPath) { Owner = this };
            if (window.ShowDialog() == true)
            {
                _projectConfig = window.NewProjectConfig;
                _projectPath = window.NewProjectPath;
                ProjectNameText.Text = _projectConfig.Name;
                SaveProject();
            }
        }

        private bool SaveProject(bool silent = false)
        {
            try
            {
                // 先应用当前正在编辑的这一步，避免忘记点"应用到该步骤"
                if (_paramStepItem != null && (ProjectStepsList.SelectedItem == _paramStepItem))
                    ApplyParamsInternal(_paramStepItem);

                var simplified = new List<TestCaseStepItem>();
                foreach (var item in _projectSteps)
                {
                    // 保留原始 Step 的 StepType / Protocol / ResultVariables，
                    // 界面上的"启用"勾选直接绑定到 Step.IsEnabled，保存时不丢失步骤类型
                    if (item.Step == null)
                        item.Step = new Step { Name = "未命名步骤" };

                    simplified.Add(new TestCaseStepItem
                    {
                        Index = item.Index,
                        Step = item.Step,
                        DeviceName = item.DeviceName,
                        InputBindings = item.InputBindings,
                        OutputBindings = item.OutputBindings
                    });
                }

                string stepsPath = Path.Combine(_projectPath, $"{_projectConfig.Name}_Steps.xml");
                if (!XmlHelper.SerializeToFile(simplified, stepsPath))
                    throw new Exception("步骤文件写入失败");

                string varsPath = Path.Combine(_projectPath, $"{_projectConfig.Name}_Variables.xml");
                if (!XmlHelper.SerializeToFile(_variables.ToList(), varsPath))
                    throw new Exception("变量文件写入失败");

                _projectConfig.ModifiedDate = DateTime.Now;
                _dirty = false;
                DirtyText.Visibility = Visibility.Collapsed;
                UpdateStatus($"已保存：{stepsPath}");
                if (!silent)
                    MessageBox.Show("保存成功。", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
                return true;
            }
            catch (Exception ex)
            {
                UpdateStatus("保存失败：" + ex.Message);
                if (!silent)
                    MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private void ApplyParamsInternal(TestCaseStepItem item)
        {
            item.InputBindings = _inputRows.Select(r => new InputBindingItem
            {
                Name = r.BindName,
                InputDescription = r.Label,
                ValueType = r.SelectedVar != null ? BindingValueType.VariableBinding : BindingValueType.DirectValue,
                DirectValue = r.ValueText ?? string.Empty,
                InputVariable = r.SelectedVar ?? new ProjectVariable()
            }).ToList();

            item.OutputBindings = _outputRows.Select(r => new OutputBindingItem
            {
                Name = r.BindName,
                OutputDescription = r.Label,
                ValueType = BindingValueType.VariableBinding,
                DirectValue = string.Empty,
                OutputVariable = r.SelectedVar ?? new ProjectVariable { VariableName = string.Empty }
            }).ToList();
        }

        private void MarkDirty()
        {
            _dirty = true;
            DirtyText.Visibility = Visibility.Visible;
        }

        private void UpdateStatus(string message)
        {
            StatusText.Text = $"{DateTime.Now:HH:mm:ss}  {message}";
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_dirty)
            {
                var result = MessageBox.Show("有修改还没保存，确定关闭吗？", "未保存",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (result != MessageBoxResult.Yes)
                    e.Cancel = true;
            }
            base.OnClosing(e);
        }
    }
}
