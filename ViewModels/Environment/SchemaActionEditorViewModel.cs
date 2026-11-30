using AIStudio.Common.Adapters;
using AIStudio.Common.SymbiontEnv;
using AIStudio.Dialogs;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;

namespace AIStudio.ViewModels.SymbiontEnv
{
  /// <summary>Редактор handler + параметров по schema (шаги рецепта).</summary>
  public sealed class SchemaActionEditorViewModel : INotifyPropertyChanged
  {
    private AdapterEnvironmentSchema _schema;
    private bool _isEditingEnabled = true;
    private string _catalogSearchText = string.Empty;
    private string _selectedCatalogId = string.Empty;
    private string _selectedDescription = string.Empty;
    private string _validationError = string.Empty;
    private bool _suppressSideEffects;
    private readonly List<SchemaCatalogItemRow> _allCatalogItems = new List<SchemaCatalogItemRow>();

    /// <summary>Каталог шаблонов Velum (загружается лениво при выборе copy_template).</summary>
    private IList<TemplateCatalogEntry> _templateCatalog;

    /// <summary>Префикс динамических аргументов-параметров шаблона.</summary>
    internal const string TemplateParamArgPrefix = "param.";

    public SchemaActionEditorViewModel(AdapterEnvironmentSchema schema)
    {
      _schema = schema ?? new AdapterEnvironmentSchema();
      CatalogItems = new ObservableCollection<SchemaCatalogItemRow>();
      Parameters = new ObservableCollection<SchemaParamRow>();
      ApplyCatalogFilterCommand = new RelayCommand(_ => ApplyCatalogFilter());
      ShowHelpCommand = new RelayCommand(_ => { });
    }

    /// <summary>Подменяет schema после загрузки пакета адаптера.</summary>
    public void ReplaceSchema(AdapterEnvironmentSchema schema)
    {
      _schema = schema ?? new AdapterEnvironmentSchema();
    }

    public ObservableCollection<SchemaCatalogItemRow> CatalogItems { get; }
    public ObservableCollection<SchemaParamRow> Parameters { get; }

    public bool IsEditingEnabled
    {
      get => _isEditingEnabled;
      set
      {
        if (_isEditingEnabled == value)
          return;
        _isEditingEnabled = value;
        OnPropertyChanged();
      }
    }

    public string CatalogSearchText
    {
      get => _catalogSearchText;
      set
      {
        string normalized = value ?? string.Empty;
        if (_catalogSearchText == normalized)
          return;
        _catalogSearchText = normalized;
        OnPropertyChanged();
        ApplyCatalogFilter();
      }
    }

    public string SelectedCatalogId
    {
      get => _selectedCatalogId;
      set
      {
        string normalized = value ?? string.Empty;
        if (_selectedCatalogId == normalized)
          return;
        _selectedCatalogId = normalized;
        OnPropertyChanged();
        OnSelectedCatalogChanged();
      }
    }

    public string SelectedDescription
    {
      get => _selectedDescription;
      private set
      {
        string normalized = value ?? string.Empty;
        if (_selectedDescription == normalized)
          return;
        _selectedDescription = normalized;
        OnPropertyChanged();
      }
    }

    public string ValidationError
    {
      get => _validationError;
      private set
      {
        string normalized = value ?? string.Empty;
        if (_validationError == normalized)
          return;
        _validationError = normalized;
        OnPropertyChanged();
      }
    }

    public ICommand ApplyCatalogFilterCommand { get; }
    public ICommand ShowHelpCommand { get; }

    public event Action SelectedCatalogChanged;
    public event Action ParameterValueChanged;
    public event Action<Dictionary<string, string>> ValuesCommitted;

    public event PropertyChangedEventHandler PropertyChanged;

    public void LoadFromHandler(string handlerId, IDictionary<string, string> args)
    {
      _suppressSideEffects = true;
      try
      {
        _allCatalogItems.Clear();
        foreach (AdapterSchemaHandler handler in EnvironmentRecipeStepSchemaHelper.GetHandlers(_schema))
        {
          _allCatalogItems.Add(new SchemaCatalogItemRow
          {
            Id = handler.Id,
            Label = handler.Label,
            Description = handler.Description
          });
        }
        ApplyCatalogFilter();
        var argsSnapshot = SnapshotArgs(args);
        string normalizedHandlerId = handlerId ?? string.Empty;
        SelectedCatalogId = normalizedHandlerId;
        LoadHandlerParameters(normalizedHandlerId, argsSnapshot);
        ValidationError = string.Empty;
      }
      finally
      {
        _suppressSideEffects = false;
      }
    }

