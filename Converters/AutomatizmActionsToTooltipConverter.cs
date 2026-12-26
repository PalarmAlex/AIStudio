using AIStudio.ViewModels;
using ISIDA.Actions;
using ISIDA.Psychic.Automatism;
using ISIDA.Sensors;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Data;

namespace AIStudio.Converters
{
  public class AutomatizmActionsToTooltipConverter : IValueConverter
  {
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
      if (value is AutomatizmsViewModel.ActionsImageDisplay actionsImage)
      {
        var sb = new StringBuilder();
        if (actionsImage.ActIdList != null && actionsImage.ActIdList.Any())
        {
          if (AdaptiveActionsSystem.IsInitialized)
          {
            var adaptiveSystem = AdaptiveActionsSystem.Instance;
            var allActions = adaptiveSystem.GetAllAdaptiveActions();
            var names = actionsImage.ActIdList
                .Where(id => allActions.Any(a => a.Id == id))
                .Select(id => allActions.First(a => a.Id == id).Name)
                .ToList();
            sb.AppendLine($"Действия ({actionsImage.ActIdList.Count}): {string.Join(", ", names)}");
          }
          else
          {
            sb.AppendLine($"Действия: {string.Join(", ", actionsImage.ActIdList)}");
          }
        }
        else
          sb.AppendLine("Действия: нет");
        if (actionsImage.PhraseIdList != null && actionsImage.PhraseIdList.Any())
        {
          if (SensorySystem.IsInitialized)
          {
            var sensorySystem = SensorySystem.Instance;
            var phraseTexts = new List<string>();
            foreach (var phraseId in actionsImage.PhraseIdList)
            {
              string phraseText = sensorySystem.VerbalChannel.GetPhraseFromPhraseId(phraseId);
              if (!string.IsNullOrEmpty(phraseText))
                phraseTexts.Add($"\"{phraseText}\" (ID: {phraseId})");
              else
                phraseTexts.Add($"ID: {phraseId} (фраза не найдена)");
            }
            if (phraseTexts.Any())
              sb.AppendLine($"Фразы ({actionsImage.PhraseIdList.Count}): {string.Join(", ", phraseTexts)}");
          }
          else
          {
            sb.AppendLine($"Фразы: {string.Join(", ", actionsImage.PhraseIdList)}");
          }
        }
        else
          sb.AppendLine("Фразы: нет");
        string toneText = ActionsImagesSystem.IsInitialized ? ActionsImagesSystem.GetToneText(actionsImage.ToneId) : actionsImage.ToneId.ToString();
        sb.AppendLine(string.IsNullOrEmpty(toneText) ? "Тон: —" : $"Тон: {toneText}");
        string moodText = ActionsImagesSystem.IsInitialized ? ActionsImagesSystem.GetMoodText(actionsImage.MoodId) : actionsImage.MoodId.ToString();
        sb.AppendLine(string.IsNullOrEmpty(moodText) ? "Настроение: —" : $"Настроение: {moodText}");
        if (actionsImage.CadPhraseId > 0)
          sb.AppendLine($"CAD-операция: \"{actionsImage.CadText}\" (ID: {actionsImage.CadPhraseId})");
        else
          sb.AppendLine("CAD-операция: нет");
        if (actionsImage.Usefulness.HasValue)
          sb.AppendLine($"Полезность: {actionsImage.Usefulness.Value}");
        return sb.ToString();
      }
      return "Нет данных об образе действий";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
      throw new NotImplementedException();
    }
  }
}
