using System;
using System.Collections.Generic;
using System.ComponentModel;
using SIAT.ResourceManagement;

namespace SIAT
{
    /// <summary>
    /// 测试用例步骤项（项目 _Steps.xml 的内存模型：步骤 + 设备名 + 输入/输出绑定）
    /// </summary>
    [Serializable]
    public class TestCaseStepItem : INotifyPropertyChanged
    {
        private int _index;
        private Step _step = new Step();
        private string _deviceName = string.Empty;
        private List<InputBindingItem> _inputBindings;
        private List<OutputBindingItem> _outputBindings;

        public TestCaseStepItem()
        {
            _inputBindings = new List<InputBindingItem>();
            _outputBindings = new List<OutputBindingItem>();
        }

        public int Index
        {
            get { return _index; }
            set { _index = value; OnPropertyChanged(nameof(Index)); }
        }

        public Step Step
        {
            get { return _step; }
            set { _step = value; OnPropertyChanged(nameof(Step)); }
        }

        public string DeviceName
        {
            get { return _deviceName; }
            set { _deviceName = value; OnPropertyChanged(nameof(DeviceName)); }
        }

        public List<InputBindingItem> InputBindings
        {
            get { return _inputBindings; }
            set { _inputBindings = value; OnPropertyChanged(nameof(InputBindings)); }
        }

        public List<OutputBindingItem> OutputBindings
        {
            get { return _outputBindings; }
            set { _outputBindings = value; OnPropertyChanged(nameof(OutputBindings)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
