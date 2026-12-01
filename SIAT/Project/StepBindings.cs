using System;
using System.ComponentModel;

namespace SIAT
{
    /// <summary>
    /// 参数取值方式：直接填值 / 绑定变量
    /// </summary>
    public enum BindingValueType
    {
        DirectValue,
        VariableBinding
    }

    /// <summary>
    /// 取值方式选项（UI 下拉框用）
    /// </summary>
    public class ValueTypeOption
    {
        public string Text { get; set; } = string.Empty;
        public BindingValueType Value { get; set; }
    }

    /// <summary>
    /// 步骤输入参数绑定项
    /// </summary>
    [Serializable]
    public class InputBindingItem : INotifyPropertyChanged
    {
        private string _name = string.Empty;
        private string _inputDescription = string.Empty;
        private BindingValueType _valueType = BindingValueType.VariableBinding;
        private string _directValue = string.Empty;
        private ProjectVariable _inputVariable = new ProjectVariable();

        public string Name
        {
            get => _name;
            set { _name = value; OnPropertyChanged(); }
        }

        public string InputDescription
        {
            get => _inputDescription;
            set { _inputDescription = value; OnPropertyChanged(); }
        }

        public BindingValueType ValueType
        {
            get => _valueType;
            set { _valueType = value; OnPropertyChanged(); }
        }

        public string DirectValue
        {
            get => _directValue;
            set { _directValue = value; OnPropertyChanged(); }
        }

        public ProjectVariable InputVariable
        {
            get => _inputVariable;
            set { _inputVariable = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    /// <summary>
    /// 步骤输出参数绑定项
    /// </summary>
    [Serializable]
    public class OutputBindingItem : INotifyPropertyChanged
    {
        private string _name = string.Empty;
        private string _outputDescription = string.Empty;
        private BindingValueType _valueType = BindingValueType.VariableBinding;
        private string _directValue = string.Empty;
        private ProjectVariable _outputVariable = new ProjectVariable();

        public string Name
        {
            get => _name;
            set { _name = value; OnPropertyChanged(); }
        }

        public string OutputDescription
        {
            get => _outputDescription;
            set { _outputDescription = value; OnPropertyChanged(); }
        }

        public BindingValueType ValueType
        {
            get => _valueType;
            set { _valueType = value; OnPropertyChanged(); }
        }

        public string DirectValue
        {
            get => _directValue;
            set { _directValue = value; OnPropertyChanged(); }
        }

        public ProjectVariable OutputVariable
        {
            get => _outputVariable;
            set { _outputVariable = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
