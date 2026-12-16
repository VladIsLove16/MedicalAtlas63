# Medical Atlas — единый интеграционный кандидат и приёмка за один проход

**Состояние:** 16.12.2026 • **Ветка:** `integration/full-atlas-watson-acceptance`.  
**Статус:** готова единая КОДОВАЯ база для будущего запуска проверок, **НЕ проверена в Unity или Android и НЕ влита в `main`**. Ветку создали по запросу сначала реализовать все модули, а потом проверить их совместно.

## Состав ветки — проверен GitHub diff/blob hash

1. **Анатомический стек** от `feature/research-performance-benchmarks`, commit `1a1cb06f4c15b2e5e51adf8a70dd293448ce03df`: Core/Content → Variation → Study → Inspection → Plane Clipping → Shared Clipping → Model Intake → Landmark Registration → Research Benchmark. Он содержит только исходники и редакторские генераторы отдельных сохранённых сцен; реальные медицинские модели не добавлены.
2. **Watson RemoteControl v1.1** из `feature/remote-control-library-server`, commit `7135f7c297977f5d0360d8b5aa8e6715e395dc43`: **38 файлов**, включая `Assets/Atlas/RemoteControl`, исходные автотесты и инструмент установки Watson, README, PowerShell-скрипты и `.github/workflows/remote-watson.yml`. Проверка **SHA Git blob** подтвердила 38/38 одинаковых файлов. Изменяемых путей с анатомическим стеком не пересекалось.
3. **Интеграционная оснастка**: этот документ, `scripts/Run-OneShotUnityChecks.ps1`, игнорирование локальных `LocalTestResults/` в .gitignore.
4. **Не включён** альтернативный черновой PR #10 `feature/cardiovascular-source-intake` (BodyParts3D): это отдельный кандидат методики подбора и импорта медконтента; перед выбором одного источника и объединением нужен предметный review, иначе можно получить конкурирующие модели/конвейеры. Ранее разработанные PR #3–#9, #11–#13 остаются независимыми и не влиты в main.

**Важно:** GitHub-сравнение структуры файлов не является Unity-компиляцией, тестом Android, гарантией лицензионной чистоты или экспертной оценкой моделей.

## Порядок будущей единой проверки на компьютере

### Этап А. Сборка Unity без вмешательства в проект

1. Сохранить локальные изменения, закрыть Unity, GitHub Desktop → Fetch origin → переключиться на `integration/full-atlas-watson-acceptance`. **Не сливать с `main`**.
2. Открыть Unity **6000.3.28f1** в существующем проекте. Сначала проверить Console, все `asmdef`, YAML-`.meta`, URP 17.3.0 и шейдер `MedicalAtlas/URP/ClippedSurface`.
3. Первую компиляцию проверить **без установленного Watson** (без `ATLAS_WATSON_ENABLED`). Исходники adapter поддерживают сборку без библиотеки, но сетевой хост в таком режиме не стартует — это ожидаемо.
4. Если Inspector/компиляция не открываются, фиксировать проблему с точным файлом/строкой до выполнения Editor-генераторов. Не ставить Passed просто по наличию PR.

### Этап Б. Единый пакет NUnit EditMode

1. Закрыть Unity Editor (не запускать его в двух процессах на одном проекте).
2. На Windows в PowerShell вызвать **вручную**, подставив реальный путь Unity:
   ```powershell
   .\scripts\Run-OneShotUnityChecks.ps1 -UnityExe "C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" -ProjectPath "D:\Projects\Unity\MedicalAtlas63"
   ```
3. Скрипт запустит **один** Unity `-batchmode -nographics -runTests -testPlatform editmode` по всем EditMode assemblies, создаст NUnit XML, Unity log и `SUMMARY.md` в отдельном `LocalTestResults/OneShot-*`. Скрипт создан в GitHub, **ещё ни разу не выполнялся**. При ошибках не считать последующие этапы автоматически пройденными.
4. Поскольку после установки Watson меняется `ATLAS_WATSON_ENABLED`, EditMode повторить после установки библиотек только если набор тестов/компиляция отличается, и сохранить оба отчёта.

