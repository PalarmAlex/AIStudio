using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace AIStudio.Common.Adapters
{
  /// <summary>
  /// Каталог шаблонов документов Velum (<c>%ProgramData%\VELUM\Templates\document-templates.json</c>).
  /// Студия читает его только для редактора шагов рецепта: выбор <c>template_id</c>
  /// и подстановка полей <c>param.&lt;имя&gt;</c> со значениями по умолчанию из каталога.
  /// </summary>
  public sealed class TemplateCatalogEntry
  {
    /// <summary>Идентификатор шаблона (аргумент рецепта <c>template_id</c>).</summary>
    public string TemplateId { get; set; }

    /// <summary>Отображаемое имя.</summary>
    public string DisplayName { get; set; }

    /// <summary>Описание шаблона.</summary>
    public string Description { get; set; }

    /// <summary>Тип документа (<c>part</c> / <c>assembly</c> / <c>drawing</c>).</summary>
    public string DocumentType { get; set; }

    /// <summary>Параметры шаблона с типами и значениями по умолчанию.</summary>
    public IList<TemplateCatalogParameter> Parameters { get; set; } =
        new List<TemplateCatalogParameter>();

    /// <summary>Текст для combobox: «Имя (id)».</summary>
    public string DisplayText
    {
      get
      {
        string id = (TemplateId ?? string.Empty).Trim();
        string name = (DisplayName ?? string.Empty).Trim();
        if (name.Length == 0)
          return id;
        if (id.Length == 0 || string.Equals(name, id, StringComparison.OrdinalIgnoreCase))
          return name;
        return name + " (" + id + ")";
      }
    }
  }

  /// <summary>Параметр шаблона из каталога Velum.</summary>
  public sealed class TemplateCatalogParameter
  {
    /// <summary>Имя параметра (ключ аргумента — <c>param.&lt;имя&gt;</c>).</summary>
    public string Name { get; set; }

    /// <summary>Тип значения: <c>number</c> или <c>text</c>.</summary>
    public string Type { get; set; }

    /// <summary>Значение по умолчанию.</summary>
    public string DefaultValue { get; set; }
  }

  /// <summary>DTO файла каталога шаблонов (совместим с записью VelumDocumentTemplateStore).</summary>
  internal sealed class TemplateCatalogFileDto
  {
    [JsonProperty("schemaVersion")]
    public string SchemaVersion { get; set; }

    [JsonProperty("nextFolderId")]
    public int NextFolderId { get; set; }

    [JsonProperty("folders")]
    public List<TemplateFolderDto> Folders { get; set; }

    [JsonProperty("templates")]
    public List<TemplateEntryDto> Templates { get; set; }
  }

  /// <summary>DTO папки каталога шаблонов (в студии не используется, нужен для совместимости формата).</summary>
  internal sealed class TemplateFolderDto
  {
    [JsonProperty("id")]
    public int Id { get; set; }

    [JsonProperty("parentId")]
    public int ParentId { get; set; }

    [JsonProperty("name")]
    public string Name { get; set; }

    [JsonProperty("description")]
    public string Description { get; set; }

    [JsonProperty("sortOrder")]
    public int SortOrder { get; set; }
  }

  /// <summary>DTO записи шаблона.</summary>
  internal sealed class TemplateEntryDto
  {
    [JsonProperty("templateId")]
    public string TemplateId { get; set; }

    [JsonProperty("folderId")]
    public int FolderId { get; set; }

    [JsonProperty("displayName")]
    public string DisplayName { get; set; }

    [JsonProperty("description")]
    public string Description { get; set; }

    [JsonProperty("documentType")]
    public string DocumentType { get; set; }

    [JsonProperty("templateFile")]
    public string TemplateFile { get; set; }

    [JsonProperty("parameters")]
    public List<TemplateParamDto> Parameters { get; set; }
  }

  /// <summary>DTO параметра шаблона.</summary>
  internal sealed class TemplateParamDto
  {
    [JsonProperty("name")]
    public string Name { get; set; }

    [JsonProperty("type")]
    public string Type { get; set; }

    [JsonProperty("defaultValue")]
    public string DefaultValue { get; set; }
  }

  /// <summary>
  /// Загрузчик каталога шаблонов Velum для студии. Пустой список при отсутствии
  /// или повреждении файла — редактирование рецептов с другими handler'ами не должно
  /// блокироваться из-за недоступного каталога шаблонов.
  /// </summary>
  public static class TemplateCatalogLoader
  {
    private const string CatalogRelativePath = @"VELUM\Templates\document-templates.json";

    /// <summary>Полный путь к файлу каталога шаблонов (пустая строка, если ProgramData не определён).</summary>
    public static string CatalogFilePath
    {
      get
      {
        try
        {
          string programData = Environment.GetFolderPath(
              Environment.SpecialFolder.CommonApplicationData);
          return string.IsNullOrEmpty(programData)
              ? string.Empty
              : Path.Combine(programData, CatalogRelativePath);
        }
        catch
        {
          return string.Empty;
        }
      }
    }

    /// <summary>
    /// Загружает записи шаблонов из каталога Velum.
    /// </summary>
    /// <returns>Список шаблонов; пустой — если файл отсутствует или не читается.</returns>
    public static IList<TemplateCatalogEntry> Load()
    {
      var result = new List<TemplateCatalogEntry>();
      string path = CatalogFilePath;
      if (string.IsNullOrEmpty(path) || !File.Exists(path))
        return result;

      TemplateCatalogFileDto dto;
      try
      {
        dto = JsonConvert.DeserializeObject<TemplateCatalogFileDto>(
            File.ReadAllText(path));
      }
      catch (Exception)
      {
        return result;
      }

      if (dto?.Templates == null)
        return result;

      foreach (TemplateEntryDto t in dto.Templates)
      {
        if (t == null || string.IsNullOrWhiteSpace(t.TemplateId))
          continue;
        var entry = new TemplateCatalogEntry
        {
          TemplateId = t.TemplateId.Trim(),
          DisplayName = (t.DisplayName ?? string.Empty).Trim(),
          Description = (t.Description ?? string.Empty).Trim(),
          DocumentType = (t.DocumentType ?? string.Empty).Trim().ToLowerInvariant()
        };
        if (t.Parameters != null)
        {
          foreach (TemplateParamDto p in t.Parameters)
          {
            if (p == null || string.IsNullOrWhiteSpace(p.Name))
              continue;
            entry.Parameters.Add(new TemplateCatalogParameter
            {
              Name = p.Name.Trim(),
              Type = NormalizeParameterType(p.Type),
              DefaultValue = p.DefaultValue ?? string.Empty
            });
          }
        }
        result.Add(entry);
      }

      return result;
    }

    /// <summary>
    /// Ищет шаблон по идентификатору; <c>null</c>, если не найден.
    /// </summary>
    public static TemplateCatalogEntry FindById(IList<TemplateCatalogEntry> catalog, string templateId)
    {
      string trimmed = (templateId ?? string.Empty).Trim();
      if (catalog == null || trimmed.Length == 0)
        return null;
      foreach (TemplateCatalogEntry entry in catalog)
      {
        if (entry != null && string.Equals(
                (entry.TemplateId ?? string.Empty).Trim(),
                trimmed,
                StringComparison.OrdinalIgnoreCase))
          return entry;
      }
      return null;
    }

    /// <summary>Нормализует тип параметра: только <c>number</c> или <c>text</c>.</summary>
    private static string NormalizeParameterType(string type)
    {
      string v = (type ?? string.Empty).Trim().ToLowerInvariant();
      return v == "number" ? "number" : "text";
    }
  }
}
