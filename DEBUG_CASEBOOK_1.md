# DEBUG_CASEBOOK_1.md — Протокол отладки AIStudio

Журнал разобранных ошибок проекта AIStudio: симптом → проверенные гипотезы → корень → исправление → эвристики.

## Как пользоваться

**Прежде чем искать причину бага — прочитать раздел «Эвристики».** Если симптом похож на описанный — начинать с уже известного корня.

## Случай 1. Сценарный прогон: б/у рефлекс не запускается при наличии воздействия среды в той же строке

- **Дата:** 2026-10-04
- **Симптом:** при прогоне сценария в AIStudio, если в строке сценария вместе с триггерным действием (например, «Запуск экспорта pdf» — действие 26) указано воздействие среды (EnvProbeSpecs=60:+1), б/у безусловный рефлекс 5 не срабатывает. Без воздействия среды в той же строке рефлекс запускается нормально.
- **Область:** `ViewModels/AgentPultViewModel.cs` (`TryApplyScenarioStimulus`), `Common/Environment/VirtualProbePressureApplier.cs` (`ApplyExplicit`), `isida/Actions/InfluenceActionSystem.cs` (`ApplyMultipleInfluenceActions`, `TriggerStimulusActivated`), `isida/Reflexes/ReflexesActivator.cs` (`ActiveFromAction`, `IsReflexConditionsMet`, `UpdateCurrentStates`).
- **Гипотезы и проверки:**
  1. *Среда меняет гомеостаз → матчинг рефлекса ломается* — гипотеза, но синхронный `TriggerStimulusActivated?.Invoke` внутри `ApplyMultipleInfluenceActions` шёл **до** `ApplyExplicit` в старом порядке, поэтому probe в той же строке не мог повлиять на матчинг текущего стимула.
  2. *Разные коды цвета в логе* — в логе колонка «Триггер» идёт из `_activeCurReflexTriggerStimulusID` (без цвета, всегда White=0), тогда как в строке сценария указан `VisualColorId=3` (чертёж). Но б/у рефлекс матчится **не по цвету**, а по дереву: Level1 (база гомеостаза), Level2 (стили), Level3/EA (действие). Цвет для б/у роли не играет.
  3. *Probe — отдельный гомеостатический канал* — `ApplyExplicit` делает прямую запись в гомеостаз (`VirtualBadMetric=0`), не создаёт PerceptionImage и не вызывает `ApplyMultipleInfluenceActions`. Отдельный канал, не стимул-образ.
  4. *Синхронный Invoke шёл до ApplyExplicit* — **подтверждено**: `TriggerStimulusActivated?.Invoke` (стр. 497 `isida/Actions/InfluenceActionSystem.cs`) срабатывал внутри `ApplyMultipleInfluenceActions`, который шел **перед** `ApplyExplicit`. Матчинг шёл по состоянию до probe.
  5. *Но probe всё равно влияет косвенно* — хотя матчинг шёл до probe, probe применялся **раньше** следующего тика. При прогоне нескольких строк probe от предыдущей строки мог изменить гомеостаз к моменту матчинга следующей. В случае с одной строкой probe не влияет, но порядок важен при множественных строках и при эмуляции поведения Velum.
- **Корень:** порядок применения probe и операторного стимула в `TryApplyScenarioStimulus` не соответствовал реальной фазовой последовательности Velum: probe должен применяться **до** матчинга рефлексов, чтобы гомеостаз обновлялся к моменту срабатывания.
- **Доказательство:** `TryApplyScenarioStimulus` (AgentPultViewModel.cs) до правки: probe (`ApplyExplicit`) → операторный стимул (`ApplyMultipleInfluenceActions`). После правки: probe → операторный стимул (probe перенесён ПЕРЕД операторным стимулом).
- **Исправление:**
  - `TryApplyScenarioStimulus` в `ViewModels/AgentPultViewModel.cs`: блок `if (hasProbeAction) ApplyExplicit(...)` перенесён ПЕРЕД блоком `if (hasOperatorStimulus) ApplyMultipleInfluenceActions(...)`.
  - Бэкап: `ViewModels/AgentPultViewModel.cs.bak`.
- **Проверка:** прогон Scenario_2 (StimulusID=26, VisualColorId=3, EnvProbeSpecs=60:+1) → в логе `AgentLogs.jsonl` на StimulusID=26 присутствует `Б/У рефлекс: 5`. Прогон Scenario_1 (без среды) → рефлекс 5 также срабатывает. Симптом устранён.
- **Эвристики:** → E1

## Случай 2. Редактор описания сценария: переводы строк отображаются как литеральный «\n»

