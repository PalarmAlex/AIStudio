using AIStudio.Common.Adapters;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace AIStudio.ViewModels.SymbiontEnv
{
  /// <summary>Строка параметра schema (handler args или event parameters).</summary>
  public sealed class SchemaParamRow : INotifyPropertyChanged
  {
    private string _value = string.Empty;
    private string _validationError = string.Empty;

    public string Key { get; set; }
    public string Label { get; set; }
    public string Type { get; set; }
    public string EditorHint { get; set; }
    public bool Required { get; set; }
    public IList<KeyValuePair<string, string>> AllowedValueOptions { get; set; }

    public string Value
    {
      get => _value;
      set
      {
        string normalized = value ?? string.Empty;
        if (_value == normalized)
          return;
        _value = normalized;
        OnPropertyChanged();
        OnPropertyChanged(nameof(BoolValue));
      }
    }

    public bool BoolValue
    {
      get
      {
        if (bool.TryParse(_value, out bool parsed))
          return parsed;
        return _value == "1";
      }
      set
      {
        string normalized = value ? "true" : "false";
        if (_value == normalized)
          return;
        _value = normalized;
        OnPropertyChanged();
        OnPropertyChanged(nameof(Value));
      }
    }

    public string ValidationError
    {
      get => _validationError;
      set
      {
        string normalized = value ?? string.Empty;
        if (_validationError == normalized)
          return;
        _validationError = normalized;
        OnPropertyChanged();
      }
    }

    public bool IsBool =>
        string.Equals(Type, "bool", System.StringComparison.OrdinalIgnoreCase);

    public bool IsEnum => AllowedValueOptions != null && AllowedValueOptions.Count > 0;

    public bool IsStringEditor => !IsBool && !IsEnum;

    public bool IsTemplateField =>
        string.Equals(EditorHint, AdapterSchemaEditorHints.TemplatePlaceholder, System.StringComparison.OrdinalIgnoreCase)
        || (string.IsNullOrWhiteSpace(EditorHint)
            && string.Equals(Key, "template", System.StringComparison.OrdinalIgnoreCase));

    public bool IsPropertyNameField =>
        string.Equals(EditorHint, AdapterSchemaEditorHints.PropertyName, System.StringComparison.OrdinalIgnoreCase)
        || (string.IsNullOrWhiteSpace(EditorHint)
            && string.Equals(Key, "name", System.StringComparison.OrdinalIgnoreCase));

    public bool IsMacroFileField =>
        string.Equals(EditorHint, AdapterSchemaEditorHints.MacroFile, System.StringComparison.OrdinalIgnoreCase);

    /// <summary>Поле выбора идентификатора шаблона Velum (editorHint = template_id).</summary>
    public bool IsTemplateIdField =>
        string.Equals(EditorHint, AdapterSchemaEditorHints.TemplateId, System.StringComparison.OrdinalIgnoreCase);

    /// <summary>Поле параметра шаблона Velum (editorHint = template_param).</summary>
    public bool IsTemplateParamField =>
        string.Equals(EditorHint, AdapterSchemaEditorHints.TemplateParam, System.StringComparison.OrdinalIgnoreCase);

    /// <summary>Список шаблонов для combobox (только для IsTemplateIdField).</summary>
    public IList<TemplateCatalogEntry> TemplateCatalog { get; set; }

    /// <summary>Имя параметра шаблона Velum (для IsTemplateParamField).</summary>
    public string TemplateParamName { get; set; }

    /// <summary>Тип значения параметра шаблона (number/text) — для валидации.</summary>
    public string TemplateParamType { get; set; }

    public event PropertyChangedEventHandler PropertyChanged;

    internal void OnPropertyChanged([CallerMemberName] string propertyName = null)
    {
      PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
  }
}
