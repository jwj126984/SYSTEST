using SIAT.TSET;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SIAT
{
    public partial class TestInterfaceWindow : Window, INotifyPropertyChanged
    {
      
        private DispatcherTimer? _testTimer;
        private DispatcherTimer? _clockTimer;
        private DispatcherTimer? _durationTimer;
        private Stopwatch? _testStopwatch;
        private bool _isTesting = false;
        private bool? _lastRunPassed = null;
        private bool _lastRunStopped = false;
        private string _lastRunSummary = string.Empty;
        private int _currentRunPassedSteps = 0;
        private int _currentRunFailedSteps = 0;

        // 统计信息
        private TestStatistics? _statistics;
        private string? _statisticsFilePath;

        private TimeSpan _totalTestDuration = TimeSpan.Zero;
        private StringBuilder _logBuilder = new StringBuilder();
        private readonly object _logLock = new();
        private readonly ObservableCollection<LogEntry> _logEntries = new();
        private readonly ObservableCollection<LogEntry> _recentLogs = new();
        private TestLogWindow? _logWindow;
        private string _currentBarcode = "";

        // 单次测试的总时间
        private TimeSpan _currentTestTotalDuration = TimeSpan.Zero;
        private Stopwatch _currentTestStopwatch = new Stopwatch();

        // 测试进度相关
        private double _testProgress = 0.0;
        private int _totalTestSteps = 0;
        private int _completedTestSteps = 0;

        // 编辑模式标志
        private bool _isEditMode = false;

        // 生产人员模式：直接进入本界面，关闭即退出软件，且不能修改测试设置
        private bool _isProductionMode = false;

        // 全屏相关字段
        private bool _isFullscreen = false;
        private WindowState _previousWindowState = WindowState.Normal;
        private WindowStyle _previousWindowStyle = WindowStyle.None;
        private bool _previousAllowsTransparency = true;
        private double _previousLeft = 0;
        private double _previousTop = 0;
        private double _previousWidth = 0;
        private double _previousHeight = 0;

        // 统计信息保存定时器
        private DispatcherTimer? _autoSaveTimer;
        
        // 测试设置相关
        private TestSettings _testSettings;
        private BarCodeScanningGun? _barcodeScanner;
        private CommunicationManagement.ICommunication? _toolingCanCommunication;
        private DispatcherTimer? _barcodeCheckTimer;
        private string _barcodeBuffer = string.Empty;
        
        // 治具卡串口相关
        private System.IO.Ports.SerialPort? _jigSerialPort;
        private bool _isJigPortConnected = false;

        // 用例文件相关
        private TestCaseConfig? _currentTestCase;
        private string _currentTestCaseFilePath = string.Empty; // 保存当前测试用例文件路径
        private List<TestProjectConfig> _loadedProjects = new List<TestProjectConfig>();

        // 保存变量的初始值，用于每次测试开始前重置（确保多次测试时变量值回到初始状态）
        private readonly Dictionary<TestVariable, string> _initialVariableValues = new Dictionary<TestVariable, string>();
        private readonly Dictionary<SIAT.TSET.ProjectVariable, string> _initialBindingVariableValues = new Dictionary<SIAT.TSET.ProjectVariable, string>();

        // 测试步骤集合
        private ObservableCollection<TestStepConfig> _testSteps = new ObservableCollection<TestStepConfig>();

        // 测试项目集合（用于分组显示）
        private TestProjectCollection _testProjects = new TestProjectCollection();


        public int TotalTestCount
        {
            get => _statistics?.TotalTestCount ?? 0;
            set
            {
                if (_statistics != null)
                {
                    _statistics.TotalTestCount = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(PassRate));
                    // 值变化时自动保存
                    SaveStatistics();
                }
            }
        }

        public int TotalPassedCount
        {
            get => _statistics?.TotalPassedCount ?? 0;
            set
            {
                if (_statistics != null)
                {
                    _statistics.TotalPassedCount = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(PassRate));
                    // 值变化时自动保存
                    SaveStatistics();
                }
            }
        }

        public int TotalFailedCount
        {
            get => _statistics?.TotalFailedCount ?? 0;
            set
            {
                if (_statistics != null)
                {
                    _statistics.TotalFailedCount = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(PassRate));
                    // 值变化时自动保存
                    SaveStatistics();
                }
            }
        }

        public double PassRate
        {
            get => _statistics?.CalculatePassRate() ?? 0.0;
        }

        // 测试进度属性
        public double TestProgress
        {
            get => _testProgress;
            set
            {
                _testProgress = value;
                OnPropertyChanged();
                UpdateProgressBar();
            }
        }

        public TimeSpan CurrentTestTotalDuration
        {
            get => _currentTestTotalDuration;
            set
            {
                _currentTestTotalDuration = value;
                OnPropertyChanged();
            }
        }

        // 测试步骤集合属性（用于数据绑定）
        public ObservableCollection<TestStepConfig> TestSteps
        {
            get => _testSteps;
            set
            {
                _testSteps = value;
                OnPropertyChanged();
               
            }
        }

        // 测试项目集合属性（用于分组显示）
        public TestProjectCollection TestProjects
        {
            get => _testProjects;
            set
            {
                _testProjects = value;
                OnPropertyChanged();
               
            }
        }

        /// <summary>主界面只显示最近几条，完整记录在独立日志窗口</summary>
        public ObservableCollection<LogEntry> RecentLogs => _recentLogs;

        /// <summary>完整运行日志</summary>
        public ObservableCollection<LogEntry> LogEntries => _logEntries;

        public TestInterfaceWindow()
        {
            InitializeComponent();
            DataContext = this;

            // 初始化测试设置
            _testSettings = TestSettings.Instance;
            
            InitializeStatistics();
            InitializeUI();
            UpdateStartupModeLogic();
            this.MouseDown += Window_MouseDown;
            this.SizeChanged += Window_SizeChanged;
            this.Loaded += Window_Loaded;
        }

        public TestInterfaceWindow(string username, string userRole)
        {
            InitializeComponent();
            DataContext = this;

            _isProductionMode = string.Equals((userRole ?? string.Empty).Trim(), "生产人员", StringComparison.Ordinal);
            
            // 初始化测试设置
            _testSettings = TestSettings.Instance;

            if (_isProductionMode && TestSettingsButton != null)
            {
                TestSettingsButton.IsEnabled = false;
                TestSettingsButton.Opacity = 0.55;
                TestSettingsButton.ToolTip = "生产人员不能修改测试设置";
            }
            
            if (CurrentUserText != null)
                CurrentUserText.Text = $"{username} ({userRole})";

            InitializeStatistics();
            UpdateStatisticsDisplay();
            InitializeUI();
            UpdateStartupModeLogic();
            this.MouseDown += Window_MouseDown;
        }

        private void InitializeStatistics()
        {
            try
            {
                // 使用AppData目录保存统计信息，确保用户有写入权限
                string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string appFolder = Path.Combine(appDataPath, "SIAT_TestSystem");
                _statisticsFilePath = Path.Combine(appFolder, "TestStatistics.xml");

                _statistics = TestStatistics.LoadFromFile(_statisticsFilePath);

                // 更新界面显示
                OnPropertyChanged(nameof(TotalTestCount));
                OnPropertyChanged(nameof(TotalPassedCount));
                OnPropertyChanged(nameof(TotalFailedCount));
                OnPropertyChanged(nameof(PassRate));

                AddLog($"统计信息已加载，总测试次数: {TotalTestCount}", "系统");
            }
            catch (Exception ex)
            {
                AddLog($"初始化统计信息失败: {ex.Message}", "错误");
                _statistics = new TestStatistics();
            }
        }

        private void SaveStatistics()
        {
            if (_statistics != null && !string.IsNullOrEmpty(_statisticsFilePath))
            {
                _statistics.SaveToFile(_statisticsFilePath);
                System.Diagnostics.Debug.WriteLine($"统计信息已保存: 总测试={TotalTestCount}, 通过={TotalPassedCount}, 失败={TotalFailedCount}");
            }
        }

        private void InitializeUI()
        {
            // 初始化定时器
            _testTimer = new DispatcherTimer();
            _clockTimer = new DispatcherTimer();
            _durationTimer = new DispatcherTimer();
            _testStopwatch = new Stopwatch();

            // 自动保存定时器
            _autoSaveTimer = new DispatcherTimer();
            _autoSaveTimer.Interval = TimeSpan.FromMinutes(5); // 每5分钟自动保存一次
            _autoSaveTimer.Tick += (s, e) => SaveStatistics();
            _autoSaveTimer.Start();

            InitializeTimers();

            // 不加载默认测试项目，测试开始前清空显示
            ClearTestItems();

            // 更新通过率显示
            if (PassRateText != null)
                PassRateText.Text = $"{PassRate:F2}%";

            AddLog("测试系统已启动", "系统");
            AddLog("请点击启动按钮开始测试", "提示");

            // 添加双击编辑功能
            InitializeDoubleClickEditing();

            // 显示统计信息状态
            DisplayStatisticsStatus();

            // 初始化用例文件显示
            UpdateTestCaseDisplay(null);

            // 初始化进度条
            InitializeProgressBar();
        }

        private void InitializeProgressBar()
        {
            // 初始化进度条
            TestProgress = 0.0;
            _totalTestSteps = 0;
            _completedTestSteps = 0;
        }

        private void DisplayStatisticsStatus()
        {
            try
            {
                if (!string.IsNullOrEmpty(_statisticsFilePath) && File.Exists(_statisticsFilePath))
        {
            FileInfo fileInfo = new FileInfo(_statisticsFilePath);
            AddLog($"统计文件: {fileInfo.Name} ({fileInfo.Length} bytes, 最后修改: {fileInfo.LastWriteTime:yyyy-MM-dd HH:mm})", "系统");
        }
            else
            {
                AddLog("未找到现有统计文件，将创建新文件", "系统");
            }
            }
            catch
            {
                // 忽略文件状态显示错误
            }
        }

        private void InitializeDoubleClickEditing()
        {
            if (TotalTestsBorder != null)
            {
                TotalTestsBorder.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ClickCount == 2 && !_isEditMode)
                    {
                        ModifyStatsButton_Click(null, null);
                    }
                };
            }

            if (TotalPassedBorder != null)
            {
                TotalPassedBorder.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ClickCount == 2 && !_isEditMode)
                    {
                        ModifyStatsButton_Click(null, null);
                        if (TotalPassedEditBox != null)
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                TotalPassedEditBox.Focus();
                                TotalPassedEditBox.SelectAll();
                            }), DispatcherPriority.Render);
                        }
                    }
                };
            }

            if (TotalFailedBorder != null)
            {
                TotalFailedBorder.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ClickCount == 2 && !_isEditMode)
                    {
                        ModifyStatsButton_Click(null, null);
                        if (TotalFailedEditBox != null)
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                TotalFailedEditBox.Focus();
                                TotalFailedEditBox.SelectAll();
                            }), DispatcherPriority.Render);
                        }
                    }
                };
            }
        }

        private void InitializeTimers()
        {
            // 初始化定时器
            if (_clockTimer != null)
            {
                _clockTimer.Interval = TimeSpan.FromSeconds(1);
                _clockTimer.Tick += ClockTimer_Tick;
                _clockTimer.Start();
            }

            // 测试定时器 - 每个项目测试间隔
            if (_testTimer != null)
            {
                _testTimer.Interval = TimeSpan.FromSeconds(2); // 2秒测试一个项目
                _testTimer.Tick += TestTimer_Tick;
            }

            // 总耗时定时器
            if (_durationTimer != null)
            {
                _durationTimer.Interval = TimeSpan.FromSeconds(1);
                _durationTimer.Tick += DurationTimer_Tick;
            }
        }

        private void ClearTestItems()
        {
            // 清空测试步骤集合
            _testSteps.Clear();
           
        }

        

        private void UpdateStatisticsDisplay()
        {
            try
            {
                // 更新文本显示
                if (TotalTestsText != null && !_isEditMode)
                    TotalTestsText.Text = TotalTestCount.ToString();

                if (TotalPassedText != null && !_isEditMode)
                    TotalPassedText.Text = TotalPassedCount.ToString();

                if (TotalFailedText != null && !_isEditMode)
                    TotalFailedText.Text = TotalFailedCount.ToString();

                if (PassRateText != null)
                    PassRateText.Text = $"{PassRate:F2}%";

                // 更新绑定属性通知
                OnPropertyChanged(nameof(TotalTestCount));
                OnPropertyChanged(nameof(TotalPassedCount));
                OnPropertyChanged(nameof(TotalFailedCount));
                OnPropertyChanged(nameof(PassRate));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"更新统计显示失败: {ex.Message}");
            }
        }


        private void UpdateProgressBar()
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    Dispatcher.InvokeAsync(UpdateProgressBar);
                    return;
                }

                if (TestProgressBar == null || ProgressPercentageText == null)
                    return;

                double progress = Math.Max(0, Math.Min(_testProgress, 100));
                TestProgressBar.Value = progress;
                ProgressPercentageText.Text = $"{progress:F1}%";

                if (ProgressDetailText != null)
                {
                    if (_isTesting)
                        ProgressDetailText.Text = $"执行中 {_completedTestSteps} / {_totalTestSteps} 步";
                    else if (_lastRunPassed.HasValue)
                        ProgressDetailText.Text = _lastRunPassed.Value ? "本次测试已通过" : "本次测试存在失败项";
                    else if (_lastRunStopped)
                        ProgressDetailText.Text = "本次测试已手动停止";
                    else
                        ProgressDetailText.Text = "等待开始";
                }

                if (progress >= 100)
                    TestProgressBar.Foreground = new SolidColorBrush(Color.FromRgb(30, 142, 62));
                else
                    TestProgressBar.Foreground = new SolidColorBrush(Color.FromRgb(11, 92, 171));

                if (RunDurationText != null)
                    RunDurationText.Text = $"{( _isTesting ? _currentTestStopwatch.Elapsed : _totalTestDuration).TotalSeconds:F3}s";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"更新进度条失败: {ex.Message}");
            }
        }

        private void UpdateRunStatsVisuals()
        {
            if (RunResultText == null) return;

            if (_lastRunPassed.HasValue)
            {
                bool pass = _lastRunPassed.Value;
                RunResultText.Text = pass ? "PASS" : "FAIL";
                RunResultText.Foreground = new SolidColorBrush(pass ? Color.FromRgb(30, 142, 62) : Color.FromRgb(198, 40, 40));
                RunResultBadgeText.Text = pass ? "通过" : "失败";
                RunResultBadgeText.Foreground = new SolidColorBrush(pass ? Color.FromRgb(30, 142, 62) : Color.FromRgb(198, 40, 40));
                RunResultBadge.Background = new SolidColorBrush(pass ? Color.FromRgb(232, 245, 233) : Color.FromRgb(253, 242, 242));
                RunResultDetailText.Text = _lastRunSummary;
            }
            else if (_isTesting)
            {
                RunResultText.Text = "RUNNING";
                RunResultText.Foreground = new SolidColorBrush(Color.FromRgb(11, 92, 171));
                RunResultBadgeText.Text = "测试中";
                RunResultBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(11, 92, 171));
                RunResultBadge.Background = new SolidColorBrush(Color.FromRgb(231, 241, 251));
                RunResultDetailText.Text = "正在按顺序执行测试步骤，请勿操作治具";
            }
            else if (_lastRunStopped)
            {
                RunResultText.Text = "STOPPED";
                RunResultText.Foreground = new SolidColorBrush(Color.FromRgb(178, 106, 0));
                RunResultBadgeText.Text = "已停止";
                RunResultBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(178, 106, 0));
                RunResultBadge.Background = new SolidColorBrush(Color.FromRgb(255, 244, 229));
                RunResultDetailText.Text = "本次测试被手动停止，未执行完所有步骤";
            }
            else
            {
                RunResultText.Text = "READY";
                RunResultText.Foreground = new SolidColorBrush(Color.FromRgb(52, 64, 84));
                RunResultBadgeText.Text = "待测试";
                RunResultBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133));
                RunResultBadge.Background = new SolidColorBrush(Color.FromRgb(242, 244, 247));
                RunResultDetailText.Text = _currentTestCase == null ? "选择用例并扫描条码后开始" : "等待条码或启动按钮";
            }

            RunStepCountText.Text = $"{_completedTestSteps} / {Math.Max(_totalTestSteps, _loadedProjects.Sum(p => p.Steps.Count))}";
            RunPassedText.Text = _currentRunPassedSteps.ToString();
            RunFailedText.Text = _currentRunFailedSteps.ToString();
            UpdateProgressBar();
        }

        private void UpdateBarcodeVisuals()
        {
            if (ProductBarcodeText == null) return;
            string text = BarcodeText?.Text?.Trim() ?? string.Empty;
            bool hasBarcode = !string.IsNullOrEmpty(text);
            ProductBarcodeText.Text = hasBarcode ? text : "等待扫码";
            ProductBarcodeText.Foreground = new SolidColorBrush(hasBarcode ? Color.FromRgb(17, 24, 39) : Color.FromRgb(152, 162, 179));
            BarcodeStateText.Text = hasBarcode ? "已读取" : "未扫码";
            BarcodeStateText.Foreground = new SolidColorBrush(hasBarcode ? Color.FromRgb(30, 142, 62) : Color.FromRgb(102, 112, 133));
        }

        private void UpdateTreeSummary()
        {
            if (TestTreeSummaryText == null) return;
            int projects = _loadedProjects.Count;
            int steps = _loadedProjects.Sum(p => p.Steps?.Count ?? 0);
            TestTreeSummaryText.Text = $"{projects} 个项目 / {steps} 个步骤";
            if (EmptyTreeHint != null)
                EmptyTreeHint.Visibility = projects == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateStartModeHint()
        {
            if (StartModeHintText == null) return;
            StartModeHintText.Text = _testSettings.StartMode switch
            {
                StartMode.Barcode => "条码启动",
                StartMode.Tooling => "工装启动",
                _ => "软件启动"
            };
        }

        private DateTime _lastToolingUiRefresh = DateTime.MinValue;

        private void UpdateToolingStatusVisuals()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(UpdateToolingStatusVisuals));
                return;
            }
            if (FixtureStateText == null) return;

            var now = DateTime.Now;
            if ((now - _lastToolingUiRefresh).TotalMilliseconds < 120) return;
            _lastToolingUiRefresh = now;

            string stateText;
            Color stateColor;
            Color stateBg;
            switch (_currentToolingState)
            {
                case ToolingState.WaitForBarcode:
                    stateText = "等待扫码"; stateColor = Color.FromRgb(178, 106, 0); stateBg = Color.FromRgb(255, 244, 229); break;
                case ToolingState.PressingDown:
                    stateText = "下压中"; stateColor = Color.FromRgb(11, 92, 171); stateBg = Color.FromRgb(231, 241, 251); break;
                case ToolingState.PressedDown:
                    stateText = "已到位"; stateColor = Color.FromRgb(11, 92, 171); stateBg = Color.FromRgb(231, 241, 251); break;
                case ToolingState.Testing:
                    stateText = "测试中"; stateColor = Color.FromRgb(30, 142, 62); stateBg = Color.FromRgb(232, 245, 233); break;
                case ToolingState.PressingUp:
                    stateText = "抬起中"; stateColor = Color.FromRgb(102, 112, 133); stateBg = Color.FromRgb(242, 244, 247); break;
                default:
                    stateText = _isEmergencyStop ? "急停" : "空闲";
                    stateColor = _isEmergencyStop ? Color.FromRgb(198, 40, 40) : Color.FromRgb(71, 84, 103);
                    stateBg = _isEmergencyStop ? Color.FromRgb(253, 242, 242) : Color.FromRgb(242, 244, 247);
                    break;
            }
            FixtureStateText.Text = stateText;
            FixtureStateText.Foreground = new SolidColorBrush(stateColor);
            FixtureStateBadge.Background = new SolidColorBrush(stateBg);

            bool connected = _isJigPortConnected;
            FixtureConnectionText.Text = connected
                ? $"{_testSettings.ToolingJigPort} 已连接"
                : (_testSettings.StartMode == StartMode.Tooling ? "串口未连接" : "待机");
            FixtureConnectionText.Foreground = new SolidColorBrush(connected ? Color.FromRgb(30, 142, 62) : Color.FromRgb(152, 162, 179));
            FixtureConnectionDot.Background = new SolidColorBrush(connected ? Color.FromRgb(30, 142, 62) : Color.FromRgb(152, 162, 179));

            void SetInput(Border dot, TextBlock state, bool active)
            {
                dot.Background = new SolidColorBrush(active ? Color.FromRgb(30, 142, 62) : Color.FromRgb(208, 213, 221));
                state.Text = active ? "触发" : "未触发";
                state.Foreground = new SolidColorBrush(active ? Color.FromRgb(30, 142, 62) : Color.FromRgb(152, 162, 179));
            }
            SetInput(Btn1Dot, Btn1StateText, _isButton1Pressed);
            SetInput(Btn2Dot, Btn2StateText, _isButton2Pressed);
            SetInput(FixtureDownDot, FixtureDownStateText, _isPressDownComplete);

            EmergencyDot.Background = new SolidColorBrush(_isEmergencyStop ? Color.FromRgb(198, 40, 40) : Color.FromRgb(30, 142, 62));
            EmergencyStateText.Text = _isEmergencyStop ? "已触发" : "正常";
            EmergencyStateText.Foreground = new SolidColorBrush(_isEmergencyStop ? Color.FromRgb(198, 40, 40) : Color.FromRgb(30, 142, 62));

            FixtureHintText.Text = _testSettings.StartMode == StartMode.Tooling
                ? "工装模式：按钮1+2 同时按下 → 扫码 → 下压到位 → 测试 → 自动抬起"
                : "当前非工装模式，治具动作仅在工装模式生效";
        }

        private void ExportLogButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "导出运行日志",
                    Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",
                    FileName = $"SIAT_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
                    InitialDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestLogs")
                };
                if (!Directory.Exists(dialog.InitialDirectory))
                    Directory.CreateDirectory(dialog.InitialDirectory);

                if (dialog.ShowDialog(this) == true)
                {
                    File.WriteAllText(dialog.FileName, BuildLogText());
                    AddLog($"日志已导出: {Path.GetFileName(dialog.FileName)}", "系统");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出日志失败：{ex.Message}", "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ClockTimer_Tick(object? sender, EventArgs e)
        {
            if (CurrentTimeText != null)
                CurrentTimeText.Text = DateTime.Now.ToString("HH:mm:ss");

            // 更新本次测试耗时显示
            if (CurrentTestTimeText != null)
            {
                if (_isTesting)
                {
                    // 测试进行中，显示计时器时间
                    CurrentTestTimeText.Text = $"{_currentTestStopwatch.Elapsed.TotalSeconds:F3}s";
                }
                else
                {
                    // 测试已结束，显示所有项目耗时总和
                    CurrentTestTimeText.Text = $"{_totalTestDuration.TotalSeconds:F3}s";
                }
            }
        }

        private void DurationTimer_Tick(object? sender, EventArgs e)
        {
            if (_isTesting && _testStopwatch?.IsRunning == true)
            {
                // 测试进行中，更新计时器时间
                _totalTestDuration = _testStopwatch.Elapsed;
                CurrentTestTotalDuration = _currentTestStopwatch.Elapsed;

                // 状态栏信息
                if (StatusMessageText != null)
                    StatusMessageText.Text = $"测试进行中... 本次测试耗时: {CurrentTestTotalDuration.TotalSeconds:F3}s";
            }
        }

        private void TestTimer_Tick(object? sender, EventArgs e)
        {
            
        }

       
      
        private void AddLog(string message, string type = "信息")
        {
            try
            {
                var entry = new LogEntry(DateTime.Now, type, message);

                lock (_logLock)
                {
                    _logBuilder.AppendLine(entry.ToFileLine());
                }

                void ApplyToUi()
                {
                    _logEntries.Add(entry);
                    if (_logEntries.Count > 10000)
                        _logEntries.RemoveAt(0);

                    _recentLogs.Add(entry);
                    while (_recentLogs.Count > 7)
                        _recentLogs.RemoveAt(0);

                    if (LogSummaryText != null)
                        LogSummaryText.Text = $"{_logEntries.Count} 条 · 最新 {entry.TimeText}";
                }

                if (Dispatcher.CheckAccess())
                    ApplyToUi();
                else
                    Dispatcher.BeginInvoke(new Action(ApplyToUi));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"添加日志失败: {ex.Message}");
            }
        }

        /// <summary>取完整日志文本，供保存和独立日志窗口复制</summary>
        public string BuildLogText()
        {
            lock (_logLock)
            {
                return _logBuilder.ToString();
            }
        }

        /// <summary>保存日志到 TestLogs；返回是否成功</summary>
        public bool SaveLogToFile()
        {
            try
            {
                if (string.IsNullOrEmpty(_currentBarcode))
                {
                    _currentBarcode = "UNKNOWN";
                }

                // 创建日志目录
                string logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestLogs");
                if (!Directory.Exists(logDir))
                {
                    Directory.CreateDirectory(logDir);
                }

                // 生成文件名：条码_日期.txt
                string fileName = $"{_currentBarcode}_{DateTime.Now:yyyyMMdd_HHmmss}.txt";
                string filePath = Path.Combine(logDir, fileName);

                // 写入日志文件
                File.WriteAllText(filePath, BuildLogText());
                
                AddLog($"测试日志已保存: {fileName}", "系统");
                return true;
            }
            catch (Exception ex)
            {
                AddLog($"保存日志失败: {ex.Message}", "错误");
                return false;
            }
        }

        private void OpenLogWindow_Click(object sender, RoutedEventArgs e)
        {
            if (_logWindow != null && _logWindow.IsVisible)
            {
                _logWindow.Activate();
                return;
            }

            _logWindow = new TestLogWindow(_logEntries, () => { SaveLogToFile(); })
            {
                Owner = this
            };
            _logWindow.Closed += (_, _) => _logWindow = null;
            _logWindow.Show();
        }

        private void Window_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                this.DragMove();
            }
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // 窗口大小变化时更新进度条
            UpdateProgressBar();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // 窗口加载完成后，延迟更新进度条以确保UI元素已完全加载
            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateProgressBar();
            }), DispatcherPriority.ApplicationIdle);
        }

        private async void WindowCloseButton_Click(object? sender, RoutedEventArgs e)
        {
            if (_isTesting)
            {
                var result = MessageBox.Show("测试正在进行中，确定要关闭窗口吗？", "确认关闭",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (result == MessageBoxResult.No)
                {
                    return;
                }
            }

            // 关窗安全动作：先停止测试，再确保治具抬起、指示灯熄灭
            if (_isTesting)
            {
                StopTesting();
            }
            if (_testSettings.StartMode == StartMode.Tooling)
            {
                SendPressUpCommand();
                SendLedOffCommand();
                _isToolingThreadRunning = false;
                try { _barcodeScanner?.Close(); } catch { }
                try { if (_jigSerialPort?.IsOpen == true) _jigSerialPort.Close(); } catch { }
                _isJigPortConnected = false;
                UpdateToolingStatusVisuals();
            }

            if (deviceCommunications.Count > 0)
            {
                AddLog("正在关闭设备连接...", "信息");
                await DisconnectAllDevicesAsync();
            }

            SaveStatistics();
            AddLog("应用程序关闭，统计信息已保存", "系统");
            StopRunningIndicator();

            this.Close();
        }

        private void WindowMinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            // 最小化窗口
            WindowState = WindowState.Minimized;
        }

        private void WindowMaximizeButton_Click(object sender, RoutedEventArgs e)
        {
            // 切换窗口最大化状态
            if (WindowState == WindowState.Normal)
            {
                WindowState = WindowState.Maximized;
                if (WindowMaximizeButton != null)
                    WindowMaximizeButton.Content = "🗗";
            }
            else
            {
                WindowState = WindowState.Normal;
                if (WindowMaximizeButton != null)
                    WindowMaximizeButton.Content = "🗖";
            }
        }

        private void TestSettingsButton_Click(object? sender, RoutedEventArgs e)
        {
            if (_isProductionMode)
            {
                MessageBox.Show("生产人员不能修改测试设置，请联系管理人员。", "权限不足",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var settings = TestSettings.Instance;
                var settingsWindow = new TestSettingsWindow(settings);
                if (settingsWindow.ShowDialog() == true)
                {
                    // 设置已保存，更新当前测试界面的启动方式逻辑
                    UpdateStartupModeLogic();
                }
            }
            catch (Exception ex)
            {
                AddLog($"打开测试设置失败: {ex.Message}", "错误");
            }
        }

        private void StartTestButton_Click(object? sender, RoutedEventArgs e)
        {
            if (_isTesting)
            {
                MessageBox.Show("测试正在进行中", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            


            // 检查是否已加载用例文件
            if (_currentTestCase == null)
            {
                MessageBox.Show("请先选择测试用例文件", "提示", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 检查是否已扫描条码
            if (BarcodeText != null && (string.IsNullOrEmpty(BarcodeText.Text) || BarcodeText.Text == "请扫描条码..."))
            {
                var result = MessageBox.Show("未扫描产品条码，是否继续测试？", "确认",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.No)
                {
                    return;
                }
                _currentBarcode = "UNKNOWN";
            }
            else if (BarcodeText != null)
            {
                _currentBarcode = BarcodeText.Text;
            }

            if (!CheckRequiredDevicesConnected())
                return;

            StartTesting();
        }

        /// <summary>
        /// 当前用例步骤实际引用到的设备名（插件步骤本身不算设备）
        /// </summary>
        private List<string> GetRequiredDeviceNames()
        {
            return _loadedProjects
                .SelectMany(p => p.Steps)
                .Select(s => (s.DeviceName ?? string.Empty).Trim())
                .Where(n => n.Length > 0 && n != "插件步骤")
                .Distinct()
                .OrderBy(n => n)
                .ToList();
        }

        /// <summary>
        /// 开测前检查当前用例实际用到的设备，避免跑到一半才发现设备没连上
        /// </summary>
        private bool CheckRequiredDevicesConnected()
        {
            var required = GetRequiredDeviceNames();

            var faults = new List<string>();
            if (_testSettings.StartMode == StartMode.Tooling)
            {
                if (string.IsNullOrWhiteSpace(_testSettings.ToolingJigPort))
                    faults.Add("• 治具卡：未配置串口");
                else if (!_isJigPortConnected)
                    faults.Add($"• 治具卡：{_testSettings.ToolingJigPort}（{_testSettings.ToolingJigBaudRate}）未连接");
            }

            foreach (var name in required)
            {
                var comm = deviceCommunications.TryGetValue(name, out var c) ? c : null;
                if (comm == null)
                {
                    string endpoint = _deviceEndpoints.TryGetValue(name, out var ep) ? $"（{ep}）" : string.Empty;
                    faults.Add($"• {name}{endpoint}：未连接");
                }
                else if (!comm.IsConnected)
                {
                    string endpoint = _deviceEndpoints.TryGetValue(name, out var ep) ? $"（{ep}）" : string.Empty;
                    faults.Add($"• {name}{endpoint}：{comm.ConnectionStatus}");
                }
            }

            if (faults.Count == 0)
                return true;

            string message = "以下设备/治具卡未就绪：\r\n\r\n" + string.Join("\r\n", faults)
                + "\r\n\r\n继续测试时，相关步骤可能直接失败。\r\n请检查设备供电、通讯线、COM 口和 IP/端口配置。";
            AddLog($"开测前设备检查：{string.Join("；", faults)}", "警告");
            var choice = MessageBox.Show(message + "\r\n\r\n是否仍要继续测试？", "设备未就绪",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            return choice == MessageBoxResult.Yes;
        }

        #region 测试运行实时指示
        /// <summary>测试开始时显示右下角动态提示：旋转弧 + 脉冲光环</summary>
        private void StartRunningIndicator()
        {
            if (RunningIndicator == null)
                return;

            RunningIndicator.Visibility = Visibility.Visible;

            var scaleX = new DoubleAnimation(1, 1.35, TimeSpan.FromMilliseconds(1400))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            var scaleY = new DoubleAnimation(1, 1.35, TimeSpan.FromMilliseconds(1400))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            PulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
            PulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);

            var fade = new DoubleAnimation(0.85, 0, TimeSpan.FromMilliseconds(1400))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            PulseRing.BeginAnimation(UIElement.OpacityProperty, fade);

            AnimateBar(Bar1Scale, 650);
            AnimateBar(Bar2Scale, 820);
            AnimateBar(Bar3Scale, 540);
            AnimateBar(Bar4Scale, 900);
            AnimateBar(Bar5Scale, 700);
        }

        private static void AnimateBar(ScaleTransform transform, int durationMs)
        {
            var animation = new DoubleAnimation(0.28, 1, TimeSpan.FromMilliseconds(durationMs))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }

        /// <summary>测试停止或结束时收起动态提示，并停掉动画</summary>
        private void StopRunningIndicator()
        {
            if (RunningIndicator == null)
                return;

            RunningIndicator.Visibility = Visibility.Collapsed;

            PulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            PulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            PulseRing.BeginAnimation(UIElement.OpacityProperty, null);
            PulseRing.Opacity = 0;

            Bar1Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Bar2Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Bar3Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Bar4Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Bar5Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        }
        #endregion



        #region 创建与关闭死循环任务
        /// <summary>
        /// 创建循环后台任务，支持CancellationToken取消，延时可中断
        /// </summary>
        /// <param name="action">循环执行逻辑</param>
        /// <param name="time">间隔ms</param>
        /// <param name="taskDes">任务描述</param>
        /// <param name="token">取消令牌</param>
        /// <returns></returns>
        public static Task PlayTaskRun(Action action, int time, string taskDes = "", CancellationToken token = default)
        {
            return Task.Run(async () =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        action?.Invoke();
                        await Task.Delay(time, token);
                    }
                }
                catch (OperationCanceledException)
                {
                    //正常取消，忽略
                }
                catch (Exception ex)
                {
                    //业务异常日志，防止循环卡死
                }
            }, token);
        }
        #endregion


        /// <summary>
        /// 工装流程启动测试（跳过UI确认，直接使用已扫描的条码）
        /// </summary>
        private void StartTestFromTooling()
        {
            if (_isTesting)
                return;

            if (_currentTestCase == null)
            {
                AddLog("工装启动测试失败：未加载测试用例", "错误");
                return;
            }

            if (BarcodeText != null && !string.IsNullOrEmpty(BarcodeText.Text))
            {
                _currentBarcode = BarcodeText.Text;
            }
            else
            {
                _currentBarcode = "UNKNOWN";
            }

            if (!CheckRequiredDevicesConnected())
                return;

            StartTesting();
        }

        /// <summary>
        /// 添加测试项到界面
        /// </summary>
        /// <param name="projectConfig">测试项目配置</param>
        /// <param name="isExpanded">是否展开显示</param>
        /// <param name="totalDuration">项目总耗时</param>
        private void AddTestItem(TestProjectConfig projectConfig, bool isExpanded = true, TimeSpan? totalDuration = null)
        {
            // 创建视图模型（步骤状态、实际值、耗时已由ExecuteTestStep在执行时更新）
            var projectViewModel = new TestProjectViewModel(projectConfig);
            projectViewModel.IsExpanded = isExpanded;

            // 添加到集合
            _testProjects.Add(projectViewModel);

            // 设置项目总耗时（在添加到集合后设置，确保PropertyChanged事件能被UI捕获）
            if (totalDuration.HasValue)
            {
                projectViewModel.TotalDuration = totalDuration.Value;
            }

            // 更新UI
            OnPropertyChanged(nameof(TestProjects));
        }

     

        /// <summary>
        /// 将步骤输入绑定中 SelectedVariable 的属性与项目变量定义（_Variables.xml）同步。
        /// 步骤的 InputVariable 来自 _Steps.xml，其 Value/Unit 等可能在用户
        /// 编辑变量后变成旧数据。此方法用项目变量定义中的最新值覆盖输入绑定的 SelectedVariable，
        /// 确保变量显示步骤读到的是变量定义中的当前初始值。
        /// </summary>
        private void SyncBindingVariablesFromProjectVariables()
        {
            foreach (var projectConfig in _loadedProjects)
            {
                foreach (var step in projectConfig.Steps)
                {
                    if (step.InputBindings == null) continue;
                    foreach (var binding in step.InputBindings)
                    {
                        if (binding.SelectedVariable == null) continue;
                        var pv = binding.SelectedVariable;
                        var projectVar = projectConfig.Variables.FirstOrDefault(v =>
                            string.Equals(v.Name, pv.VariableName, StringComparison.OrdinalIgnoreCase));
                        if (projectVar != null)
                        {
                            pv.Value = projectVar.Value;
                            pv.Unit = projectVar.Unit;
                            pv.Description = projectVar.Description;
                            pv.VariableType = projectVar.Type;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 保存所有项目变量和步骤输入绑定中变量的初始值，用于每次测试开始前重置。
        /// </summary>
        private void StoreInitialVariableValues()
        {
            _initialVariableValues.Clear();
            _initialBindingVariableValues.Clear();
            foreach (var projectConfig in _loadedProjects)
            {
                // 保存项目变量的初始值
                foreach (var variable in projectConfig.Variables)
                {
                    _initialVariableValues[variable] = variable.Value;
                }
                // 保存步骤输入绑定中所引用变量的初始值
                foreach (var step in projectConfig.Steps)
                {
                    if (step.InputBindings == null) continue;
                    foreach (var binding in step.InputBindings)
                    {
                        if (binding.SelectedVariable != null)
                        {
                            _initialBindingVariableValues[binding.SelectedVariable] = binding.SelectedVariable.Value;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 将所有项目变量和步骤输入绑定中的变量值重置为初始值。
        /// 在每次测试开始前调用，确保多次测试时变量值回到初始状态。
        /// </summary>
        private void ResetVariableValuesToInitial()
        {
            foreach (var kvp in _initialVariableValues)
            {
                kvp.Key.Value = kvp.Value;
                kvp.Key.ActualValue = string.Empty;
            }
            foreach (var kvp in _initialBindingVariableValues)
            {
                kvp.Key.Value = kvp.Value;
            }
        }

        /// <summary>
        /// 初始化测试状态
        /// </summary>
        private void InitializeTestState()
        {
            // 开始测试，清除所有显示
            _isTesting = true;
            StartRunningIndicator();
            _lastRunPassed = null;
            _lastRunStopped = false;
            _lastRunSummary = string.Empty;
            _currentRunPassedSteps = 0;
            _currentRunFailedSteps = 0;
            _testStopwatch?.Start();
            _currentTestStopwatch.Restart();
            _testTimer?.Start();
            _durationTimer?.Start();

            // 清除所有显示
            _testProjects.Clear();
            OnPropertyChanged(nameof(TestProjects));

            // 重置测试进度
            InitializeProgressBar();
            _totalTestSteps = _loadedProjects.Sum(p => p.Steps.Count);

            // 重置所有变量值为初始值，确保多次测试时变量从初始状态开始
            ResetVariableValuesToInitial();

            // 重置所有项目和步骤的状态
            foreach (var projectConfig in _loadedProjects)
            {
                // 重置步骤状态
                foreach (var step in projectConfig.Steps)
                {
                    step.Status = TestStepStatus.Pending;
                    step.ActualValue = string.Empty;
                    step.Duration = TimeSpan.Zero;
                }
            }

            // 更新UI状态
            if (TestStatusIndicator != null)
                TestStatusIndicator.Background = Brushes.Green;

            if (TestStatusText != null)
                TestStatusText.Text = "测试中";

            if (StartTestButton != null)
                StartTestButton.IsEnabled = false;

            if (StopTestButton != null)
                StopTestButton.IsEnabled = true;

            if (StatusMessageText != null)
                StatusMessageText.Text = "测试进行中...";

            UpdateRunStatsVisuals();
        }

        /// <summary>
        /// 关闭当前的测试结果弹窗
        /// </summary>
        private void CloseResultDialog()
        {
            if (_currentResultDialog != null)
            {
                try
                {
                    if (_currentResultDialog.IsVisible)
                    {
                        _currentResultDialog.Close();
                    }
                }
                catch { }
                _currentResultDialog = null;
            }
        }

        private void StartTesting()
        {
            try
            {
                // 关闭上一次的测试结果弹窗
                CloseResultDialog();

                // 初始化测试状态
                InitializeTestState();

                // 记录测试开始
                AddLog($"开始测试用例: {_currentTestCase?.Name}", "开始");
                AddLog($"产品条码: {_currentBarcode}", "信息");
                AddLog($"包含 {_testProjects.Count} 个项目", "信息");

                // 测试开始时停止工装测试流程
                _isToolingTestFlowEnabled = false;
                AddLog("测试开始，停止工装测试流程", "工装");

                // 启动测试执行任务
                Task.Run(() => ExecuteTestCase());
            }
            catch (Exception ex)
            {
                AddLog($"启动测试失败: {ex.Message}", "错误");
                StopTesting();
            }
        }

        private async Task ExecuteTestCase()
        {
            try
            {
                if (_currentTestCase == null || _loadedProjects.Count == 0)
                {
                    throw new Exception("未加载有效的测试用例");
                }

                int totalSteps = _loadedProjects.Sum(p => p.Steps.Count);
                int currentStep = 0;
                int passedSteps = 0;
                int failedSteps = 0;
                int displayOnlySteps = 0;
                var stepResults = new List<TestStepResult>();
                var testStartTime = DateTime.Now;
                bool stoppedByFailure = false;



                // 执行每个项目的测试步骤
                foreach (var projectConfig in _loadedProjects.OrderBy(p => p.Order))
                {
                    // 记录项目开始时间
                    var projectStartTime = DateTime.Now;
                
                    // 执行项目中的每个步骤
                    foreach (var step in projectConfig.Steps.OrderBy(s => s.Order))
                    {
                        currentStep++;
                        var stepResult = await ExecuteTestStep(step, currentStep, totalSteps);
                        stepResults.Add(stepResult);

                        // 统计步骤结果：只显示项不计入通过/失败
                        if (!stepResult.IsJudged)
                        {
                            displayOnlySteps++;
                        }
                        else if (stepResult.IsSuccess)
                        {
                            passedSteps++;
                        }
                        else
                        {
                            failedSteps++;
                        }

                        _currentRunPassedSteps = passedSteps;
                        _currentRunFailedSteps = failedSteps;
                        await Dispatcher.InvokeAsync(UpdateRunStatsVisuals);

                        // 更新测试进度
                        _completedTestSteps++;
                        if (_totalTestSteps > 0)
                        {
                            TestProgress = (_completedTestSteps / (double)_totalTestSteps) * 100.0;
                        }
                        else
                        {
                            TestProgress = 0.0;
                        }

                        // 检查是否被停止
                        if (!_isTesting)
                        {
                            AddLog("测试被手动停止", "停止");
                        
                            // 计算所有已执行项目耗时的总和
                            TimeSpan partialDurationFromProjects = TimeSpan.Zero;
                            await Dispatcher.InvokeAsync(() =>
                            {
                                foreach (var project in _testProjects)
                                {
                                    partialDurationFromProjects += project.TotalDuration;
                                }
                            });

                            if (_testSettings.AutoGenerateReport)
                            {
                                // 生成部分测试报告，传递计算好的总耗时
                                await GenerateTestReport(stepResults, passedSteps, failedSteps, false, partialDurationFromProjects);
                            }
                            else
                            {
                                AddLog("已按设置跳过自动报告（手动停止，仅保留日志）", "报告");
                            }
                            return;
                        }

                        if (!stepResult.IsSuccess && !_testSettings.ContinueOnFailure)
                        {
                            stoppedByFailure = true;
                            AddLog($"步骤失败，按设置立即停止：{step.Name}", "停止");
                            break;
                        }
                    }

                    // 计算项目总耗时
                    var projectDuration = DateTime.Now - projectStartTime;
                
                    // 在项目执行完成后，将该项目添加到界面（失败即停也保留已执行的部分）
                    await Dispatcher.InvokeAsync(() =>
                    {
                        // 添加项目到界面，并传递项目总耗时
                        AddTestItem(projectConfig, true, projectDuration);
                    });

                    AddLog($"项目 {projectConfig.Name} 执行完成并显示到界面", "完成");

                    if (stoppedByFailure)
                        break;
                }

                // 测试完成
                await Dispatcher.InvokeAsync(() =>
                {
                    // 测试通过条件：没有失败的步骤
                    bool testPassed = failedSteps == 0;
                    string resultText = testPassed ? "通过" : "失败";

                    // 计算所有项目耗时的总和，并设置为总耗时
                    TimeSpan totalDurationFromProjects = TimeSpan.Zero;
                    foreach (var project in _testProjects)
                    {
                        totalDurationFromProjects += project.TotalDuration;
                    }

                    // 更新总耗时为所有项目耗时的总和
                    _totalTestDuration = totalDurationFromProjects;
                    CurrentTestTotalDuration = totalDurationFromProjects;

                    AddLog($"测试用例执行完成 - 结果: {resultText}", testPassed ? "完成" : "失败");
                    AddLog($"测试总耗时: {_totalTestDuration.TotalSeconds:F3}s (所有项目耗时总和)", "统计");

                    if (StatusMessageText != null)
                        StatusMessageText.Text = $"测试完成 - {resultText}";

                    // 更新统计信息
                    TotalTestCount++;
                    if (testPassed)
                    {
                        TotalPassedCount++;
                    }
                    else
                    {
                        TotalFailedCount++;
                    }

                    // 记录详细统计
                    AddLog($"测试统计: 总步骤={totalSteps}, 通过={passedSteps}, 失败={failedSteps}, 只显示={displayOnlySteps}", "统计");
                    if (stoppedByFailure)
                        AddLog("已按“失败即停”结束，剩余步骤未执行", "停止");

                    string displayOnlySummary = displayOnlySteps > 0 ? $" · {displayOnlySteps} 项只显示" : string.Empty;
                    _lastRunPassed = testPassed;
                    _lastRunSummary = testPassed
                        ? $"PASS · {passedSteps} 项通过{displayOnlySummary}"
                        : $"FAIL · {failedSteps} 项失败 / {passedSteps} 项通过{displayOnlySummary}";

                    if (_testSettings.AutoGenerateReport)
                    {
                        // 生成完整测试报告，传递计算好的总耗时
                        Task.Run(() => GenerateTestReport(stepResults, passedSteps, failedSteps, testPassed, _totalTestDuration));
                    }
                    else
                    {
                        AddLog("已按设置跳过自动测试报告", "报告");
                    }

                    // 停止测试
                    StopTesting();
                    UpdateRunStatsVisuals();

                    // 显示测试结果弹窗（关闭旧弹窗）
                    if (_testSettings.ShowResultDialog)
                    {
                        CloseResultDialog();
                        _currentResultDialog = new TestResultDialog(testPassed);
                        _currentResultDialog.Closed += (s, e) => _currentResultDialog = null;
                        _currentResultDialog.ShowDialog();
                    }
                });
            }
            catch (Exception ex)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"测试执行失败: {ex.Message}", "错误");
                    StopTesting();
                });
            }
        }

        private async Task<TestStepResult> ExecuteTestStep(TestStepConfig step, int currentStep, int totalSteps)
        {
            try
            {
                // 在_testProjects中查找对应的步骤引用
                TestStepConfig stepInProjects = null;
                await Dispatcher.InvokeAsync(() =>
                {
                    // 遍历所有项目，找到对应的步骤
                    foreach (var project in _testProjects)
                    {
                        stepInProjects = project.Steps.FirstOrDefault(s => s.Name == step.Name && s.Order == step.Order);
                        if (stepInProjects != null)
                            break;
                    }
                });

                // 更新步骤状态
                await Dispatcher.InvokeAsync(() =>
                {
                    if (StatusMessageText != null)
                        StatusMessageText.Text = $"执行步骤 {currentStep}/{totalSteps}: {step.Name}";

                    AddLog($"执行步骤: {step.Name}", "步骤");
                    
                    // 更新步骤状态为运行中
                    if (stepInProjects != null)
                    {
                        stepInProjects.Status = TestStepStatus.Running;
                    }
                    step.Status = TestStepStatus.Running;
                });

                // 创建测试执行引擎实例，并传递设备通讯实例
                var executionEngine = new TestExecutionEngine(deviceCommunications);
                
                // 注册进度事件
                executionEngine.StepProgress += (sender, args) =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        AddLog($"步骤进度: {step.Name} - {args.Message} ({args.Progress}%)", "进度");
                    });
                };

                // 注册变量更新事件
                executionEngine.VariableUpdated += (sender, args) =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        UpdateVariableDisplay(args.Variable);
                    });
                };

                // 准备项目变量的Value属性值
                var variables = new Dictionary<string, object>();
                // 添加条码信息到变量字典，以便插件步骤使用
                variables["Barcode"] = _currentBarcode;
               
                
                // 执行测试步骤，传递项目变量的Value属性值
                var result = await executionEngine.ExecuteStepAsync(step, variables);

                // 根据执行结果更新步骤状态、实际值和耗时
                // 项目添加到界面时（AddTestItem），TestProjectViewModel会深拷贝步骤，因此此处更新step即可
                await Dispatcher.InvokeAsync(() =>
                {
                    // 变量显示步骤：判断项看 PASS/FAIL，只显示项不参与判定
                    bool isPass = result.IsSuccess;
                    bool isJudged = result.IsJudged;

                    step.Status = isJudged
                        ? (isPass ? TestStepStatus.Passed : TestStepStatus.Failed)
                        : TestStepStatus.Skipped;
                    step.ActualValue = result.ActualValue;
                    step.Duration = result.Duration;

                    // 若该步骤已存在于_testProjects中，则同步更新其引用
                    foreach (var project in _testProjects)
                    {
                        var stepInProjects = project.Steps.FirstOrDefault(s => s.Name == step.Name && s.Order == step.Order);
                        if (stepInProjects != null)
                        {
                            stepInProjects.Status = step.Status;
                            stepInProjects.ActualValue = step.ActualValue;
                            stepInProjects.Duration = step.Duration;
                            break;
                        }
                    }

                    // 变量显示步骤：同步更新 DisplayVariables 中的对应项(实测值/单位/PASS-FAIL)
                    if (string.Equals(step.Name, "变量显示", StringComparison.OrdinalIgnoreCase))
                    {
                        SyncDisplayVariable(step, isPass, isJudged);
                    }

                    // 执行类失败：日志和弹窗都要带步骤、设备、端点，方便现场直接定位
                    if (!result.IsSuccess)
                    {
                        string error = string.IsNullOrWhiteSpace(result.ErrorMessage)
                            ? "执行失败（未返回错误信息）"
                            : result.ErrorMessage;
                        string deviceName = string.IsNullOrWhiteSpace(step.DeviceName) ? "未指定设备" : step.DeviceName;
                        string endpoint = _deviceEndpoints.TryGetValue(deviceName, out var ep) ? $"（{ep}）" : string.Empty;
                        string detail = $"步骤：{step.Name}\r\n设备：{deviceName}{endpoint}\r\n原因：{error}";

                        AddLog($"步骤执行失败：{step.Name} | 设备：{deviceName}{endpoint} | {error}", "错误");

                        // 变量显示判不合格属于产品判定，不弹设备错误框
                        if (!string.Equals(step.Name, "变量显示", StringComparison.OrdinalIgnoreCase))
                        {
                            string title = error.Contains("超时") ? "设备通信超时" : "设备执行失败";
                            MessageBox.Show(detail, title, MessageBoxButton.OK, MessageBoxImage.Error);
                            StopTesting();
                        }
                    }
                });

                return result;

            }
            catch (TimeoutException ex)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    // 更新原始步骤状态
                    step.Status = TestStepStatus.Failed;
                    step.ActualValue = $"超时: {ex.Message}";

                    // 在_testProjects中查找对应的步骤引用并更新状态
                    foreach (var project in _testProjects)
                    {
                        var stepInProjects = project.Steps.FirstOrDefault(s => s.Name == step.Name && s.Order == step.Order);
                        if (stepInProjects != null)
                        {
                            stepInProjects.Status = TestStepStatus.Failed;
                            stepInProjects.ActualValue = $"超时: {ex.Message}";
                            break;
                        }
                    }

                    AddLog($"步骤执行超时: {step.Name} - {ex.Message}", "错误");
                    
                    // 显示超时弹窗
                    MessageBox.Show(ex.Message, "设备超时", MessageBoxButton.OK, MessageBoxImage.Error);
                    
                    // 停止测试
                    StopTesting();
                });

                // 返回失败的测试结果
                return new TestStepResult
                {
                    StepName = step.Name,
                    IsSuccess = false,
                    ActualValue = $"超时: {ex.Message}",
                    Duration = TimeSpan.Zero,
                    ErrorMessage = ex.Message
                };
            }
            catch (Exception ex)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    // 更新原始步骤状态
                    step.Status = TestStepStatus.Failed;
                    step.ActualValue = $"异常: {ex.Message}";

                    // 在_testProjects中查找对应的步骤引用并更新状态
                    foreach (var project in _testProjects)
                    {
                        var stepInProjects = project.Steps.FirstOrDefault(s => s.Name == step.Name && s.Order == step.Order);
                        if (stepInProjects != null)
                        {
                            stepInProjects.Status = TestStepStatus.Failed;
                            stepInProjects.ActualValue = $"异常: {ex.Message}";
                            break;
                        }
                    }

                    AddLog($"步骤执行异常: {step.Name} - {ex.Message}", "错误");
                    
                    // 显示异常弹窗
                    MessageBox.Show($"执行步骤 {step.Name} 时发生错误: {ex.Message}", "测试错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    
                    // 停止测试
                    StopTesting();
                });

                // 返回失败的测试结果
                return new TestStepResult
                {
                    StepName = step.Name,
                    IsSuccess = false,
                    ActualValue = $"异常: {ex.Message}",
                    Duration = TimeSpan.Zero,
                    ErrorMessage = ex.Message
                };
            }
        }

        private void StopTestButton_Click(object? sender, RoutedEventArgs e)
        {
            StopTesting();
            AddLog("测试已手动停止", "停止");
        }

        private void StopTesting()
        {
            if (!_isTesting) return;

            try
            {
                _isTesting = false;
                StopRunningIndicator();
                _lastRunStopped = !_lastRunPassed.HasValue;

                _testStopwatch?.Stop();
                _currentTestStopwatch.Stop();
                _testTimer?.Stop();
                _durationTimer?.Stop();

                AddLog("测试已停止", "停止");

                // 计算所有项目耗时的总和，并更新总耗时
                TimeSpan totalDurationFromProjects = TimeSpan.Zero;
                foreach (var project in _testProjects)
                {
                    totalDurationFromProjects += project.TotalDuration;
                }
                
                // 更新总耗时为所有项目耗时的总和
                _totalTestDuration = totalDurationFromProjects;
                CurrentTestTotalDuration = totalDurationFromProjects;
                
                // 更新界面上的本次测试耗时显示
                if (CurrentTestTimeText != null)
                {
                    CurrentTestTimeText.Text = $"{_totalTestDuration.TotalSeconds:F3}s";
                }
                
                // 更新状态栏信息
                if (StatusMessageText != null)
                {
                    StatusMessageText.Text = _lastRunPassed.HasValue
                        ? $"测试完成 - {(_lastRunPassed.Value ? "通过" : "失败")} - 总耗时: {_totalTestDuration.TotalSeconds:F3}s"
                        : $"测试已停止 - 总耗时: {_totalTestDuration.TotalSeconds:F3}s";
                }

                // 更新UI状态，保留本次结果
                if (_lastRunPassed.HasValue)
                {
                    if (TestStatusIndicator != null)
                        TestStatusIndicator.Background = _lastRunPassed.Value ? Brushes.Green : Brushes.Firebrick;
                    if (TestStatusText != null)
                        TestStatusText.Text = _lastRunPassed.Value ? "通过" : "失败";
                }
                else
                {
                    if (TestStatusIndicator != null)
                        TestStatusIndicator.Background = _lastRunStopped ? Brushes.DarkOrange : Brushes.Gray;
                    if (TestStatusText != null)
                        TestStatusText.Text = _lastRunStopped ? "已停止" : "就绪";
                }

                if (StartTestButton != null)
                    StartTestButton.IsEnabled = true;

                if (StopTestButton != null)
                    StopTestButton.IsEnabled = false;

                // 测试完成后根据工装状态发送抬起指令
                if (_currentToolingState == ToolingState.Testing)
                {
                    // 状态机在Testing→PressingUp转换中会自动发送抬起指令，这里不重复发送
                }
                else if (_testSettings.StartMode == StartMode.Tooling)
                {
                    // 非测试状态下停止测试，主动发送抬起指令确保工装安全
                    SendPressUpCommand();
                    SendLedOffCommand();
                }
                
                // 重新启用工装测试流程
                _isToolingTestFlowEnabled = true;
                _isScanTriggered = false;
                AddLog("测试完成，重新启用工装测试流程", "工装");

                // 工装启动模式下，清空条码文本，下一轮测试需要重新扫码
                if (_testSettings.StartMode == StartMode.Tooling && BarcodeText != null)
                {
                    BarcodeText.Text = string.Empty;
                    _currentBarcode = string.Empty;
                }

                if (_testSettings.AutoSaveLog)
                {
                    SaveLogToFile();
                }
                else
                {
                    AddLog("已按设置跳过自动保存日志", "设置");
                }
                UpdateStatisticsDisplay();
                UpdateRunStatsVisuals();
            }
            catch (Exception ex)
            {
                AddLog($"停止测试失败: {ex.Message}", "错误");
            }
        }

        private void SimulateScanButton_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                string[] productTypes = { "型号A-100", "型号B-200", "型号C-300", "型号D-400" };
                string[] batchNumbers = { "2023-10-001", "2023-10-002", "2023-11-001", "2023-11-002" };

                Random random = new Random();
                string barcode = $"SN{random.Next(100000, 999999)}";
                string product = productTypes[random.Next(productTypes.Length)];
                string batch = batchNumbers[random.Next(batchNumbers.Length)];

                if (BarcodeText != null)
                    BarcodeText.Text = barcode;

                if (ProductNameText != null)
                    ProductNameText.Text = product;

                if (BatchNumberText != null)
                    BatchNumberText.Text = batch;

                
            }
            catch (Exception ex)
            {
                AddLog($"模拟扫描失败: {ex.Message}", "错误");
            }
        }



        // 选择用例文件按钮点击事件
        private void SelectTestCaseButton_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                // 弹出独立的用例选择界面，双击或点击打开确认选择
                var selectionWindow = new TestCaseSelectionWindow
                {
                    Owner = this
                };

                if (selectionWindow.ShowDialog() == true && !string.IsNullOrEmpty(selectionWindow.SelectedTestCasePath))
                {
                    LoadTestCaseFile(selectionWindow.SelectedTestCasePath);
                    UpdateTreeSummary();
                    UpdateRunStatsVisuals();
                }
            }
            catch (Exception ex)
            {
                AddLog($"选择用例文件失败: {ex.Message}", "错误");
                MessageBox.Show($"选择用例文件失败: {ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // 用于存储设备通讯实例
        private Dictionary<string, CommunicationManagement.ICommunication> deviceCommunications = new Dictionary<string, CommunicationManagement.ICommunication>();
        private readonly Dictionary<string, string> _deviceEndpoints = new Dictionary<string, string>();
        private readonly List<string> _deviceConnectionErrors = new List<string>();



        // 加载用例文件
        private async void LoadTestCaseFile(string filePath)
        {
            // 保存当前状态，以便在加载失败时恢复
            var originalTestCase = _currentTestCase;
            var originalLoadedProjects = new List<TestProjectConfig>(_loadedProjects);
            var originalTestProjects = new ObservableCollection<TestProjectViewModel>(_testProjects);
            var originalDeviceCommunications = new Dictionary<string, CommunicationManagement.ICommunication>(deviceCommunications);
            var originalFilePath = _currentTestCase != null ? filePath : null;

            try
            {
                AddLog($"正在加载用例文件: {Path.GetFileName(filePath)}", "加载");

                // 加载用例配置
                _currentTestCase = TestCaseManager.LoadTestCase(filePath);

                // 验证用例文件
                if (!TestCaseManager.ValidateTestCase(_currentTestCase))
                {
                    throw new Exception("用例文件格式无效或项目文件不存在");
                }

                // 加载所有项目配置
                _loadedProjects.Clear();
                foreach (var project in _currentTestCase.Projects)
                {
                    try
                    {
                        var projectConfig = TestProjectConfig.LoadFromFile(project.ProjectPath);
                        
                        // 设置项目的Order属性
                        projectConfig.Order = project.Order;
                        
                        // 应用TestCaseProject中的Variables属性（如果存在）
                        if (project.Variables != null && project.Variables.Count > 0)
                        {
                            // 更新项目配置中的变量，而不是直接替换
                            foreach (var variable in project.Variables)
                            {
                                // 查找是否已存在同名变量
                                var existingVariable = projectConfig.Variables.FirstOrDefault(v => v.Name == variable.VariableName);
                                if (existingVariable != null)
                                {
                                    existingVariable.Unit = variable.Unit ?? existingVariable.Unit;
                                }
                                else
                                {
                                    // 如果变量不存在，创建新变量
                                    var testVariable = new TestVariable
                                    {
                                        Name = variable.VariableName ?? "未命名变量",
                                        Type = variable.VariableType ?? "string",
                                        Value = variable.Value ?? "", // 包含Value属性的值
                                        Description = variable.Description ?? "",
                                        Unit = variable.Unit ?? "-"
                                    };
                                    projectConfig.Variables.Add(testVariable);
                                }
                            }
                            AddLog($"已应用项目变量配置: {project.Name} ({project.Variables.Count} 个变量)", "加载");
                        }
                        
                        _loadedProjects.Add(projectConfig);
                        AddLog($"已加载项目: {project.Name}", "加载");
                    }
                    catch (Exception ex)
                    {
                        AddLog($"加载项目失败 {project.Name}: {ex.Message}", "错误");
                    }
                }

                if (_loadedProjects.Count == 0)
                {
                    throw new Exception("未成功加载任何项目配置");
                }

                // 保存变量和输入绑定的初始值，用于每次测试开始前重置
                SyncBindingVariablesFromProjectVariables();
                StoreInitialVariableValues();

                // 更新界面显示
                UpdateTestCaseDisplay(filePath);

                // 保存测试用例文件路径
                _currentTestCaseFilePath = filePath;

                // 清除当前测试项目显示，等待测试开始时动态添加
                _testProjects.Clear();
                OnPropertyChanged(nameof(TestProjects));

                // 断开之前所有的设备连接
                await DisconnectAllDevicesAsync();
                
                // 加载设备并建立通讯连接
                await ConnectDevicesAsync();

                // 设备连接成功后，根据当前的启动模式初始化资源
                UpdateStartupModeLogic();

                // 更新按钮状态
                UpdateButtonStates();

                AddLog($"用例文件加载成功: {_currentTestCase.Name}", "成功");
                AddLog($"包含 {_loadedProjects.Count} 个项目", "信息");

              
            }
            catch (Exception ex)
            {
                AddLog($"加载用例文件失败: {ex.Message}", "错误");
                MessageBox.Show($"加载用例文件失败: {ex.Message}", "错误", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                
                // 恢复到之前的状态
                _currentTestCase = originalTestCase;
                _loadedProjects.Clear();
                _loadedProjects.AddRange(originalLoadedProjects);
                // 恢复初始变量值快照
                SyncBindingVariablesFromProjectVariables();
                StoreInitialVariableValues();
                _testProjects.Clear();
                foreach (var project in originalTestProjects)
                {
                    _testProjects.Add(project);
                }
                deviceCommunications.Clear();
                foreach (var device in originalDeviceCommunications)
                {
                    deviceCommunications.Add(device.Key, device.Value);
                }
                UpdateTestCaseDisplay(originalFilePath);
                OnPropertyChanged(nameof(TestProjects));
                UpdateButtonStates();
            }
        }

        // 断开所有设备连接
        private async Task DisconnectAllDevicesAsync()
        {
            // 断开所有设备连接
            foreach (var device in deviceCommunications)
            {
                try
                {
                    AddLog($"正在断开设备连接: {device.Key}");
                    await device.Value.DisconnectAsync();
                    AddLog($"设备断开成功: {device.Key}", "成功");
                }
                catch (Exception ex)
                {
                    AddLog($"设备断开失败 {device.Key}: {ex.Message}", "错误");
                }
            }
            
            // 清除设备通讯实例
            deviceCommunications.Clear();
            _deviceEndpoints.Clear();
            AddLog("所有设备连接已断开", "信息");
        }

        // 加载设备并建立通讯连接
        private async Task ConnectDevicesAsync()
        {
            _deviceEndpoints.Clear();
            _deviceConnectionErrors.Clear();

            // 从设备文件夹加载所有设备
            string devicesFolderPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Devices");
            if (Directory.Exists(devicesFolderPath))
            {
                string[] deviceFiles = Directory.GetFiles(devicesFolderPath, "*.xml");
                foreach (string file in deviceFiles)
                {
                    ResourceManagement.Device? device = null;
                    try
                    {
                        device = XmlHelper.DeserializeFromFile<ResourceManagement.Device>(file);
                    }
                    catch (Exception ex)
                    {
                        string message = $"设备配置读取失败：{Path.GetFileName(file)} - {ex.Message}";
                        _deviceConnectionErrors.Add(message);
                        AddLog(message, "错误");
                        continue;
                    }

                    if (device == null || string.IsNullOrEmpty(device.Name) || !device.IsEnabled)
                        continue;

                    string endpoint = DescribeDeviceEndpoint(device);
                    AddLog($"正在连接设备: {device.Name}（{endpoint}）");

                    CommunicationManagement.ICommunication? communication = null;
                    try
                    {
                        communication = CommunicationManagement.CommunicationManager.CreateCommunication(
                            device.CommunicationType, device.Params, device.DeviceType);
                        bool connected = await communication.ConnectAsync(device.Params);

                        if (connected)
                        {
                            if (!deviceCommunications.ContainsKey(device.Name))
                                deviceCommunications.Add(device.Name, communication);
                            _deviceEndpoints[device.Name] = endpoint;
                            AddLog($"设备连接成功: {device.Name}（{endpoint}）", "成功");
                        }
                        else
                        {
                            string message = $"设备 {device.Name}（{endpoint}）连接失败：{communication.ConnectionStatus}";
                            _deviceConnectionErrors.Add(message);
                            AddLog(message, "错误");
                            try { await communication.DisconnectAsync(); } catch { }
                        }
                    }
                    catch (Exception ex)
                    {
                        string message = $"设备 {device.Name}（{endpoint}）连接异常：{ex.Message}";
                        _deviceConnectionErrors.Add(message);
                        AddLog(message, "错误");
                        if (communication != null)
                        {
                            try { await communication.DisconnectAsync(); } catch { }
                        }
                    }
                }
            }
            else
            {
                AddLog($"未找到设备配置目录: {devicesFolderPath}", "警告");
            }

            var missingRequired = GetRequiredDeviceNames()
                .Where(n => !deviceCommunications.ContainsKey(n))
                .ToList();
            if (missingRequired.Count > 0)
            {
                AddLog($"当前用例所需设备未连接/未配置：{string.Join("、", missingRequired)}", "警告");
            }

            var details = new List<string>();
            if (_deviceConnectionErrors.Count > 0)
            {
                details.Add("连接失败：\r\n" + string.Join("\r\n", _deviceConnectionErrors));
            }
            if (missingRequired.Count > 0)
            {
                details.Add("当前用例需要但未连接/未配置：\r\n"
                    + string.Join("\r\n", missingRequired.Select(n => $"• {n}")));
            }

            if (details.Count > 0)
            {
                AddLog($"设备未就绪：{string.Join("；", details).Replace("\r\n", " ")}", "错误");
                MessageBox.Show(
                    string.Join("\r\n\r\n", details)
                    + "\r\n\r\n请检查设备供电、通讯线、COM 口和 IP/端口配置；未配置的设备请到“资源管理”保存通讯参数后重新加载用例。",
                    _deviceConnectionErrors.Count > 0 ? "设备连接失败" : "设备未就绪",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }

            AddLog($"设备连接完成，成功 {deviceCommunications.Count} 个，失败 {_deviceConnectionErrors.Count} 个", "信息");
        }

        private static string DescribeDeviceEndpoint(ResourceManagement.Device device)
        {
            var p = device.Params;
            switch (device.CommunicationType)
            {
                case ResourceManagement.CommunicationType.Serial:
                    return $"{p.SerialPort} {p.BaudRate} {p.DataBits}{p.Parity}{p.StopBits}";
                case ResourceManagement.CommunicationType.Network:
                    return $"{p.IPAddress}:{p.Port}";
                case ResourceManagement.CommunicationType.CAN:
                    string fd = p.IsCanFd ? $"，CANFD 数据域 {p.CanFdDataBaudRate}" : string.Empty;
                    return $"{device.DeviceType} {p.CanChannel} 仲裁域 {p.CanBaudRate}{fd}";
                default:
                    return device.DeviceType.ToString();
            }
        }

        // 更新用例文件显示
        private void UpdateTestCaseDisplay(string? filePath)
        {
            if (TestCaseFileText != null)
            {
                if (filePath == "默认测试用例")
                {
                    TestCaseFileText.Text = "默认测试用例";
                    TestCaseFileText.Foreground = Brushes.Black;
                }
                else
                {
                    TestCaseFileText.Text = filePath != null ? Path.GetFileName(filePath) : "未选择用例文件";
                    TestCaseFileText.Foreground = filePath != null ? Brushes.Black : Brushes.Gray;
                }
            }

            if (CurrentTestCaseText != null)
            {
                CurrentTestCaseText.Text = _currentTestCase != null ? _currentTestCase.Name : "";
            }

            if (TestCaseProjectsText != null)
            {
                if (_currentTestCase != null && _loadedProjects.Count > 0)
                {
                    int totalSteps = _loadedProjects.Sum(p => p.Steps?.Count ?? 0);
                    TestCaseProjectsText.Text = $"{_loadedProjects.Count} 个项目，{totalSteps} 个步骤";
                }
                else
                {
                    TestCaseProjectsText.Text = "";
                }
            }

            UpdateTreeSummary();
            UpdateRunStatsVisuals();
        }

        // 修改统计按钮点击事件
        private void ModifyStatsButton_Click(object? sender, RoutedEventArgs? e)
        {
            try
            {
                if (_isEditMode)
                {
                    // 如果已经在编辑模式，则保存修改
                    SaveModifications();
                    return;
                }

                // 进入编辑模式
                EnterEditMode();

                AddLog("进入统计编辑模式", "系统");
            }
            catch (Exception ex)
            {
                AddLog($"进入编辑模式失败: {ex.Message}", "错误");
            }
        }

        // 进入编辑模式
        private void EnterEditMode()
        {
            _isEditMode = true;

            // 隐藏显示文本，显示编辑框
            if (TotalTestsBorder != null) TotalTestsBorder.Visibility = Visibility.Collapsed;
            if (TotalTestsEditBox != null)
            {
                TotalTestsEditBox.Visibility = Visibility.Visible;
                TotalTestsEditBox.Text = TotalTestCount.ToString();
                TotalTestsEditBox.SelectAll();
                TotalTestsEditBox.Focus();
            }

            if (TotalPassedBorder != null) TotalPassedBorder.Visibility = Visibility.Collapsed;
            if (TotalPassedEditBox != null)
            {
                TotalPassedEditBox.Visibility = Visibility.Visible;
                TotalPassedEditBox.Text = TotalPassedCount.ToString();
            }

            if (TotalFailedBorder != null) TotalFailedBorder.Visibility = Visibility.Collapsed;
            if (TotalFailedEditBox != null)
            {
                TotalFailedEditBox.Visibility = Visibility.Visible;
                TotalFailedEditBox.Text = TotalFailedCount.ToString();
            }

            // 更新按钮状态
            if (ModifyStatsButton != null)
            {
                ModifyStatsButton.Content = "保存";
                ModifyStatsButton.Style = (Style)FindResource("SuccessSmallButtonStyle");
            }

           
        }

        // 退出编辑模式
        private void ExitEditMode()
        {
            _isEditMode = false;

            // 显示文本，隐藏编辑框
            if (TotalTestsBorder != null) TotalTestsBorder.Visibility = Visibility.Visible;
            if (TotalTestsEditBox != null) TotalTestsEditBox.Visibility = Visibility.Collapsed;

            if (TotalPassedBorder != null) TotalPassedBorder.Visibility = Visibility.Visible;
            if (TotalPassedEditBox != null) TotalPassedEditBox.Visibility = Visibility.Collapsed;

            if (TotalFailedBorder != null) TotalFailedBorder.Visibility = Visibility.Visible;
            if (TotalFailedEditBox != null) TotalFailedEditBox.Visibility = Visibility.Collapsed;

            // 更新按钮状态
            if (ModifyStatsButton != null)
            {
                ModifyStatsButton.Content = "修改";
                ModifyStatsButton.Style = (Style)FindResource("SmallButtonStyle");
            }

          
        }

       

        // 保存修改的逻辑
        private void SaveModifications()
        {
            try
            {
                // 验证输入
                if (!int.TryParse(TotalTestsEditBox?.Text, out int newTotalCount) || newTotalCount < 0)
                {
                    MessageBox.Show("请输入有效的总测试数（非负整数）", "输入错误",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    if (TotalTestsEditBox != null)
                    {
                        TotalTestsEditBox.Focus();
                        TotalTestsEditBox.SelectAll();
                    }
                    return;
                }

                if (!int.TryParse(TotalPassedEditBox?.Text, out int newPassedCount) || newPassedCount < 0)
                {
                    MessageBox.Show("请输入有效的通过数（非负整数）", "输入错误",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    if (TotalPassedEditBox != null)
                    {
                        TotalPassedEditBox.Focus();
                        TotalPassedEditBox.SelectAll();
                    }
                    return;
                }

                if (!int.TryParse(TotalFailedEditBox?.Text, out int newFailedCount) || newFailedCount < 0)
                {
                    MessageBox.Show("请输入有效的失败数（非负整数）", "输入错误",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    if (TotalFailedEditBox != null)
                    {
                        TotalFailedEditBox.Focus();
                        TotalFailedEditBox.SelectAll();
                    }
                    return;
                }

                // 验证一致性：总测试数 = 通过数 + 失败数
                if (newTotalCount != newPassedCount + newFailedCount)
                {
                    var result = MessageBox.Show($"总测试数({newTotalCount})不等于通过数({newPassedCount}) + 失败数({newFailedCount})，是否自动调整总测试数？",
                        "数据不一致", MessageBoxButton.YesNo, MessageBoxImage.Question);

                    if (result == MessageBoxResult.Yes)
                    {
                        newTotalCount = newPassedCount + newFailedCount;
                        if (TotalTestsEditBox != null)
                            TotalTestsEditBox.Text = newTotalCount.ToString();
                    }
                    else
                    {
                        return;
                    }
                }

                // 确认修改
                var confirmResult = MessageBox.Show($"确认修改统计信息？\n总测试数: {newTotalCount}\n通过数: {newPassedCount}\n失败数: {newFailedCount}",
                    "确认修改", MessageBoxButton.YesNo, MessageBoxImage.Question);

                if (confirmResult == MessageBoxResult.Yes)
                {
                    // 更新统计（属性设置器会自动调用SaveStatistics）
                    TotalTestCount = newTotalCount;
                    TotalPassedCount = newPassedCount;
                    TotalFailedCount = newFailedCount;
                    // 退出编辑模式
                    ExitEditMode();

                    // 更新显示
                    UpdateStatisticsDisplay();

                    AddLog($"修改统计信息: 总测试数={newTotalCount}, 通过={newPassedCount}, 失败={newFailedCount}", "修改");

                    MessageBox.Show("统计信息已修改并保存", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                AddLog($"保存统计修改失败: {ex.Message}", "错误");
                MessageBox.Show($"保存失败: {ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // 添加键盘事件处理
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (_isEditMode)
            {
                // 在编辑模式下，Enter键保存，Esc键取消
                if (e.Key == Key.Enter)
                {
                    SaveModifications();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    ExitEditMode();
                    e.Handled = true;
                }
            }

            if (e.Key == Key.F1)
            {
                MessageBox.Show("测试界面快捷键:\n" +
                    "F1 - 显示帮助\n" +
                    "F5 - 刷新数据\n" +
                    "Ctrl+S - 模拟扫描\n" +
                    "Ctrl+R - 开始测试\n" +
                    "Ctrl+E - 停止测试\n" +
                    "Ctrl+M - 修改统计\n" +
                    "Esc - 关闭窗口",
                    "帮助", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else if (e.Key == Key.F5)
            {
                // 刷新显示
                ClearTestItems();
                AddLog("显示已刷新", "系统");
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                SimulateScanButton_Click(null, new RoutedEventArgs());
            }
            else if (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control)
            {
                StartTestButton_Click(null, new RoutedEventArgs());
            }
            else if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control)
            {
                StopTestButton_Click(null, new RoutedEventArgs());
            }
            else if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (ModifyStatsButton != null && ModifyStatsButton.IsEnabled && !_isEditMode)
                {
                    ModifyStatsButton_Click(null, new RoutedEventArgs());
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Escape)
            {
                if (_isEditMode)
                {
                    ExitEditMode();
                    e.Handled = true;
                }
                else
                {
                    WindowCloseButton_Click(null, new RoutedEventArgs());
                }
            }
        }

        protected override async void OnClosed(EventArgs e)
        {
            base.OnClosed(e);

            if (_testTimer != null) _testTimer.Stop();
            if (_clockTimer != null) _clockTimer.Stop();
            if (_durationTimer != null) _durationTimer.Stop();
            if (_autoSaveTimer != null) _autoSaveTimer.Stop();

            // 清理启动资源，包括关闭CAN盒和条码扫描枪
            CleanupStartupResources();

            if (deviceCommunications.Count > 0)
            {
                AddLog("正在关闭设备连接...", "信息");
                await DisconnectAllDevicesAsync();
            }

            SaveStatistics();

            // 生产人员直接进入测试界面，关闭测试界面即退出整个软件
            if (_isProductionMode && Application.Current != null)
            {
                Application.Current.Shutdown();
            }
        }

        /// <summary>
        /// 生成测试报告
        /// </summary>
        private async Task GenerateTestReport(List<TestStepResult> stepResults, 
            int passedSteps, int failedSteps, bool testPassed, TimeSpan totalDuration)
        {
            try
            {
                if (_currentTestCase == null)
                {
                    AddLog("无法生成测试报告：当前测试用例为空", "错误");
                    return;
                }
                
                // 生成详细测试报告
                string report = TestReportGenerator.GenerateDetailedReport(
                    _currentTestCase, stepResults, _currentBarcode, totalDuration, testPassed);

                // 保存报告到文件
                string reportDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestReports");
                if (!Directory.Exists(reportDir))
                {
                    Directory.CreateDirectory(reportDir);
                }

                string fileName = $"{_currentBarcode}_{DateTime.Now:yyyyMMdd_HHmmss}.txt";
                string filePath = Path.Combine(reportDir, fileName);
                
                await File.WriteAllTextAsync(filePath, report);
                
                // 记录报告生成
                await Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"测试报告已生成: {fileName}", "报告");
                });

                // 生成HTML报告
                string htmlReport = TestReportGenerator.GenerateHtmlReport(
                    _currentTestCase, stepResults, _currentBarcode, totalDuration, testPassed);
                
                string htmlFileName = $"{_currentBarcode}_{DateTime.Now:yyyyMMdd_HHmmss}.html";
                string htmlFilePath = Path.Combine(reportDir, htmlFileName);
                
                await File.WriteAllTextAsync(htmlFilePath, htmlReport);
                
                await Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"HTML测试报告已生成: {htmlFileName}", "报告");
                });

                // 生成Excel报告
                byte[] excelReport = TestReportGenerator.GenerateExcelReport(
                    _currentTestCase, stepResults, _currentBarcode, totalDuration, testPassed);
                
                string excelFileName = $"{_currentBarcode}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
                string excelFilePath = Path.Combine(reportDir, excelFileName);
                
                await File.WriteAllBytesAsync(excelFilePath, excelReport);
                
                await Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"Excel测试报告已生成: {excelFileName}", "报告");
                });

            }
            catch (Exception ex)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"生成测试报告失败: {ex.Message}", "错误");
                });
            }
        }

        /// <summary>
        /// 更新按钮状态
        /// </summary>
        private void UpdateButtonStates()
        {
            // 启用/禁用启动测试按钮
            if (StartTestButton != null)
            {
                // 启动按钮状态应取决于已加载的项目数量，而不是已执行的项目数量
                StartTestButton.IsEnabled = _currentTestCase != null && _loadedProjects.Count > 0;
            }
        }

        

       

        /// <summary>
        /// 更新变量值：当步骤产生输出时，通过此方法将最新值同步到项目变量及各步骤的输入绑定，
        /// 以便后续的"变量显示"步骤能读取到所绑定变量的当前值。
        /// </summary>
        private void UpdateVariableDisplay(TestVariable variable)
        {
            try
            {
                bool variableUpdated = FindAndUpdateProjectVariable(variable);

                if (!variableUpdated)
                {
                    AddLog($"未找到项目变量: {variable.Name}", "警告");
                }
            }
            catch (Exception ex)
            {
                AddLog($"更新变量值失败: {ex.Message}", "错误");
            }
        }

        /// <summary>
        /// 从"变量显示"步骤的输入绑定中获取绑定的变量名
        /// </summary>
        private string GetBoundVariableName(TestStepConfig step)
        {
            var binding = step.InputBindings?.FirstOrDefault(b =>
                string.Equals(b.Name, "Variable", StringComparison.OrdinalIgnoreCase));
            return binding?.SelectedVariable?.VariableName ?? string.Empty;
        }

        /// <summary>
        /// 同步更新 DisplayVariables 中对应变量的实测值、单位和判定状态；只显示项不标 PASS/FAIL
        /// </summary>
        private void SyncDisplayVariable(TestStepConfig step, bool isPass, bool isJudged)
        {
            string varName = GetBoundVariableName(step);
            if (string.IsNullOrWhiteSpace(varName)) return;

            foreach (var project in _testProjects)
            {
                var dv = project.DisplayVariables.FirstOrDefault(d =>
                    string.Equals(d.Name, varName, StringComparison.OrdinalIgnoreCase));
                if (dv != null)
                {
                    dv.ActualValue = step.ActualValue;
                    dv.Status = isJudged
                        ? (isPass ? TestStepStatus.Passed : TestStepStatus.Failed)
                        : TestStepStatus.Skipped;
                    break;
                }
            }
        }

        /// <summary>
        /// 查找并更新项目变量及步骤输入绑定中的变量值
        /// </summary>
        private bool FindAndUpdateProjectVariable(TestVariable variable)
        {
            bool variableFound = false;

            // 为每个项目更新变量值
            foreach (var projectConfig in _loadedProjects.OrderBy(p => p.Name))
            {
                // 检查项目中是否包含该变量（仅按变量名匹配，避免描述为空时误匹配）
                var existingVariable = projectConfig.Variables.FirstOrDefault(v =>
                    string.Equals(v.Name, variable.Name, StringComparison.OrdinalIgnoreCase));

                if (existingVariable != null)
                {
                    // 更新项目变量的值
                    existingVariable.Value = variable.Value;
                    existingVariable.ActualValue = variable.ActualValue;

                    // 同时更新该项目中所有步骤的输入绑定中引用的变量值（供"变量显示"步骤读取）
                    foreach (var step in projectConfig.Steps)
                    {
                        if (step.InputBindings != null)
                        {
                            foreach (var inputBinding in step.InputBindings)
                            {
                                if (inputBinding.IsBound && inputBinding.SelectedVariable != null &&
                                    string.Equals(inputBinding.SelectedVariable.VariableName, variable.Name, StringComparison.OrdinalIgnoreCase))
                                {
                                    // 更新输入绑定中变量的值
                                    inputBinding.SelectedVariable.Value = variable.Value;
                                }
                            }
                        }
                    }

                    variableFound = true;
                }
            }

            return variableFound;
        }
        
        
        
        
        /// <summary>
        /// 刷新UI和状态
        /// </summary>
        private void RefreshUIAndStatus(TestProjectViewModel project)
        {
            // 显式刷新TreeView控件，确保UI实时更新
            TestStepsTreeView.Items.Refresh();

            // 刷新项目状态
            project.OverallStatus = CalculateProjectStatus(project);

            // 更新所有项目状态
            _testProjects.UpdateAllStatus();
        }

        /// <summary>
        /// 计算项目状态
        /// </summary>
        private TestStepStatus CalculateProjectStatus(TestProjectViewModel project)
        {
            if (project.Steps.Count == 0)
                return TestStepStatus.Pending;
            if (project.Steps.Any(s => s.Status == TestStepStatus.Failed))
                return TestStepStatus.Failed;
            if (project.Steps.All(s => s.Status == TestStepStatus.Passed || s.Status == TestStepStatus.Skipped))
                return project.Steps.Any(s => s.Status == TestStepStatus.Passed)
                    ? TestStepStatus.Passed
                    : TestStepStatus.Skipped;
            return TestStepStatus.Pending;
        }


        /// <summary>
        /// 更新启动模式逻辑
        /// </summary>
        private void UpdateStartupModeLogic()
        {
            // 清理之前的资源
            CleanupStartupResources();

            switch (_testSettings.StartMode)
            {
                case StartMode.Barcode:
                    // 初始化条码启动逻辑
                    InitializeBarcodeStartup();
                    break;
                case StartMode.Tooling:
                    // 初始化工装启动逻辑
                    InitializeToolingStartup();
                    break;
                case StartMode.Software:
                default:
                    // 软件启动，不需要额外逻辑
                    break;
            }
            
            AddLog($"启动模式已更新为: {_testSettings.StartMode}", "设置");
            UpdateStartModeHint();
            UpdateToolingStatusVisuals();
            UpdateBarcodeVisuals();
        }

        /// <summary>
        /// 清理启动资源
        /// </summary>
        private void CleanupStartupResources()
        {
            // 停止条码检查定时器
            if (_barcodeCheckTimer != null)
            {
                _barcodeCheckTimer.Stop();
                _barcodeCheckTimer = null;
            }
            
            // 关闭条码扫描枪
            if (_barcodeScanner != null)
            {
                try
                {
                    _barcodeScanner.Close();
                }
                catch (Exception ex)
                {
                    AddLog($"关闭条码扫描枪失败: {ex.Message}", "错误");
                }
                finally
                {
                    _barcodeScanner = null;
                }
            }
            
            // 关闭治具卡串口
            if (_jigSerialPort != null)
            {
                try
                {
                    if (_jigSerialPort.IsOpen)
                    {
                        _jigSerialPort.Close();
                    }
                }
                catch (Exception ex)
                {
                    AddLog($"关闭治具卡串口失败: {ex.Message}", "错误");
                }
                finally
                {
                    _jigSerialPort = null;
                    _isJigPortConnected = false;
                }
            }
            
            // 停止工装状态读取线程
            _isToolingThreadRunning = false;
            if (_toolingStatusThread != null && _toolingStatusThread.IsAlive)
            {
                _toolingStatusThread.Join(1000); // 等待线程终止，最多1秒
                _toolingStatusThread = null;
            }
            
            // 重置工装CAN通信引用（保留兼容旧版本）
            _toolingCanCommunication = null;
        }

        /// <summary>
        /// 初始化条码启动逻辑
        /// </summary>
        private void InitializeBarcodeStartup()
        {
            // 初始化条码缓冲区
            _barcodeBuffer = string.Empty;
            
            // 添加键盘事件处理
            this.PreviewKeyDown += TestInterfaceWindow_PreviewKeyDown;
            
            AddLog("条码启动模式已启用，等待扫描条码...", "设置");
        }

        // 工装状态读取线程标志
        private bool _isToolingThreadRunning = false;
        private System.Threading.Thread? _toolingStatusThread;
        
        // 工装状态枚举
        private enum ToolingState
        {
            Idle,               // 空闲状态
            WaitForBarcode,     // 等待扫码（两个按钮已按下，等待扫码枪返回）
            PressingDown,       // 正在下压（已发送下压指令，等待到位）
            PressedDown,        // 下压到位（到位检测触发，亮灯并启动测试）
            Testing,            // 正在测试
            PressingUp          // 正在抬起
        }
        
        // 当前工装状态
        private ToolingState _currentToolingState = ToolingState.Idle;

        // 当前测试结果弹窗引用
        private TestResultDialog _currentResultDialog;
        
        // 上次发送指令的时间
        private DateTime _lastCommandTime = DateTime.MinValue;
        
        // 指令间隔时间（毫秒），防止频繁发送指令
        private const int CommandIntervalMs = 1000;
        
        // 全局工装状态变量
        private bool _isButton1Pressed = false; // 按钮1是否按下
        private bool _isButton2Pressed = false; // 按钮2是否按下
        private bool _isPressDownComplete = false; // 下压是否到位
        private bool _isEmergencyStop = false; // 急停状态
        private bool _isStatusUpdated = false; // 状态是否已更新
        private bool _isToolingTestFlowEnabled = true; // 是否启用工装测试流程
        private bool _isScanTriggered = false; // 扫码触发标志，防止重复触发
        private DateTime _scanStartTime = DateTime.MinValue; // 扫码开始时间
        private const int ScanTimeoutMs = 5000; // 扫码超时时间（毫秒）
        
        /// <summary>
        /// 初始化工装启动逻辑
        /// </summary>
        private void InitializeToolingStartup()
        {
            try
            {
                // 初始化条码扫描枪（使用ToolingPort配置）
                if (!string.IsNullOrEmpty(_testSettings.ToolingPort))
                {
                    _barcodeScanner = new BarCodeScanningGun(_testSettings.ToolingPort, _testSettings.ToolingBaudRate);
                    
                    _barcodeScanner.Received += (data) =>
                    {
                        try
                        {
                            string barcode = System.Text.Encoding.Default.GetString(data.ToArray());
                            
                            if (!string.IsNullOrEmpty(barcode))
                            {
                                Dispatcher.InvokeAsync(() =>
                                {
                                    if (_currentToolingState == ToolingState.Idle ||
                                        _currentToolingState == ToolingState.WaitForBarcode)
                                    {
                                        if (BarcodeText != null)
                                        {
                                            BarcodeText.Text = barcode;
                                        }
                                        AddLog($"扫描到条码: {barcode}", "条码");
                                    }
                                    else
                                    {
                                        AddLog($"工装忙，忽略条码扫描: {barcode}", "条码");
                                    }
                                });
                            }
                        }
                        catch (Exception ex)
                        {
                            Dispatcher.InvokeAsync(() =>
                            {
                                AddLog($"处理条码数据失败: {ex.Message}", "错误");
                            });
                        }
                    };
                    
                    AddLog($"条码扫描枪 {_testSettings.ToolingPort} 已初始化", "设置");
                }
                
                // 初始化治具卡串口（使用ToolingJigPort配置）
                if (!string.IsNullOrEmpty(_testSettings.ToolingJigPort))
                {
                    _jigSerialPort = new System.IO.Ports.SerialPort();
                    _jigSerialPort.PortName = _testSettings.ToolingJigPort;
                    _jigSerialPort.BaudRate = _testSettings.ToolingJigBaudRate;
                    _jigSerialPort.DataBits = 8;
                    _jigSerialPort.Parity = System.IO.Ports.Parity.None;
                    _jigSerialPort.StopBits = System.IO.Ports.StopBits.One;
                    _jigSerialPort.ReadTimeout = 1000;
                    _jigSerialPort.WriteTimeout = 1000;
                    
                    try
                    {
                        _jigSerialPort.Open();
                        _isJigPortConnected = true;
                        AddLog($"治具卡串口 {_testSettings.ToolingJigPort} 已连接", "设置");
                        
                        // 启动工装状态读取线程
                        _isToolingThreadRunning = true;
                        _toolingStatusThread = new System.Threading.Thread(ToolingStatusReadingThread);
                        _toolingStatusThread.IsBackground = true;
                        _toolingStatusThread.Start();
                    }
                    catch (Exception ex)
                    {
                        string message = $"治具卡串口连接失败：{_testSettings.ToolingJigPort}（{_testSettings.ToolingJigBaudRate}）\r\n{ex.Message}";
                        AddLog(message, "错误");
                        MessageBox.Show(message + "\r\n\r\n请检查治具卡供电、USB 转串口和端口是否被占用。",
                            "治具卡连接失败", MessageBoxButton.OK, MessageBoxImage.Error);
                        _jigSerialPort = null;
                        _isJigPortConnected = false;
                    }
                }
                else
                {
                    AddLog("工装启动模式已启用，但未配置治具卡串口", "警告");
                }
                
            }
            catch (Exception ex)
            {
                AddLog($"初始化工装启动失败: {ex.Message}", "错误");
            }
            UpdateToolingStatusVisuals();
        }
        
        /// <summary>
        /// 工装状态读取线程
        /// 使用治具卡串口接收1101地址帧并解析状态
        /// </summary>
        private void ToolingStatusReadingThread()
        {
            while (_isToolingThreadRunning)
            {
                try
                {
                    if (_jigSerialPort == null || !_jigSerialPort.IsOpen)
                    {
                        System.Threading.Thread.Sleep(1000);
                        continue;
                    }
                    
                    try
                    {
                        // 持续读取治具卡回传数据
                        byte[] response = ReadJigSerialData();
                        if (response != null && response.Length > 0)
                        {
                            // 解析1101地址帧
                            ParseJigStatusFrame(response);
                        }
                    }
                    catch (TimeoutException)
                    {
                        // 超时是正常的，继续循环
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            AddLog($"状态读取失败: {ex.Message}", "错误");
                        });
                    }
                    
                    // 执行工装测试流程
                    if (_isToolingTestFlowEnabled)
                    {
                        ExecuteToolingTestFlow();
                    }
                    
                    System.Threading.Thread.Sleep(50);
                }
                catch (Exception ex)
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        AddLog($"工装状态读取失败: {ex.Message}", "错误");
                    });
                    System.Threading.Thread.Sleep(1000);
                }
            }
        }
        
        /// <summary>
        /// 读取治具卡串口数据
        /// </summary>
        private byte[]? ReadJigSerialData()
        {
            if (_jigSerialPort == null || !_jigSerialPort.IsOpen)
                return null;
            
            try
            {
                int bytesAvailable = _jigSerialPort.BytesToRead;
                if (bytesAvailable == 0)
                    return null;
                
                byte[] buffer = new byte[bytesAvailable];
                int bytesRead = _jigSerialPort.Read(buffer, 0, bytesAvailable);
                
                if (bytesRead > 0)
                {
                    byte[] result = new byte[bytesRead];
                    Array.Copy(buffer, result, bytesRead);
                    return result;
                }
            }
            catch (TimeoutException)
            {
                // 超时正常
            }
            catch (Exception)
            {
                // 其他异常忽略
            }
            
            return null;
        }
        
        /// <summary>
        /// 解析治具卡1101地址帧
        /// 上报帧格式: AA 55 11 01 起始地址 00 03 数量 00 00 I/O bit 11 22 NTC1 33 44 NTC3 55 66 CRC
        /// </summary>
        private void ParseJigStatusFrame(byte[] data)
        {
            try
            {
                if (data.Length < 18)
                    return;
                
                // 验证帧头 AA 55
                if (data[0] != 0xAA || data[1] != 0x55)
                    return;
                
                // 验证帧ID 11 01（Modbus读多个寄存器响应）
                if (data[2] != 0x11 || data[3] != 0x01)
                    return;
                
                // 起始地址
               
                    // I/O状态地址
                ParseIOStatusFrame(data);
               
                    // 温度数据地址
                ParseTemperatureFrame(data);
                
            }
            catch (Exception ex)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"解析治具卡帧失败: {ex.Message}", "错误");
                });
            }
        }
        
        /// <summary>
        /// 解析I/O状态帧
        /// I/O bit按位展开: 无效、无效、DH2、DH1、DL4、DL3、DL2、DL1、DIH2、DIH1、DI6、DI5、DI4、DI3、DI2、DI1
        /// </summary>
        private void ParseIOStatusFrame(byte[] data)
        {
            try
            {
                if (data.Length < 12)
                    return;
                
                // I/O bit数据在第7,8字节（索引67）
                byte ioBitLow = data[6];   // 低字节: DL1-DL4, DH1-DH2, 无效, 无效
                byte ioBitHigh = data[7];  // 高字节: DI1-DI6, DIH1-DIH2
                
                // 低字节位展开 (ioBitLow):
                // bit0: DL1 (低边输出1)
                // bit1: DL2 (低边输出2)
                // bit2: DL3 (低边输出3)
                // bit3: DL4 (低边输出4)
                // bit4: DH1 (高边输出1)
                // bit5: DH2 (高边输出2)
                // bit6: 无效
                // bit7: 无效
                
                // 高字节位展开 (ioBitHigh):
                // bit0: DI1 (低边输入1 - 启动按键1检测)
                // bit1: DI2 (低边输入2 - 启动按键2检测)
                // bit2: DI3 (低边输入3 - 到位检测)
                // bit3: DI4 (低边输入4 - 启动按键1)
                // bit4: DI5 (低边输入5 - 预留)
                // bit5: DI6 (低边输入6 - 预留)
                // bit6: DIH1 (高边输入1 - 急停开关检测)
                // bit7: DIH2 (高边输入2 - 治具下压到位检测)
                
                bool di1 = (ioBitHigh & 0x01) != 0; // DI1: 启动按键1检测
                bool di2 = (ioBitHigh & 0x02) != 0; // DI2: 启动按键2检测
                bool di3 = (ioBitHigh & 0x04) != 0; // DI3: 到位检测
                bool dih1 = (ioBitHigh & 0x80) != 0; // DIH1: 急停开关检测
                bool previousEmergency = _isEmergencyStop;
               
                
                _isButton1Pressed = di1;           // 启动按键1按下
                _isButton2Pressed = di2;           // 启动按键2按下
                _isPressDownComplete = di3;        // 治具下压到位
                _isEmergencyStop = dih1;           // 急停开关状态（低电平表示急停）
                
                _isStatusUpdated = true;
                UpdateToolingStatusVisuals();
                
                if (_isEmergencyStop && !previousEmergency)
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        AddLog("检测到急停信号，停止测试并抬升治具", "错误");
                        if (StatusMessageText != null)
                            StatusMessageText.Text = "急停已触发，测试停止、治具抬起";
                        _currentToolingState = ToolingState.Idle;
                        StopTesting();
                    });
                }
                else if (!_isEmergencyStop && previousEmergency)
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        AddLog("急停已恢复，需重新按按钮1+2 开始下一轮", "工装");
                        if (StatusMessageText != null)
                            StatusMessageText.Text = "急停已恢复，等待重新触发";
                    });
                }
            }
            catch (Exception ex)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"解析I/O状态帧失败: {ex.Message}", "错误");
                });
            }
        }
        
        /// <summary>
        /// 解析温度数据帧
        /// </summary>
        private void ParseTemperatureFrame(byte[] data)
        {
            try
            {
                if (data.Length < 18)
                    return;
                
                // NTC1温度数据在第9-12字节（索引8-11）
                float ntc1 = BitConverter.ToSingle(data, 8);
                
                // NTC3温度数据在第13-16字节（索引12-15）
                float ntc3 = BitConverter.ToSingle(data, 12);
                
                
            }
            catch (Exception ex)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"解析温度帧失败: {ex.Message}", "错误");
                });
            }
        }
        
        /// <summary>
        /// 更新全局状态变量（保留兼容旧版本）
        /// </summary>
        private void UpdateGlobalStatus(string response)
        {
            // 旧版本CAN通信已不再使用，此方法保留兼容
        }
        
        /// <summary>
        /// 执行工装测试流程
        /// 使用状态机管理不同状态，避免重复发送下压和抬起指令
        /// 流程: Idle → WaitForBarcode → PressingDown → Testing → PressingUp → Idle
        /// </summary>
        private void ExecuteToolingTestFlow()
        {
            try
            {
                switch (_currentToolingState)
                {
                    case ToolingState.Idle:
                        // 空闲状态: 检测按钮1和按钮2是否同时按下
                        if (_isButton1Pressed && _isButton2Pressed)
                        {
                            if (!_isScanTriggered)
                            {
                                _isScanTriggered = true;
                                _scanStartTime = DateTime.Now;
                                Dispatcher.InvokeAsync(() =>
                                {
                                    AddLog("检测到按钮1和按钮2同时按下，触发扫码枪扫描条码", "工装");
                                    _barcodeScanner?.TriggerRead();
                                });
                                _currentToolingState = ToolingState.WaitForBarcode;
                            }
                        }
                        else
                        {
                            // 按钮未同时按下，重置扫码触发标志
                            _isScanTriggered = false;
                        }
                        break;

                    case ToolingState.WaitForBarcode:
                        // 等待扫码阶段: 检测扫码结果和按钮状态
                        bool bothButtonsReleased = !_isButton1Pressed || !_isButton2Pressed;
                        if (bothButtonsReleased)
                        {
                            // 扫码期间任何按钮松开: 发送上抬指令确保工装安全，回到空闲
                            Dispatcher.InvokeAsync(() =>
                            {
                                AddLog("扫码期间按钮松开，发送工装抬起指令并回到空闲", "工装");
                            });
                            SendPressUpCommand();
                            SendLedOffCommand();
                            _isScanTriggered = false;
                            _currentToolingState = ToolingState.Idle;
                            break;
                        }

                        // 检查扫码是否成功
                        bool hasBarcode = false;
                        Dispatcher.Invoke(() =>
                        {
                            hasBarcode = BarcodeText != null && !string.IsNullOrEmpty(BarcodeText.Text);
                        });

                        if (hasBarcode)
                        {
                            // 扫码成功: 发送治具下压指令
                            Dispatcher.InvokeAsync(() =>
                            {
                                AddLog($"扫码成功，发送治具下压指令", "工装");
                            });
                            SendPressDownCommand();
                            _currentToolingState = ToolingState.PressingDown;
                            break;
                        }

                        // 扫码超时: 回到空闲状态等待重新触发
                        if ((DateTime.Now - _scanStartTime).TotalMilliseconds > ScanTimeoutMs)
                        {
                            Dispatcher.InvokeAsync(() =>
                            {
                                AddLog("扫码超时，回到空闲状态", "工装");
                            });
                            _isScanTriggered = false;
                            _currentToolingState = ToolingState.Idle;
                        }
                        break;

                    case ToolingState.PressingDown:
                        // 下压阶段: 检测到位状态或按钮松开
                        if (_isPressDownComplete)
                        {
                            // 检测到到位: 亮起按钮1和按钮2指示灯，然后开始测试
                            Dispatcher.InvokeAsync(() =>
                            {
                                AddLog("工装下压到位，亮起指示灯并启动测试", "工装");
                            });
                            SendLedOnCommand();
                            Dispatcher.InvokeAsync(() =>
                            {
                                StartTestFromTooling();
                            });
                            _currentToolingState = ToolingState.Testing;
                        }
                        else if (!_isButton1Pressed || !_isButton2Pressed)
                        {
                            // 到位前按钮松开任意一个: 发送上抬指令
                            Dispatcher.InvokeAsync(() =>
                            {
                                AddLog("下压期间按钮松开，发送工装抬起指令", "工装");
                            });
                            SendPressUpCommand();
                            SendLedOffCommand();
                            _currentToolingState = ToolingState.PressingUp;
                        }
                        break;

                    case ToolingState.PressedDown:
                        // 保留状态: 已到位并亮灯，实际测试在Testing阶段进行
                        if (!_isButton1Pressed || !_isButton2Pressed)
                        {
                            SendPressUpCommand();
                            SendLedOffCommand();
                            _currentToolingState = ToolingState.PressingUp;
                        }
                        break;

                    case ToolingState.Testing:
                        // 测试状态: 等待测试完成
                        if (!_isTesting)
                        {
                            Dispatcher.InvokeAsync(() =>
                            {
                                AddLog("测试完成，发送工装抬起指令", "工装");
                            });
                            SendPressUpCommand();
                            _currentToolingState = ToolingState.PressingUp;
                        }
                        break;

                    case ToolingState.PressingUp:
                        // 抬起状态: 等待抬起完成后熄灭指示灯回到空闲
                        TimeSpan timeSincePressUp = DateTime.Now - _lastCommandTime;
                        if (timeSincePressUp.TotalMilliseconds >= 500)
                        {
                            SendLedOffCommand();
                            _isScanTriggered = false;
                            _currentToolingState = ToolingState.Idle;
                            Dispatcher.InvokeAsync(() =>
                            {
                                AddLog("工装已抬起，回到空闲状态", "工装");
                            });
                        }
                        break;
                }

                UpdateToolingStatusVisuals();
            }
            catch (Exception ex)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"执行工装测试流程失败: {ex.Message}", "错误");
                    // 发生异常时重置状态，确保安全
                    SendPressUpCommand();
                    SendLedOffCommand();
                    _isScanTriggered = false;
                    _currentToolingState = ToolingState.Idle;
                    UpdateToolingStatusVisuals();
                });
            }
        }
        
        
        
        
        
        /// <summary>
        /// 发送下压指令
        /// </summary>
        private void SendPressDownCommand()
        {
            try
            {
                
                
                // 标准Modbus RTU协议：从站地址+功能码+寄存器地址+寄存器值
                // 从站地址: 0x01
                // 功能码: 0x05（写单个线圈）
                // 寄存器地址: 0x0108（大端序）
                // 下压值: 0xFF00（设置DL1=1）
                byte[] pressDownData = { 0x01, 0x05, 0x01, 0x08, 0xff, 0x00 };
                SendJigCommand(pressDownData);
                
                _lastCommandTime = DateTime.Now;
                
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog("已发送工装下压指令", "工装");
                });
            }
            catch (Exception ex)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"发送工装下压指令失败: {ex.Message}", "错误");
                });
            }
        }
        
        /// <summary>
        /// 发送抬起指令
        /// </summary>
        private void SendPressUpCommand()
        {
            try
            {
                if (_jigSerialPort == null || !_jigSerialPort.IsOpen)
                    return;
                
               

                // 标准Modbus RTU协议：从站地址+功能码+寄存器地址+寄存器值
                // 从站地址: 0x01
                // 功能码: 0x05（写单个线圈）
                // 寄存器地址: 0x0108（大端序）
                byte[] pressUpData = { 0x01, 0x05, 0x01, 0x08, 0x00, 0x00 };
                SendJigCommand(pressUpData);
                
                _lastCommandTime = DateTime.Now;
                
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog("已发送工装抬起指令", "工装");
                });
            }
            catch (Exception ex)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"发送工装抬起指令失败: {ex.Message}", "错误");
                    _currentToolingState = ToolingState.Idle;
                });
            }
        }
        
        /// <summary>
        /// 点亮按钮1和按钮2的指示灯
        /// 按钮1指示灯: 01 05 01 07 FF 00
        /// 按钮2指示灯: 01 05 01 10 FF 00
        /// </summary>
        private void SendLedOnCommand()
        {
            try
            {
                // 按钮1指示灯 - 线圈地址0x0107, 置位
                byte[] led1On = { 0x01, 0x05, 0x01, 0x07, 0xFF, 0x00 };
                SendJigCommand(led1On);

                // 按钮2指示灯 - 线圈地址0x0110, 置位
                byte[] led2On = { 0x01, 0x05, 0x01, 0x10, 0xFF, 0x00 };
                SendJigCommand(led2On);

                Dispatcher.InvokeAsync(() =>
                {
                    AddLog("已点亮按钮1和按钮2指示灯", "工装");
                });
            }
            catch (Exception ex)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"发送指示灯点亮指令失败: {ex.Message}", "错误");
                });
            }
        }

        /// <summary>
        /// 熄灭按钮1和按钮2的指示灯
        /// </summary>
        private void SendLedOffCommand()
        {
            try
            {
                // 按钮1指示灯 - 线圈地址0x0107, 复位
                byte[] led1Off = { 0x01, 0x05, 0x01, 0x07, 0x00, 0x00 };
                SendJigCommand(led1Off);

                // 按钮2指示灯 - 线圈地址0x0110, 复位
                byte[] led2Off = { 0x01, 0x05, 0x01, 0x10, 0x00, 0x00 };
                SendJigCommand(led2Off);

                Dispatcher.InvokeAsync(() =>
                {
                    AddLog("已熄灭按钮指示灯", "工装");
                });
            }
            catch (Exception ex)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    AddLog($"发送指示灯熄灭指令失败: {ex.Message}", "错误");
                });
            }
        }
        
        /// <summary>
        /// 发送治具卡指令（标准Modbus RTU协议）
        /// </summary>
        private void SendJigCommand(byte[] data)
        {
            Thread.Sleep(100);
            if (_jigSerialPort == null || !_jigSerialPort.IsOpen)
                return;
            
            try
            {
                byte[] crc = CalculateCRC16(data);
                byte[] frame = new byte[data.Length + 2];
                Array.Copy(data, frame, data.Length);
                Array.Copy(crc, 0, frame, data.Length, 2);
                
                _jigSerialPort.Write(frame, 0, frame.Length);
            }
            catch (Exception ex)
            {
                throw new Exception($"串口发送失败: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 计算Modbus CRC16校验
        /// </summary>
        private byte[] CalculateCRC16(byte[] data)
        {
            ushort crc = 0xFFFF;
            
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 0x0001) != 0)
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
            
            byte[] result = new byte[2];
            result[0] = (byte)(crc & 0xFF);
            result[1] = (byte)((crc >> 8) & 0xFF);
            
            return result;
        }
        
        /// <summary>
        /// 检查条码并自动启动测试
        /// </summary>
        private void CheckBarcodeAndStartTest(string barcode)
        {
            if (_testSettings.StartMode != StartMode.Barcode)
                return;
                
            if (string.IsNullOrEmpty(barcode))
                return;
                
            if (barcode.Length == _testSettings.BarcodeLength)
            {
                _currentBarcode = barcode;
                if (BarcodeText != null && BarcodeText.Text != barcode)
                {
                    BarcodeText.Text = barcode;
                }
                AddLog($"有效条码: {barcode}，自动启动测试", "条码");
                
                // 发送条码命令到工装
                SendBarcodeCommandToTooling(barcode);
                
                // 启动测试
                StartTestButton_Click(null, new RoutedEventArgs());
            }
        }
        
        /// <summary>
        /// 发送条码命令到工装
        /// </summary>
        private void SendBarcodeCommandToTooling(string barcode)
        {
            try
            {
                // 条码扫描枪现在用于接收条码，不需要向其发送命令
                // 这里可以添加向工装发送条码的逻辑
                
                // 读取工装状态（通过CAN） - 现在由全局状态读取线程处理
                // ReadToolingStatus();
            }
            catch (Exception ex)
            {
                AddLog($"发送条码命令失败: {ex.Message}", "错误");
            }
        }
        
     

        /// <summary>
        /// 条码扫描键盘事件处理
        /// </summary>
        private void TestInterfaceWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_testSettings.StartMode != StartMode.Barcode)
                return;
            
            // 检查焦点是否在条码输入框上，如果是则不处理键盘事件，允许手动输入
            if (FocusManager.GetFocusedElement(this) == BarcodeText)
                return;
            
            // 处理条码扫描
            if (e.Key == Key.Enter)
            {
                // 条码扫描完成
                if (!string.IsNullOrEmpty(_barcodeBuffer))
                {
                    // 检查条码长度
                    if (_barcodeBuffer.Length == _testSettings.BarcodeLength)
                    {
                        // 条码长度匹配，启动测试
                        CheckBarcodeAndStartTest(_barcodeBuffer);
                    }
                    else
                    {
                        AddLog($"扫描到条码: {_barcodeBuffer}，长度不匹配（期望 {_testSettings.BarcodeLength}，实际 {_barcodeBuffer.Length}）", "警告");
                    }
                    
                    // 清空条码缓冲区
                    _barcodeBuffer = string.Empty;
                }
                e.Handled = true;
            }
            else if (e.Key >= Key.D0 && e.Key <= Key.D9 || e.Key >= Key.A && e.Key <= Key.Z || e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9)
            {
                // 添加字符到条码缓冲区
                string keyChar = new KeyConverter().ConvertToString(e.Key);
                if (!string.IsNullOrEmpty(keyChar))
                {
                    if (keyChar.StartsWith("NumPad"))
                        keyChar = keyChar.Substring(6);
                    _barcodeBuffer += keyChar;
                }
                e.Handled = true;
            }
        }

        /// <summary>
        /// 条码文本变化事件处理
        /// </summary>
        private void BarcodeText_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateBarcodeVisuals();
            if (BarcodeText != null && !string.IsNullOrEmpty(BarcodeText.Text))
            {
                CheckBarcodeAndStartTest(BarcodeText.Text);
            }
        }



        public event PropertyChangedEventHandler? PropertyChanged = delegate { };

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}