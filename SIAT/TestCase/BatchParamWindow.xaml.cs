using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SIAT
{
    /// <summary>
    /// 批量参数行：一条变量 + 所属测项，表格里直接改值
    /// </summary>
    public class BatchParamRow : INotifyPropertyChanged
    {
        public string ProjectName { get; set; } = string.Empty;
        public string VariableName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;

        /// <summary>指向用例里的变量对象（改这里就等于改用例变量）</summary>
        public ProjectVariable Source { get; set; } = new ProjectVariable();

        /// <summary>所属用例项，保存时用于判断是否需要写回项目文件</summary>
        public TestCaseProject Owner { get; set; } = new TestCaseProject();

        public string Value
        {
            get => Source.Value ?? string.Empty;
            set { Source.Value = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>
    /// 批量参数编辑窗口：把整条用例所有测项的变量拉平到一张表，
    /// 生产人员只在这一处改阈值/指令/期望值，保存时同步回项目变量文件。
    /// </summary>
    public partial class BatchParamWindow : Window
    {
        private readonly List<TestCaseProject> _projects;
        private readonly List<BatchParamRow> _allRows = new();
        private readonly ObservableCollection<BatchParamRow> _viewRows = new();

        /// <summary>本次是否有改动写回</summary>
        public bool Saved { get; private set; }

        public BatchParamWindow(IEnumerable<TestCaseProject> projects)
        {
            InitializeComponent();
            _projects = projects?.ToList() ?? new List<TestCaseProject>();

            RebuildRows();

            Grid.ItemsSource = _viewRows;
            SubTitle.Text = $"整条用例共 {_projects.Count} 个测项、{_allRows.Count} 个变量。表格里直接改「值」，改完点保存。";
            ApplyFilter();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded) return;
            ApplyFilter();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (_viewRows == null) return;
            string keyword = (SearchBox?.Text ?? string.Empty).Trim();
            bool onlyValue = OnlyValueCheck?.IsChecked == true;

            _viewRows.Clear();
            foreach (var row in _allRows)
            {
                if (keyword.Length > 0 &&
                    !row.ProjectName.Contains(keyword, StringComparison.OrdinalIgnoreCase) &&
                    !row.VariableName.Contains(keyword, StringComparison.OrdinalIgnoreCase) &&
                    !row.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (onlyValue && string.IsNullOrWhiteSpace(row.Value))
                    continue;
                _viewRows.Add(row);
            }

            StatusText.Text = $"当前显示 {_viewRows.Count} / {_allRows.Count} 个变量";
        }

        private void RefreshFromProjects_Click(object sender, RoutedEventArgs e)
        {
            int changed = 0, missing = 0;
            foreach (var project in _projects)
            {
                string varsPath = Path.Combine(project.ProjectPath ?? string.Empty, $"{project.Name}_Variables.xml");
                if (!File.Exists(varsPath))
                {
                    missing++;
                    continue;
                }

                var fileVars = XmlHelper.DeserializeFromFile<List<ProjectVariable>>(varsPath);
                if (fileVars == null) continue;

                project.Variables ??= new List<ProjectVariable>();
                foreach (var fileVar in fileVars)
                {
                    var target = project.Variables.FirstOrDefault(v => v.VariableName == fileVar.VariableName);
                    if (target == null)
                    {
                        project.Variables.Add(fileVar);
                        changed++;
                        continue;
                    }
                    if (target.Value != fileVar.Value)
                        changed++;
                    target.Value = fileVar.Value;
                    target.Unit = fileVar.Unit;
                    target.Description = fileVar.Description;
                }
            }

            RebuildRows();
            ApplyFilter();
            StatusText.Text = $"已从项目文件重新读取：{changed} 个变量有变化" + (missing > 0 ? $"，{missing} 个测项没有变量文件" : string.Empty);
        }

        private void RebuildRows()
        {
            _allRows.Clear();
            foreach (var project in _projects)
            {
                foreach (var variable in project.Variables ?? new List<ProjectVariable>())
                {
                    _allRows.Add(new BatchParamRow
                    {
                        ProjectName = project.Name,
                        VariableName = variable.VariableName ?? string.Empty,
                        Description = variable.Description ?? string.Empty,
                        Unit = variable.Unit ?? string.Empty,
                        Source = variable,
                        Owner = project
                    });
                }
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e) => WriteBack(silent: false);

        /// <summary>供自动化校验使用：静默写回，不弹确认框</summary>
        public bool SaveSilently() => WriteBack(silent: true);

        private bool WriteBack(bool silent)
        {
            if (!silent)
            {
                var result = MessageBox.Show(
                    "保存后会同时写回：\n  1) 当前用例(.testcase) 里的变量\n  2) 各测项自己的 <项目名>_Variables.xml\n\n继续吗？",
                    "确认保存", MessageBoxButton.OKCancel, MessageBoxImage.Question);
                if (result != MessageBoxResult.OK)
                    return false;
            }

            int updatedProjects = 0;
            var errors = new List<string>();

            foreach (var project in _projects)
            {
                try
                {
                    if (!Directory.Exists(project.ProjectPath))
                        continue;

                    string varsPath = Path.Combine(project.ProjectPath, $"{project.Name}_Variables.xml");
                    if (!File.Exists(varsPath))
                        continue;

                    var projectVars = XmlHelper.DeserializeFromFile<List<ProjectVariable>>(varsPath)
                                      ?? new List<ProjectVariable>();

                    // 用用例里的值覆盖项目文件里同名变量的值
                    foreach (var row in _allRows.Where(r => r.Owner == project))
                    {
                        var target = projectVars.FirstOrDefault(v => v.VariableName == row.VariableName);
                        if (target == null)
                            continue;
                        target.Value = row.Value;
                        if (!string.IsNullOrWhiteSpace(row.Description))
                            target.Description = row.Description;
                    }

                    if (!XmlHelper.SerializeToFile(projectVars, varsPath))
                        errors.Add($"{project.Name}: 变量文件写入失败");
                    else
                        updatedProjects++;
                }
                catch (Exception ex)
                {
                    errors.Add($"{project.Name}: {ex.Message}");
                }
            }

            Saved = true;
            if (silent)
            {
                StatusText.Text = $"已写回 {updatedProjects} 个测项" + (errors.Count > 0 ? $"，{errors.Count} 个失败" : string.Empty);
                return errors.Count == 0;
            }

            if (errors.Count == 0)
            {
                MessageBox.Show($"已保存并写回 {updatedProjects} 个测项的变量文件。\n记得回到用例编辑窗口点“保存”，把用例本身也存下来。",
                    "完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("部分测项写回失败：\n" + string.Join("\n", errors.Take(10)),
                    "完成但有错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            DialogResult = true;
            Close();
            return true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
