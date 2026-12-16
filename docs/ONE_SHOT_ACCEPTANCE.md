# Medical Atlas — единый приёмочный прогон (когда владелец проекта будет готов)

**Статус:** подготовлены команды и файл запуска, **НИ ОДИН тест этим этапом НЕ выполнялся**. Скрипт предназначен для локального Windows-ПК с Unity **6000.3.28f1** и Android-устройством в одной локальной сети. Не запускать по частям, пока не подготовлена общая интеграционная ветка.

## 0. Почему нужен отдельный acceptance branch

Ветки исходников развивались последовательно:
`main` → `feature/anatomy-content-foundation` (PR #3) → `feature/anatomy-variation-comparison` (#5) → `feature/study-workflow-mvp` (#6) → `feature/anatomy-inspection-tools` (#7) → `feature/anatomy-clipping-planes` (#8) → `feature/variation-synchronized-clipping` (#9) → `feature/cardiovascular-content-intake` (#11) → `feature/anatomy-landmark-registration` (#12) → `feature/research-performance-benchmarks` (#13) → `feature/research-task-protocol` (#14) → `feature/one-shot-unity-acceptance` (этот этап).

**Не суммировать эти PR как независимые параллельные патчи:** они **stacked**, каждый содержит базу предыдущего. Итоговый candidate должна быть собран из последней content-ветки. Не сливать ничего в `main` до тестирования.

HTTP-пульт Watson существует отдельно: `feature/remote-control-library-server` (PR #4 относительно `feature/remote-control-v1.1`, PR #1). Для общей приёмки его нужно интегрировать **отдельным review/merge** в одноразовую candidate-ветку. Сетевой модуль не должен подменять контракт Android. **Сейчас интеграция не выполнена**.

Также существует отдельный PR #10 по источникам моделей; он не входит в эту линейную цепочку, не сливать его автоматически без comparison с #11.

## 1. Предварительные условия

1. Сохранить и закоммитить локальные изменения, чтобы собрать точный Git SHA. Создать **новую временную** ветку `integration/atlas-acceptance` от `feature/one-shot-unity-acceptance`. Отдельно интегрировать Watson PR #4 только после изучения реального diff/asmdef и разрешения конфликтов. **Это шаг выполняется владельцем локально перед общим тестом, не сделан заранее.**
2. Unity Hub: проверить установленный Editor `6000.3.28f1`, пакеты URP и Input System; Unity-лицензия активирована.
3. Открывать проект только одной копией Unity Editor. Перед CLI запуском **закрыть Editor**, убедиться, что нет фоновых Unity lock-файлов, и сохранить все важные сцены.
4. Проверить ветку, commit SHA, отсутствие незакоммиченных изменений. Результаты принимать только с конкретного SHA.
5. Если нужно, импортировать штатные **синтетические** демонстрационные паки, но **не подменять ими реальные медицинские исследования**. Существующие медицинские активы, если появятся, должны пройти авторскую/юридическую/экспертную проверку.

## 2. Один автоматический запуск NUnit (скрипт есть, НЕ запускался)

Из **PowerShell** на Windows:

```powershell
cd D:\Projects\Unity\MedicalAtlas63
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Run-UnifiedAtlasTests.ps1 `
  -UnityExe "C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" `
  -ProjectPath "D:\Projects\Unity\MedicalAtlas63" `
  -IncludePlayMode
```

Эта команда последовательно вызывает стандартный Unity Test Framework `-batchmode -runTests -testPlatform EditMode` и (если EditMode успешен) `-testPlatform PlayMode`, собирает локальные **Unity-EditMode.xml / Unity-PlayMode.xml**, логи и `acceptance-manifest.json` в новую отдельную папку `%TEMP%\MedicalAtlasAcceptance-...`. Если выход неуспешный, XML отсутствует или Test Runner вернул ноль тестов, общий результат **FAILED_OR_INCOMPLETE**, а не Passed.

Команда **не** ставит «Passed» для сцен, Android, сетевого сервера, ShaderLab, производительности, экспертного анализа или клинической достоверности. Даже `NUNIT_PASSED_ONLY` означает **только** успешный NUnit-прогон этого SHA. Test Framework не может гарантировать, что все сцены были созданы и проверены.

Если тестовая среда требует иного пути, передать `-UnityExe` / `-ProjectPath`. Скрипт отказывается работать на `main`, при грязном рабочем дереве (без явного `-AllowDirtyWorkingTree`) и с неожиданной версией проекта. Он не загружает/не отправляет результаты в сеть.

Официальные CLI аргументы Unity 6.3: https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/test-framework-introduction/running-tests/run-tests-from-command-line и https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/test-framework-introduction/reference-command-line.

## 3. После NUnit: сцены Unity Play Mode (ручная часть того же общего прогона)

Проверить **в одной версии проекта** все заявленные Editor menu workflows, а не только существование файлов: synthetic Content Pack → Preview, VariationStudy → Comparison → SynchronizedClipping, Inspection, Study, Registration, Benchmark, Research Task Protocol. Проверить, что `.unity`/Prefab/Materials первоначальных демонстраций не перезаписывались, а все новые сцены корректно сериализуют Canvas/uGUI.

Логику и ожидаемые отказные случаи хранит `docs/TEST_BACKLOG.md` — секции G/S/I/C/VC/M/Rg/Perf/RT. Проверить:
- корректность выбора/подсветки/видимости объектов;
- различия вариантов, контроль координат и ручную регистрацию;
- shader-компиляцию, GPU-сечение и восстановление временных материалов;
- статистику Quiz, сохранение/восстановление журнала и CSV;
- отдельные исследовательские протоколы и приватность;
- воспроизводимые замеры CPU/GPU (Unity Profiler отдельно), memory, FPS на Windows Standalone, а не только Editor.

**Важно:** если Editor-команда сгенерировала новую сцену/материал в рабочем дереве, зафиксировать, какие файлы появились и почему; не принимать их автоматически за тестовые доказательства без PlayMode.

## 4. Watson + Android после визуального функционального прогона

Отдельно выполнить реальные LAN/mDNS/HTTP/PIN проверки из сетевых секций `N01–N08` в `docs/TEST_BACKLOG.md`, включая:
- Android обнаруживает Unity через `_medicalatlas._tcp.`;
- получает каталог без PIN, авторизуется через `X-Atlas-Code`;
- `Start → Arrhythmia → Pause → Resume → Stop` и ACK после фактического применения;
- повторные requestId, malformed JSON, body boundaries и корректные ответы/таймауты;
- остановку/перезапуск Unity, ротацию PIN/roomId, работу Android WorkManager.

**Не менять Android ради смены HTTP-сервера**, пока не доказано конкретное несоответствие wire-contract. Бинарная совместимость Watson/IL2CPP/Win Standalone не считается проверенной.

## 5. Отчёт и решение о слиянии

Для каждого `G*/S*/I*/C*/VC*/M*/Rg*/Perf*/RT*/N*` указать **Passed / Failed / Skipped**, точную платформу и SHA, прикрепить NUnit XML, Unity log, Logcat (без PIN), снимки экрана сцен и отдельные экспертные заключения. `Skipped` не значит `Passed`.

Открыть задачи на все обнаруженные ошибки; повторить затронутые регрессии. Только после успешной объединённой проверки и содержательной экспертной оценки рассматривать слияние в `main`.

**Пока фактических результатов этой приёмки нет.** Этот документ и PowerShell-скрипт — подготовка к ней, а не проведение тестов.
