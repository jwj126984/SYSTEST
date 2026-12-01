using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace SIAT.TSET
{
    /// <summary>
    /// 独立运行日志窗口：数据直接绑定主界面的日志集合，筛选不会丢历史。
    /// </summary>
    public partial class TestLogWindow : Window
    {
        private readonly ObservableCollection<LogEntry> _source;
        private readonly ListCollectionView _view;
        private readonly Action _saveAction;

        public TestLogWindow(ObservableCollection<LogEntry> source, Action saveAction)
        {
            InitializeComponent();
            _source = source ?? new ObservableCollection<LogEntry>();
            _saveAction = saveAction;

            _view = new ListCollectionView(_source);
            _view.Filter = Match;
            LogList.ItemsSource = _view;

            _source.CollectionChanged += Source_CollectionChanged;
            UpdateCount();
            Dispatcher.BeginInvoke(new Action(ScrollToEnd), DispatcherPriority.Loaded);
        }

        private void Source_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            UpdateCount();
            if (AutoScrollCheck?.IsChecked == true)
                Dispatcher.BeginInvoke(new Action(ScrollToEnd), DispatcherPriority.Background);
        }

        private bool Match(object item)
        {
            if (item is not LogEntry entry) return false;

            string level = (LevelFilter?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "全部";
            if (level != "全部" && entry.CategoryText != level && entry.Category != MapCategory(level))
                return false;

            string keyword = SearchBox?.Text?.Trim() ?? string.Empty;
            if (keyword.Length == 0) return true;

            return entry.Message.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || entry.Level.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || entry.TimeText.Contains(keyword, StringComparison.OrdinalIgnoreCase);
        }

        private static string MapCategory(string text)
        {
            return text switch
            {
                "错误" => "error",
                "警告" => "warning",
                "成功" => "success",
                "治具" => "fixture",
                "步骤" => "step",
                _ => "info"
            };
        }

        private void FilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_view == null) return;
            _view.Refresh();
            UpdateCount();
            if (AutoScrollCheck?.IsChecked == true)
                ScrollToEnd();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_view == null) return;
            _view.Refresh();
            UpdateCount();
            if (AutoScrollCheck?.IsChecked == true)
                ScrollToEnd();
        }

        private void UpdateCount()
        {
            int visible = _view?.Cast<object>().Count() ?? 0;
            if (CountText != null) CountText.Text = $"{_source.Count} 条";
            if (ViewStatusText != null) ViewStatusText.Text = $"显示 {visible} / 共 {_source.Count} 条";
        }

        private void ScrollToEnd()
        {
            if (_view == null || _view.Count == 0) return;
            try
            {
                LogList.ScrollIntoView(_view.GetItemAt(_view.Count - 1));
            }
            catch
            {
                // 滚动失败不影响日志查看
            }
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            var text = string.Join(Environment.NewLine, _view.Cast<LogEntry>().Select(x => x.ToFileLine()));
            if (string.IsNullOrEmpty(text))
            {
                MessageBox.Show("当前视图没有可复制的日志。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Clipboard.SetText(text);
            if (ViewStatusText != null)
                ViewStatusText.Text = $"已复制 {_view.Count} 条日志到剪贴板";
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (_saveAction == null)
            {
                MessageBox.Show("当前没有可用的日志保存入口。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _saveAction();
        }

        protected override void OnClosed(EventArgs e)
        {
            _source.CollectionChanged -= Source_CollectionChanged;
            base.OnClosed(e);
        }
    }
}