    public bool TryCommit(out string error)
    {
      error = null;
      ValidationError = string.Empty;
      var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      foreach (SchemaParamRow row in Parameters)
      {
        if (row == null || string.IsNullOrWhiteSpace(row.Key))
          continue;
        if (row.Required && string.IsNullOrWhiteSpace(row.Value))
        {
          error = "Заполните поле " + (row.Label ?? row.Key) + ".";
          ValidationError = error;
          return false;
        }
        if (!string.IsNullOrWhiteSpace(row.Value))
        {
          string trimmed = row.Value.Trim();
          if (row.IsTemplateField)
            trimmed = RecipeTemplateTokenNormalizer.NormalizeForSolidWorks(trimmed);
          // Валидация number-параметров
          if (row.IsTemplateParamField && string.Equals(row.TemplateParamType, "number", StringComparison.OrdinalIgnoreCase))
          {
            double d;
            if (!double.TryParse(trimmed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d))
            {
              error = "Параметр \"" + (row.Label ?? row.Key) + "\": ожидается число (тип number).";
              ValidationError = error;
              return false;
            }
          }
          values[row.Key] = trimmed;
        }
      }

      ValuesCommitted?.Invoke(values);
      return true;
    }

    public void CommitCurrentValues()
    {
      if (TryCommit(out string error))
        return;
    }

    public void NotifyParameterChanged()
    {
      if (_suppressSideEffects)
        return;
      ParameterValueChanged?.Invoke();
      TryCommit(out _);
    }

    public void PickTemplatePlaceholder(Window owner, SchemaParamRow row)
    {
      if (!IsEditingEnabled || row == null || !row.IsTemplateField)
        return;

      IReadOnlyList<RecipeStepCatalogPickItem> items = BuildTemplatePlaceholderPickItems(_schema);
      if (items == null || items.Count == 0)
        return;

      var dialog = new RecipeStepValueSelectionDialog(
          "Плейсхолдер шаблона",
          "Выберите маску для вставки. Между масками вводите разделитель вручную (пробел, дефис и т.д.).",
          items,
          row.Value)
      {
        Owner = owner
      };
      if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.SelectedValue))
        return;