### Этап В. Авторство синтетических сцен и Play Mode

Открыть Unity Editor снова и последовательно создать:
- **Create Synthetic Sample Pack** → Content Validate → Preview → Study → Inspection → Clipping;
- **Create Synthetic Variation Demo** → Variation Validate → Comparison → Synchronized Clipping;
- **Create Synthetic Registration Draft From Selected Study** → Validate Landmark Registration → Registered Comparison Scene;
- Меню **Tools → Medical Atlas → Research** → 3 отдельные Benchmark-сцены.

Для каждой сцены: проверить Canvas, выбор модели, синхронные камеры, режим отличий, видимость/изоляцию, заметки и Quiz (в Quiz скрыты ответы), линейку только при согласованном масштабе, прозрачность, отсечение и восстановление исходных материалов, регистрационный RMS и защиту от устаревшей ссылки. Все новые сцены сохраняются только после Editor-генерации; исходные сцены/Prefab и медицинские материалы **не должны изменяться**. Если найдена ошибка, документировать точное воспроизведение.

### Этап Г. Watson/Android LAN v1.1

1. В Unity Windows Editor вручную выбрать **Tools → Medical Atlas → Remote Control → Install Watson Webserver 8.0.4**. Инструмент получает DLL и зависимости из NuGet, устанавливает `ATLAS_WATSON_ENABLED` и меняет локальные ProjectSettings (это отдельная операция, исходный репозиторий не содержит бинарных DLL). Проверить лицензии транзитивных зависимостей.
2. После перекомпиляции создать/открыть авторскую RemoteControl-сцену согласно `docs/REMOTE_CONTROL_UNITY.md`.
3. Проверить mDNS `_medicalatlas._tcp.local.`, шестизначный PIN, `GET scenarios` без PIN, `GET status` и `POST commands` только с PIN, ACK после изменения Unity main-thread, корректные ошибки, повтор запросов и shutdown.
4. Со смартфона **Medical Atlas Control** выполнить обнаружение, ввод PIN, Start → событие → Pause → Resume → Stop; фиксировать ACK/accepted commands. Отдельно повторить независимый `scripts/Test-RemoteHttp.ps1` и Android WorkManager обновление каталога после закрытия приложения.
5. Никаких изменений в Android-коде не делалось; он использует текущий HTTP/JSON v1.1 контракт. Реальная совместимость требует LAN-теста, её нельзя подтвердить статически.

### Этап Д. Научные и нагрузочные замеры

1. В трёх **Benchmark**-сценах вручную нажимать Старт/Стоп/CSV; одинаковые камера, модель, разрешение, clipping-состояние, графические настройки. Замеры Editor — только диагностика, выводы для магистерской — после повторных **Windows Standalone** прогонов.
2. `Time.unscaledDeltaTime` даёт интервал кадра, а не GPU/CPU Profile. Снять Unity Profiler, указать FPS/P95/mean, allocated MiB, зафиксировать конфигурацию стенда.
3. Для настоящего анатомического контента требуется проверить конкретную лицензию, происхождение, данные сегментации и независимую медицинскую рецензию. **Никаких реальных 3D-моделей сердца пока нет в этой ветке**; см. `docs/CARDIOVASCULAR_SOURCE_SHORTLIST.md`, `docs/ANATOMY_CONTENT_ACCEPTANCE.md`.
4. Составить таблицу по каждому ID `docs/TEST_BACKLOG.md` с датой, SHA, Windows/Unity/Android версиями, журналом и Pass/Fail/Skipped. **Нельзя пометить незапущенный пункт Passed.**

## Завершение

Только после исправления ошибок, повторного регресса и проверки источников принять решение о слиянии веток в `main`. Отдельные PR оставлены Draft; интеграционная ветка — временная тестовая конфигурация, не релиз.

**Ни Unity, ни .NET smoke, ни Android, ни HTTP в ходе создания этой интеграционной ветки не запускались.** Наличие исходников и сценариев приёмки НЕ равно успешным тестам.