- **Дата:** 2026-10-10
- **Симптом:** при открытии редактора описания сценария по кнопке «Редактировать» в `TextInputDialog` текст выводится с литеральными символами `\n` вместо настоящих переносов строк. Форматирование пропадает.
- **Область:** `Pages/TextInputDialog.xaml.cs` (`OkButton_Click`), `Pages/Research/ScenarioEditorView.xaml.cs` (`EditDescriptionButton_Click`), `Common/ScenarioStorage.cs` (`Escape`/`Unescape`).
- **Гипотезы и проверки:**
  1. *`ScenarioStorage.Unescape()` не восстанавливает `\n`* — проверено: `Unescape` корректно конвертирует `\n` → `'\n'` (символ 0x0A). Не проблема.
  2. *`ScenarioEditorView` не вызывает `SetText()`* — верно, но текст приходит из `vm.Description` (после `Unescape`) уже с настоящими переносами. Проблема не на входе.
  3. *`TextInputDialog.OkButton_Click` выполняет лишнюю замену* — **подтверждено**: метод заменял реальные `\r\n`/`\n`/`\r` на `NewLineReplacement = "\n"` (2 символа: `\` и `n`). Это приводило к двойному экранированию при последующем сохранении через `ScenarioStorage.Escape()`.
- **Корень:** `TextInputDialog.OkButton_Click` при закрытии диалога заменял настоящие переносы строк на литерал `\n`. При следующем сохранении `ScenarioStorage.Escape()` дополнительно экранировал `\` → `\`, и в файле появлялось `\n`. При загрузке `Unescape()` выдавал `\` + `n` = литеральный `\n`, а не настоящий перенос.
- **Доказательство:** в `OkButton_Click` (до правки): `Text = Text.Replace("\r\n", NewLineReplacement).Replace("\n", NewLineReplacement).Replace("\r", NewLineReplacement);` — возвращаемый `dialog.Text` содержал `\n` вместо `'\n'`.
- **Исправление:** `Pages/TextInputDialog.xaml.cs` — удалена ненужная замена из `OkButton_Click`. Диалог теперь возвращает текст с настоящими переносами строк. Слой хранения (`Escape`/`Unescape`) единолично управляет сериализацией переводов.
- **Проверка:** открыть редактор описания → текст с переносами отображается корректно; сохранить → в файле `\n` (не `\n`); повторно открыть → переносы на месте.
- **Эвристики:** → E2

## Случай 3. Отчёт прогона: фантомные автоматизмы/ОР и пропавшие условные рефлексы при повторном прогоне без перезапуска

- **Дата:** 2026-11-15
- **Симптом:** после прогона сценария 3-й стадии (ID 11) без перезапуска студии запуск сценария 1-й стадии (ID 9) показывает в HTML-отчёте фантомные автоматизмы (ID 1,2,8,9…) и ОР1/ОР2, а положенные условные рефлексы (2 шт.) теряются (в отчёте «0/1 из 2»). В справочниках движка всё чисто: автоматизмов нет, оба У-рефлекса на месте с нужной крепостью. Баг ТОЛЬКО в отчёте. Перезапуск студии лечит (буфер логов очищается при старте). Включение/выключение пульсации НЕ лечит.
- **Область:** `Common/ScenarioReportHtmlBuilder.cs` (`AppendScenarioReportMainBody`, `BuildCompareResultsForReport`), `Common/ScenarioLogComparer.cs` (`AggregateByPulse`), `Common/MemoryLogManager.cs` (`LogEntries`), `isida/Scenarios/OperatorScenarioRunner.cs` (`Start`/`Complete`).
- **Гипотезы и проверки:**
  1. *Движок не чистит справочники при предзапуске* — опровергнуто дебаг-логами прогона после перезапуска: `ClearStageDataOnlyForScenarioPreRun` корректно чистит стадии, переход 3→1, УР1←Б/У5 и УР2←Б/У4 формируются. Движок ни при чём.
  2. *Грязь в буфере логов из-за неполной очистки* — отчасти верно: буфер `MemoryLogManager.LogEntries` (до 1000 записей) чистится только при старте приложения, но это НЕ баг — групповой отчёт сознательно опирается на общий буфер.
  3. *Агрегация по пульсу склеивает разные прогоны* — **подтверждено (корень)**. Отчёт агрегирует ВЕСЬ буфер по глобальному пульсу (`GroupBy(e => e.Pulse.Value)`, «последнее непустое» в `MergeField`). Предзапуск обнуляет глобальный счётчик (`GlobalTimer.Reset()`), и записи старого прогона (стадия 3) и нового (стадия 1) получают ОДИНАКОВЫЕ номера пульсов и склеиваются в один снапшот. Финальный гард `AggregateByPulse` («если на пульсе Автоматизм>0 → обнулить Б/У, Усл., Цепочку РФ») превращает склейку в фантомные автоматизмы + пропажу У-рефлексов.
  4. *Лечить очисткой буфера на предзапуске* — опровергнуто: сломает ГРУППОВОЙ отчёт, который собирается в конце после всех прогонов и для каждого участника вызывает агрегацию из того же буфера.
- **Корень:** отчёт агрегирует буфер логов по ГЛОБАЛЬНОМУ пульсу, а предзапуск обнуляет счётчик пульсов → номера пульсов разных прогонов совпадают и их записи склеиваются в один снапшот.
- **Исправление:** НЕ чистить буфер, а фильтровать его по ВРЕМЕННОМУ ОКНУ конкретного прогона.
  - `isida/Scenarios/OperatorScenarioRunner.cs`: в `OperatorScenarioCompletedEventArgs` добавлены `RunStartLocal`/`RunEndLocal`; в `Start()` фиксируется `_runStartLocal = DateTime.Now`, в `Complete()` — `e.RunStartLocal`/`e.RunEndLocal = DateTime.Now` (Complete вызывается после полной обработки последнего пульса, поэтому верхняя граница покрывает все записи прогона).
  - `Common/ScenarioReportHtmlBuilder.cs`: добавлен `RunWindowLogEntries(completion)` — возвращает записи, чей `Timestamp` в `[RunStartLocal; RunEndLocal]` (при `completion==null`/нулевых границах — весь буфер). Применено в обеих точках агрегации: `AppendScenarioReportMainBody` (одиночный/detailed) и `BuildCompareResultsForReport` (групповой compact).
- **Проверка:** регресс `tests/Isida.Tests/OperatorScenarioRunWindowTests.cs` (xUnit, 2 теста): два прогона подряд с `GlobalTimer.Reset()` между ними дают ПЕРЕКРЫВАЮЩИЕСЯ якоря по пульсу, но РАЗДЕЛЬНЫЕ временные окна (`run1.RunEndLocal < run2.RunStartLocal`). Сборки `isida` и `AIStudio` Debug — без ошибок.
- **Эвристики:** → E3

## Случай 4. Редактор шагов рецепта: статический argsSchema не подходит для параметров шаблона Velum (param.*)

- **Дата:** 2026-11-30
- **Симптом:** задача — дать возможность в редакторе шагов рецепта выбрать шаблон Velum (`template_id`) и отредактировать его параметры (`param.<имя>`). Наивная реализация: прописать все `param.*` статически в `argsSchema` handler'а `copy_template` в `handlers-catalog.json`. Но набор параметров уникален для каждого шаблона и живёт в каталоге Velum (`C:\ProgramData\VELUM\Templates\document-templates.json`), который меняется без перезапуска студии — статический список либо неполон, либо устаревает. Кроме того, при выборе другого шаблона лишние param.* остаются в форме и попадают в args.
- **Область:** `ViewModels/Environment/SchemaActionEditorViewModel.cs`, `ViewModels/Environment/SchemaParamRow.cs`, `Common/Adapters/TemplateCatalogLoader.cs`, `Common/Adapters/AdapterSchemaModels.cs`, `Controls/Environment/SchemaActionPanel.xaml(.cs)`, `docs/Adapters/sldworks_19/schema/handlers-catalog.json`.
- **Гипотезы и проверки:**
  1. *Хранить полный список param.* в argsSchema адаптера* — отвергнуто: параметры принадлежат каталогу шаблонов Velum, а не адаптеру; дублирование источника = рассинхрон.
  2. *Загружать каталог при старте студии* — отвергнуто: каталог обновляется Velum в течение жизни студии; загрузка должна быть ленивой (в момент открытия диалога выбора/редактирования шага `copy_template`).
  3. *Статические param.* в argsSchema как fallback* — принято частично: записи `param.thickness`/`param.material` в `handlers-catalog.json` остаются только образцами формата (`editorHint: template_param`), ViewModel их игнорирует и строит строки динамически из каталога.
  4. *Рекурсия при программной правке поля template_id* — **подтверждено (корень сложности)**: `OnParameterRowChanged` вызывается и при пользовательском вводе, и при программном `row.Value = templateId` из `OnTemplateSelected`; перестроение набора param.* внутри этого же обработчика зацикливает PropertyChanged-цепочку.
- **Корень:** форма шага обязана строить param.* динамически по выбранному template_id из каталога Velum, а изменения, инициированные самим ViewModel (не пользователем), должны подавлять побочные эффекты — иначе перестроение строк вызывает рекурсивную перестройку.
- **Исправление:**
  - `Common/Adapters/TemplateCatalogLoader.cs` (новый): читает document-templates.json (`schemaVersion`, `templates[].templateId/displayName/documentType/parameters[].name/type/defaultValue`), при ошибке/отсутствии файла — пустой список (студия не падает); `FindById` — поиск без учёта регистра.
  - `AdapterSchemaEditorHints`: добавлены `template_id` и `template_param`; `SchemaParamRow`: флаги `IsTemplateIdField`/`IsTemplateParamField`, тип/имя параметра, ссылка на каталог.
  - `SchemaActionEditorViewModel`: аргументы с hint `template_param` из argsSchema пропускаются при построении формы; `PickTemplateId` открывает `RecipeStepValueSelectionDialog` по каталогу; `UpdateParamRows`/`AddOrUpdateParamRow` пересоздают строки param.* по выбранному шаблону (значения пользователя приоритетнее дефолтов каталога); `RestoreTemplateParams` восстанавливает param.* из сохранённых args при повторном открытии шага; валидация типа number — в `TryCommit` (`double.TryParse`, InvariantCulture).
  - Рекурсия снята флагом `_suppressSideEffects`: ручная правка поля template_id синхронизирует набор param.* (`SyncParamRowsWithSelectedTemplate`), но программные обновления строк повторного перестроения не запускают.
  - `SchemaActionPanel.xaml`: кнопка «Шаблон…» рядом с полем template_id (Visibility по `IsTemplateIdField`).
- **Проверка:** сборка `AIStudio.csproj` Debug (MSBuild VS18) — без ошибок; handlers-catalog.json: `copy_template` c `template_id` (required, editorHint template_id) + образцы param.*. Ручная UI-проверка: выбрать `copy_template` → «Шаблон…» → каталог из document-templates.json → param.* заполнились дефолтами; смена template_id вручную перестраивает набор; не-число в number-параметре блокирует сохранение с сообщением.
- **Эвристики:** → E4

## Эвристики

- **E4. Динамические параметры из внешнего каталога — не в argsSchema адаптера.** Если набор аргументов handler'а определяется внешним справочником (каталог шаблонов Velum document-templates.json), в `handlers-catalog.json` объявляют только якорное поле (`template_id`, `editorHint: template_id`), а строки `param.*` форма строит динамически по выбранному значению; статические `param.*` в argsSchema — лишь образцы формата, ViewModel их пропускает. Правила: загрузка каталога ленивая и не падающая (пустой список при ошибке), значения пользователя приоритетнее дефолтов каталога, при повторном открытии шага param.* восстанавливаются из args (`RestoreTemplateParams`), программная правка полей обязана гасить побочные эффекты (`_suppressSideEffects`), иначе PropertyChanged-перестроение строк рекурсирует. См. случай 4.

- **E3. Отчёт по логам агрегирует по глобальному пульсу — а предзапуск обнуляет пульс. Граница прогона = время, не пульс.** `ScenarioLogComparer.AggregateByPulse` группирует буфер `MemoryLogManager.LogEntries` по `e.Pulse` и склеивает поля «последним непустым». Предзапуск сценария вызывает `GlobalTimer.Reset()`, поэтому у записей разных прогонов СОВПАДАЮТ номера пульсов → склейка в один снапшот (гард «Автоматизм>0 ⇒ обнулить рефлексы» даёт фантомные автоматизмы/ОР и пропажу У-рефлексов). Лечение — фильтровать буфер по временному окну прогона (`RunStartLocal`/`RunEndLocal` из `OperatorScenarioCompletedEventArgs`), а НЕ чистить буфер (иначе ломается групповой отчёт, который собирается в конце из общего буфера). См. случай 3.

- **E1. Probe (воздействие среды) и операторный стимул — разные фазы, не один стимул-образ.** `VirtualProbePressureApplier.ApplyExplicit` делает прямую запись в гомеостаз (`VirtualBadMetric`), не создаёт PerceptionImage и не вызывает `ApplyMultipleInfluenceActions`. Б/у рефлекс матчится не по цвету (лог может показывать код 0 при заданном 3), а по дереву: Level1 → Level2 → Level3/EA. При прогоне сценариев probe должен применяться **до** операторного стимула, чтобы гомеостаз обновлялся к моменту матчинга рефлексов. См. случай 1.

- **E2. UI-диалог не должен дублировать экранирование слоя хранения.** Если `Escape()`/`Unescape()` (или аналог) уже управляют представлением переводов строк в формате файла, `TextInputDialog` (и любой UI-диалог) обязан возвращать текст с настоящими `'\n'`. Любая дополнительная замена в диалоге приводит к двойному экранированию. См. случай 2.