      string inserted = RecipeTemplateTokenNormalizer.NormalizeForSolidWorks(dialog.SelectedValue);
      row.Value = string.IsNullOrWhiteSpace(row.Value)
          ? inserted
          : row.Value + inserted;
      NotifyParameterChanged();
    }

    public void PickPropertyName(Window owner, SchemaParamRow row)
    {
      if (!IsEditingEnabled || row == null || !row.IsPropertyNameField)
        return;

      IReadOnlyList<RecipeStepCatalogPickItem> items = BuildPropertyNamePickItems(_schema);
      if (items == null || items.Count == 0)
        return;

      var dialog = new RecipeStepValueSelectionDialog(
          "Имя свойства",
          "Выберите имя пользовательского свойства документа:",
          items,
          row.Value)
      {
        Owner = owner
      };
      if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.SelectedValue))
        return;

      row.Value = dialog.SelectedValue;
      NotifyParameterChanged();
    }

    public void BrowseMacroFile(Window owner, SchemaParamRow row)
    {
      if (!IsEditingEnabled || row == null || !row.IsMacroFileField)
        return;

      var dialog = new Microsoft.Win32.OpenFileDialog
      {
        Title = "Выберите макрос SolidWorks",
        Filter = "Макросы SolidWorks (*.swp;*.dll)|*.swp;*.dll|VBA (*.swp)|*.swp|VSTA / .NET (*.dll)|*.dll|Все файлы|*.*",
        CheckFileExists = true,
        Multiselect = false
      };

      string current = (row.Value ?? string.Empty).Trim().Trim('"');
      if (!string.IsNullOrWhiteSpace(current))
      {
        try
        {
          string dir = System.IO.Path.GetDirectoryName(current);
          if (!string.IsNullOrWhiteSpace(dir) && System.IO.Directory.Exists(dir))
            dialog.InitialDirectory = dir;
          if (System.IO.File.Exists(current))
            dialog.FileName = current;
        }
        catch
        {
          // ignore invalid path in field
        }
      }

      bool? accepted = owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
      if (accepted != true || string.IsNullOrWhiteSpace(dialog.FileName))
        return;

      row.Value = dialog.FileName;
      NotifyParameterChanged();
    }

    public void ReloadCurrentCatalogParameters(IDictionary<string, string> args)
    {
      _suppressSideEffects = true;
      try
      {
        LoadHandlerParameters(_selectedCatalogId, SnapshotArgs(args));
        ValidationError = string.Empty;
      }
      finally
      {
        _suppressSideEffects = false;
      }
    }

    /// <summary>Пользователь выбрал шаблон в диалоге — подставляем template_id и param.*.</summary>
    public void OnTemplateSelected(string templateId)
    {
      if (string.IsNullOrWhiteSpace(templateId))
        return;

      TemplateCatalogEntry selected = TemplateCatalogLoader.FindById(GetOrLoadCatalog(), templateId);
      if (selected == null)
        return;

      // Обновляем строку template_id
      foreach (SchemaParamRow row in Parameters)
      {
        if (row.IsTemplateIdField && string.Equals(row.Key, "template_id", StringComparison.OrdinalIgnoreCase))
        {
          row.Value = templateId;
          break;
        }
      }

      // Обновляем/добавляем param.* строки с дефолтами из каталога
      UpdateParamRows(selected);
      NotifyParameterChanged();
    }

    /// <summary>Диалог выбора шаблона из каталога Velum (для поля template_id).</summary>
    public void PickTemplateId(Window owner)
    {
      IList<TemplateCatalogEntry> catalog = GetOrLoadCatalog();
      if (catalog == null || catalog.Count == 0)
      {
        ValidationError = "Каталог шаблонов Velum пуст или недоступен. Укажите path каталога в настройках проекта.";
        return;
      }

      var items = new List<RecipeStepCatalogPickItem>();
      foreach (TemplateCatalogEntry entry in catalog)
      {
        if (entry == null || string.IsNullOrWhiteSpace(entry.TemplateId))
          continue;
        string docType = string.IsNullOrWhiteSpace(entry.DocumentType)
            ? string.Empty
            : " [" + entry.DocumentType + "]";
        items.Add(new RecipeStepCatalogPickItem
        {
          Value = entry.TemplateId,
          Description = entry.DisplayName + docType +
              (string.IsNullOrWhiteSpace(entry.Description)
                  ? string.Empty
                  : " — " + entry.Description)
        });
      }

      if (items.Count == 0)
      {
        ValidationError = "Каталог шаблонов пуст.";
        return;
      }

      var dialog = new RecipeStepValueSelectionDialog(
          "Шаблон документа",
          "Выберите шаблон. После выбора параметры param.* заполнятся значениями по умолчанию из каталога.",
          items,
          string.Empty)
      {
        Owner = owner
      };
      if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.SelectedValue))
        return;

      OnTemplateSelected(dialog.SelectedValue);
    }

    /// <summary>Валидация значения param.* типа number — записывает ошибку в ValidationError строки.</summary>
    public void ValidateNumberParam(SchemaParamRow row)
    {
      if (row == null || !row.IsTemplateParamField || string.IsNullOrEmpty(row.TemplateParamType))
        return;
      if (!string.Equals(row.TemplateParamType, "number", StringComparison.OrdinalIgnoreCase))
        return;
      if (string.IsNullOrWhiteSpace(row.Value))
      {
        row.ValidationError = string.Empty;
        return;
      }
      double value;
      if (double.TryParse(row.Value, System.Globalization.NumberStyles.Float,
              System.Globalization.CultureInfo.InvariantCulture, out value))
      {
        row.ValidationError = string.Empty;
      }
      else
      {
        row.ValidationError = "Ожидается число (тип: number).";
      }
      OnPropertyChanged(nameof(ValidationError));
    }

    private IList<TemplateCatalogEntry> GetOrLoadCatalog()
    {
      if (_templateCatalog != null)
        return _templateCatalog;
      _templateCatalog = TemplateCatalogLoader.Load();
      return _templateCatalog;
    }

    private void UpdateParamRows(TemplateCatalogEntry selectedTemplate)
    {
      // Сохраняем текущие значения param.*, чтобы не терять правки пользователя
      var currentValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      foreach (SchemaParamRow row in Parameters)
      {
        if (row != null && row.IsTemplateParamField && !string.IsNullOrWhiteSpace(row.Key))
          currentValues[row.Key] = row.Value ?? string.Empty;
      }

      // Удаляем все param.* строки — набор параметров зависит от шаблона
      var toRemove = new List<SchemaParamRow>();
      foreach (SchemaParamRow row in Parameters)
      {
        if (row != null && row.IsTemplateParamField)
          toRemove.Add(row);
      }
      foreach (SchemaParamRow row in toRemove)
      {
        row.PropertyChanged -= OnParameterRowChanged;
        Parameters.Remove(row);
      }

      // Добавляем заново: приоритет — сохранённое значение пользователя, иначе дефолт каталога
      foreach (TemplateCatalogParameter param in selectedTemplate.Parameters)
      {
        if (param == null || string.IsNullOrWhiteSpace(param.Name))
          continue;
        string key = TemplateParamArgPrefix + param.Name;
        string saved;
        if (currentValues.TryGetValue(key, out saved) && !string.IsNullOrWhiteSpace(saved))
        {
          AddOrUpdateParamRow(param, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
          {
            [key] = saved
          });
        }
        else
        {
          AddOrUpdateParamRow(param, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        }
      }
    }

    private void ApplyCatalogFilter()
    {
      CatalogItems.Clear();
      IEnumerable<SchemaCatalogItemRow> q = _allCatalogItems;
      if (!string.IsNullOrWhiteSpace(_catalogSearchText))
      {
        string f = _catalogSearchText.Trim();
        q = q.Where(item =>
            (item.Id ?? string.Empty).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0
            || (item.Label ?? string.Empty).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0
            || (item.Description ?? string.Empty).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0);
      }
      foreach (SchemaCatalogItemRow item in q)
        CatalogItems.Add(item);
    }

    private void OnSelectedCatalogChanged()
    {
      if (_suppressSideEffects)
        return;
      SelectedCatalogChanged?.Invoke();
    }

    private static Dictionary<string, string> SnapshotArgs(IDictionary<string, string> args)
    {
      if (args == null || args.Count == 0)
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      return new Dictionary<string, string>(args, StringComparer.OrdinalIgnoreCase);
    }

    private void ClearParameters()
    {
      foreach (SchemaParamRow row in Parameters)
      {
        if (row != null)
          row.PropertyChanged -= OnParameterRowChanged;
      }
      Parameters.Clear();
    }

    private void LoadHandlerParameters(string handlerId, IDictionary<string, string> existingArgs)
    {
      ClearParameters();
      AdapterSchemaHandler handler = _schema.Handlers?.FirstOrDefault(
          h => string.Equals(h?.Id, handlerId, StringComparison.OrdinalIgnoreCase));
      SelectedDescription = handler?.Description ?? handler?.Label ?? string.Empty;
      var existing = existingArgs ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      if (handler?.ArgsSchema == null)
        return;

      foreach (AdapterSchemaHandlerArg arg in handler.ArgsSchema)
      {
        if (arg == null || string.IsNullOrWhiteSpace(arg.Key))
          continue;
        // param.* строки создаются динамически из каталога шаблонов по template_id,
        // статические записи в argsSchema — только образец формата ключа
        if (string.Equals(arg.EditorHint, AdapterSchemaEditorHints.TemplateParam, StringComparison.OrdinalIgnoreCase))
          continue;
        string value = string.Empty;
        if (existing.TryGetValue(arg.Key, out string existingValue))
          value = existingValue ?? string.Empty;
        if (string.IsNullOrWhiteSpace(value) && !string.IsNullOrWhiteSpace(arg.DefaultValue))
          value = arg.DefaultValue.Trim();
        if (IsTemplateArg(arg))
          value = RecipeTemplateTokenNormalizer.NormalizeForSolidWorks(value);
        var row = new SchemaParamRow
        {
          Key = arg.Key,
          Label = string.IsNullOrWhiteSpace(arg.Label) ? arg.Key : arg.Label,
          Type = arg.Type ?? string.Empty,
          EditorHint = arg.EditorHint ?? string.Empty,
          Required = arg.Required,
          TemplateCatalog = string.Equals(arg.EditorHint, AdapterSchemaEditorHints.TemplateId, StringComparison.OrdinalIgnoreCase)
              ? GetOrLoadCatalog()
              : null,
          AllowedValueOptions = BuildAllowedValueOptions(arg.Values),
          Value = value
        };
        row.PropertyChanged += OnParameterRowChanged;
        Parameters.Add(row);
      }

      // Восстанавливаем param.* для выбранного шаблона (значения из args приоритетнее дефолтов каталога)
      RestoreTemplateParams(handlerId, existing);
    }

    /// <summary>
    /// Для handler'а с полем editorHint=template_id: если в args есть template_id и шаблон
    /// найден в каталоге Velum — добавляем param.&lt;имя&gt; строки (значения из args, иначе дефолты).
    /// </summary>
    private void RestoreTemplateParams(string handlerId, IDictionary<string, string> existing)
    {
      AdapterSchemaHandler handler = _schema.Handlers?.FirstOrDefault(
          h => string.Equals(h?.Id, handlerId, StringComparison.OrdinalIgnoreCase));
      if (handler?.ArgsSchema == null)
        return;

      string templateIdKey = null;
      foreach (AdapterSchemaHandlerArg arg in handler.ArgsSchema)
      {
        if (arg != null && string.Equals(
                arg.EditorHint, AdapterSchemaEditorHints.TemplateId, StringComparison.OrdinalIgnoreCase))
        {
          templateIdKey = arg.Key;
          break;
        }
      }
      if (templateIdKey == null)
        return;

      string templateId;
      if (!existing.TryGetValue(templateIdKey, out templateId) || string.IsNullOrWhiteSpace(templateId))
        return;

      TemplateCatalogEntry entry = TemplateCatalogLoader.FindById(GetOrLoadCatalog(), templateId);
      if (entry == null)
        return;

      foreach (TemplateCatalogParameter param in entry.Parameters)
        AddOrUpdateParamRow(param, existing);
    }

    /// <summary>Добавляет или обновляет одну param.&lt;имя&gt; строку; значение из args приоритетнее дефолта.</summary>
    private void AddOrUpdateParamRow(TemplateCatalogParameter param, IDictionary<string, string> existing)
    {
      if (param == null || string.IsNullOrWhiteSpace(param.Name))
        return;
      string key = TemplateParamArgPrefix + param.Name;
      string value;
      if (!existing.TryGetValue(key, out value) || value == null)
        value = param.DefaultValue ?? string.Empty;

      SchemaParamRow row = new SchemaParamRow
      {
        Key = key,
        Label = param.Name,
        Type = param.Type,
        EditorHint = AdapterSchemaEditorHints.TemplateParam,
        TemplateParamName = param.Name,
        TemplateParamType = param.Type,
        Value = value
      };
      row.PropertyChanged += OnParameterRowChanged;
      Parameters.Add(row);
    }

    private void OnParameterRowChanged(object sender, PropertyChangedEventArgs e)
    {
      if (e.PropertyName != nameof(SchemaParamRow.Value) && e.PropertyName != nameof(SchemaParamRow.BoolValue))
        return;

      // Ручная правка template_id — синхронизируем набор param.* с каталогом
      var row = sender as SchemaParamRow;
      if (row != null && row.IsTemplateIdField && !_suppressSideEffects)
      {
        _suppressSideEffects = true;
        try
        {
          SyncParamRowsWithSelectedTemplate();
        }
        finally
        {
          _suppressSideEffects = false;
        }
      }

      NotifyParameterChanged();
    }

    /// <summary>
    /// Синхронизирует param.* строки с шаблоном, указанным в поле template_id:
    /// неизвестный id — param.* очищаются, значения существующих полей сохраняются.
    /// </summary>
    private void SyncParamRowsWithSelectedTemplate()
    {
      string templateId = null;
      foreach (SchemaParamRow r in Parameters)
      {
        if (r != null && r.IsTemplateIdField)
        {
          templateId = r.Value;
          break;
        }
      }

      TemplateCatalogEntry entry = string.IsNullOrWhiteSpace(templateId)
          ? null
          : TemplateCatalogLoader.FindById(GetOrLoadCatalog(), templateId);

      var toRemove = new List<SchemaParamRow>();
      foreach (SchemaParamRow r in Parameters)
      {
        if (r != null && r.IsTemplateParamField)
          toRemove.Add(r);
      }
      foreach (SchemaParamRow r in toRemove)
      {
        r.PropertyChanged -= OnParameterRowChanged;
        Parameters.Remove(r);
      }

      if (entry == null)
        return;

      foreach (TemplateCatalogParameter param in entry.Parameters)
        AddOrUpdateParamRow(param, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
    }

    private static IList<KeyValuePair<string, string>> BuildAllowedValueOptions(
        IList<AdapterSchemaArgValueOption> values)
    {
      if (values == null || values.Count == 0)
        return null;

      var options = new List<KeyValuePair<string, string>>();
      foreach (AdapterSchemaArgValueOption option in values)
      {
        if (option == null || string.IsNullOrWhiteSpace(option.Key))
          continue;
        options.Add(new KeyValuePair<string, string>(option.Key, option.Display));
      }

      return options.Count > 0 ? options : null;
    }

    private static IReadOnlyList<RecipeStepCatalogPickItem> BuildTemplatePlaceholderPickItems(
        AdapterEnvironmentSchema schema)
    {
      if (schema?.RecipeTemplateCatalog?.Placeholders == null || schema.RecipeTemplateCatalog.Placeholders.Count == 0)
        return Array.Empty<RecipeStepCatalogPickItem>();

      var items = new List<RecipeStepCatalogPickItem>();
      foreach (AdapterSchemaTemplatePlaceholder placeholder in schema.RecipeTemplateCatalog.Placeholders)
      {
        if (placeholder == null || string.IsNullOrWhiteSpace(placeholder.Token))
          continue;
        items.Add(new RecipeStepCatalogPickItem
        {
          Value = placeholder.Token.Trim(),
          Description = BuildCatalogPickerDescription(placeholder.Label, placeholder.Description)
        });
      }

      return items;
    }

    private static IReadOnlyList<RecipeStepCatalogPickItem> BuildPropertyNamePickItems(
        AdapterEnvironmentSchema schema)
    {
      if (schema?.RecipeTemplateCatalog?.PropertyNames == null || schema.RecipeTemplateCatalog.PropertyNames.Count == 0)
        return Array.Empty<RecipeStepCatalogPickItem>();

      var items = new List<RecipeStepCatalogPickItem>();
      foreach (AdapterSchemaPropertyNameEntry entry in schema.RecipeTemplateCatalog.PropertyNames)
      {
        if (entry == null || string.IsNullOrWhiteSpace(entry.Name))
          continue;
        items.Add(new RecipeStepCatalogPickItem
        {
          Value = entry.Name.Trim(),
          Description = BuildCatalogPickerDescription(entry.Label, entry.Description)
        });
      }

      return items;
    }

    private static string BuildCatalogPickerDescription(string label, string description)
    {
      string labelText = (label ?? string.Empty).Trim();
      string descriptionText = (description ?? string.Empty).Trim();
      if (labelText.Length > 0 && descriptionText.Length > 0)
        return labelText + " — " + descriptionText;
      if (descriptionText.Length > 0)
        return descriptionText;
      return labelText;
    }

    private static bool IsTemplateArg(AdapterSchemaHandlerArg arg)
    {
      if (arg == null)
        return false;
      if (string.Equals(arg.EditorHint, AdapterSchemaEditorHints.TemplatePlaceholder, StringComparison.OrdinalIgnoreCase))
        return true;
      return string.IsNullOrWhiteSpace(arg.EditorHint)
          && string.Equals(arg.Key, "template", StringComparison.OrdinalIgnoreCase);
    }

    private void OnPropertyChanged([CallerMemberName] string propertyName = null)
    {
      PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
  }
}
