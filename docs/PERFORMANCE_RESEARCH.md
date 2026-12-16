# Medical Atlas — воспроизводимые замеры кадров для магистерской

**Ветка:** `feature/research-performance-capture` (после `feature/anatomy-registration-audit`). **Дата:** 16.12.2026. **Проверки отложены.**

## Разработано

- `Assets/Atlas/Core/AtlasFrameTimingCapture.cs`: независимый от Unity сбор ограниченного числа `unscaledDeltaTime`, прогрев, среднее, медиана, p95/p99, худший кадр, FPS по суммарному времени кадров, процент кадров медленнее порога 30 FPS. Процентили вычисляются воспроизводимым методом **nearest rank**. Память ограничена (36 000 кадров по умолчанию), максимум одна сессия.
- `Assets/Atlas/Research/AtlasPerformanceRecorder.cs`: локальная запись по отдельной кнопке в Play Mode. CSV сохраняется только в `Application.persistentDataPath/MedicalAtlas/Research/`; в нём нет логина, device ID или персональных данных, но есть версия Unity, платформенный тип и API графики. Система не отправляет результаты в сеть.
- `Assets/Atlas/Content/Editor/AtlasResearchSceneAuthoring.cs`: копирует существующую `-Preview.unity` в новую `-Benchmark.unity` с сохранённой Canvas/uGUI панелью. Исходная Preview-сцена и префабы не меняются.
- `Assets/Atlas/Tests/EditMode/AtlasFrameTimingCaptureTests.cs`: **14 обычных [Test] + 5 параметризованных [TestCase]**. Код подготовлен, тесты сейчас НЕ выполнялись.

## Дизайн исследования

Эксперимент необходимо проводить в **сопоставимых условиях**: фиксированная конфигурация сцены, версия Unity и проектного коммита, разрешение окна/экранов, одинаковый маршрут навигации, исключить первичную загрузку и компиляцию шейдера из интервала измерения, повторить каждый сценарий не менее трёх раз. Результаты сцены Preview сравнивать с теми же условиями Comparison, Inspection, Clipping и SynchronizedClipping. Рекомендовано записывать минимум 5 кадров, лучше несколько тысяч, и учитывать наличие VSync / FPS cap.

**Главное ограничение:** `Time.unscaledDeltaTime` отражает интервал между кадрами, а не точное CPU main-thread время, GPU frame time или чистое время рендеринга. Для научной работы по производительности GPU/CPU необходимо дополнительно использовать Unity Profiler/Frame Debugger или точные FrameTimingManager метрики, если платформа их поддерживает. Нынешний CSV не подтверждает эффективность конкретного шейдера.

## Приёмка в будущем общем Unity-прогоне

1. Открыть Unity 6000.3.28f1 из указанной ветки; убедиться, что `Atlas.Core`, `Atlas.Research`, `Atlas.Content.Editor` компилируются.
2. Создать синтетический ContentPack и исходную Preview, если ещё нет.
3. Выделить `SyntheticSamplePack.asset` → **Tools → Medical Atlas → Research → Create Benchmark Scene From Selected Pack**. Команда создаст `Assets/Atlas/Content/Scenes/sample.synthetic.v1-Benchmark.unity`; старый Preview не меняется.
4. Открыть новую сцену в Play Mode, нажать **Старт**, исследовать 3D-модель, нажать **Завершить**, затем **Экспорт CSV**. Проверить `MedicalAtlas/Research` в `persistentDataPath`.
5. Повторить с разным размером сцены и разными нагрузками. Проверить формат ISO чисел в CSV при локали RU/DE, отсутствие персональных сведений, ограничение размеров, недопустимых времён и пустых выборок.
6. Unity Test Runner: **14 + 5 новых тестов** и все предыдущие тесты. Фиксировать версию ветки, SHA, NUnit XML и скриншоты.
7. Проверить Git diff: исходные сцены/префабы/ProjectSettings не изменились; новая Benchmark-сцена создаётся только редакторской командой.
8. Проверки Watson/Android после отдельного объединения.

**Тесты специально НЕ запускать до общего интеграционного этапа, как решил владелец проекта.**
